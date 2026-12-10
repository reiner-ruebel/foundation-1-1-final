using System.Data;
using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Artifacts;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

internal sealed partial class SqlBackgroundOperationContext
{
    public Task<ArtifactReusableReferenceResult> RegisterProducerAsync(ArtifactProducerRegistration request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.EnsureValid();
        return ChangeReferenceAsync(ArtifactReferenceAction.RegisterProducer, request.ArtifactId, request, null, cancellationToken);
    }

    public Task<ArtifactReusableReferenceResult> AcquireConsumerAsync(ArtifactSourceBinding source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        source.EnsureValid();
        return ChangeReferenceAsync(ArtifactReferenceAction.AcquireConsumer, source.ArtifactId, null, source, cancellationToken);
    }

    public Task<ArtifactReusableReferenceResult> ReleaseConsumerAsync(ArtifactSourceBinding source, CancellationToken cleanupCancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        source.EnsureValid();
        // Cleanup still needs this held lease/current policy, but must not inherit
        // an already cancelled worker token which triggered the cleanup itself.
        return ChangeReferenceAsync(ArtifactReferenceAction.ReleaseConsumer, source.ArtifactId, null, source, cleanupCancellationToken);
    }

    private async Task<ArtifactReusableReferenceResult> ChangeReferenceAsync(ArtifactReferenceAction action,
        Guid artifactId, ArtifactProducerRegistration? registration, ArtifactSourceBinding? expected, CancellationToken callerToken)
    {
        var startedAt = DateTime.UtcNow;
        bool releasing = action == ArtifactReferenceAction.ReleaseConsumer;
        using var guarded = CancellationTokenSource.CreateLinkedTokenSource(callerToken,
            releasing ? CancellationToken.None : workerCancellationToken);
        guarded.CancelAfter(TimeSpan.FromSeconds(30));
        var token = guarded.Token;
        AsyncServiceScope? scope = null;
        IDbContextTransaction? transaction = null;
        bool commitStarted = false;
        Exception? failure = null;
        ArtifactReusableReferenceResult? result = null;
        DateTime deadline = DateTime.MinValue;
        try
        {
            token.ThrowIfCancellationRequested();
            scope = scopeFactory.CreateAsyncScope();
            var db = scope.Value.ServiceProvider.GetRequiredService<FoundationDbContext>();
            if (!db.Database.IsRelational()) throw Refused("relational-fence-required");
            if (db.Database.CreateExecutionStrategy().RetriesOnFailure) throw Refused("retrying-context-rejected");
            var policy = scope.Value.ServiceProvider.GetService<IArtifactReusableReferencePolicy>() ?? throw Refused("policy-required");
            transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);

            // Single-artifact writer fence BEFORE job/provenance/reference locks.
            // An absent-row range is still read under Serializable for tombstone release.
            var locked = await db.Artifacts.Where(x => x.Id == artifactId).ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.UpdatedAtUtc, x => x.UpdatedAtUtc), token);
            if (!releasing && locked != 1) throw Refused("source-unavailable");
            var job = await RequireActiveLeaseAsync(db, allowCancellationRequested: releasing, token);
            if (job.AttemptCount < 1 || (!releasing && job.CancellationRequestedAtUtc is not null)) throw Refused("lease-rejected");
            deadline = DateTime.SpecifyKind(job.LockedUntilUtc!.Value, DateTimeKind.Utc);
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) throw Refused("lease-rejected");
            // Never extend the initial wall-clock cap after lock waits.
            var initialRemaining = TimeSpan.FromSeconds(30) - (DateTime.UtcNow - startedAt);
            if (initialRemaining <= TimeSpan.Zero) throw Refused("lease-rejected");
            guarded.CancelAfter(remaining < initialRemaining ? remaining : initialRemaining);
            var (attribution, invalidImpersonation) = SqlBackgroundJobStore.CreateExecutionContext(job);
            if (invalidImpersonation) throw Refused("attribution-rejected");
            try { attribution.EnsureValid(); }
            catch { throw Refused("attribution-rejected"); }
            var intent = BackgroundOperationLeasePermit.ComputeIntentSha256(job.JobType, job.QueueName,
                job.PayloadType, job.PayloadJson, job.DeliveryPreference);
            var artifact = await db.Artifacts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == artifactId, token);
            var producer = await db.ArtifactProducerProvenance.SingleOrDefaultAsync(x => x.ArtifactId == artifactId, token);
            ArtifactSourceBinding binding;
            if (registration is not null)
            {
                if (artifact is null || artifact.Status != ArtifactStatus.Available) throw Refused("source-unavailable");
                binding = CurrentBinding(artifact, operationId, producer is null ? artifact.RunId : producer.ProducerRunId, intent);
                if (binding.ContentLength != registration.ContentLength || binding.ContentSha256 != registration.ContentSha256 ||
                    (producer is null && artifact.JobId != operationId) || (producer is not null && producer.Binding() != binding))
                    throw Refused("binding-conflict");
            }
            else
            {
                if (producer is null || producer.Binding() != expected) throw Refused("binding-conflict");
                binding = producer.Binding();
                if (!releasing && (artifact is null || artifact.Status != ArtifactStatus.Available ||
                    CurrentBinding(artifact, binding.ProducerOperationId, binding.ProducerRunId, binding.ProducerIntentSha256) != binding))
                    throw Refused("binding-conflict");
            }
            binding.EnsureValid();
            bool allowed = await policy.CanChangeAsync(new(action, operationId, job.JobType, job.QueueName, job.PayloadType,
                job.PayloadJson, attribution, job.Status, job.CancellationRequestedAtUtc,
                artifact is null ? null : SqlArtifactService.MapMetadata(artifact), binding), token);
            CheckReferenceDeadline(token, deadline);
            if (!allowed) throw Refused("authority-rejected");

            bool already;
            if (registration is not null)
            {
                already = producer is not null;
                if (!already) db.ArtifactProducerProvenance.Add(new()
                {
                    ArtifactId = artifactId, ProducerOperationId = operationId, ProducerRunId = binding.ProducerRunId,
                    ProducerIntentSha256 = intent, StorageKind = binding.StorageKind, StorageIdentity = binding.StorageIdentity,
                    ContentLength = binding.ContentLength, ContentSha256 = binding.ContentSha256, RegisteredAtUtc = DateTime.UtcNow
                });
            }
            else
            {
                var reference = await db.ArtifactConsumerReferences.SingleOrDefaultAsync(
                    x => x.ArtifactId == artifactId && x.ConsumerOperationId == operationId, token);
                if (reference is not null && (reference.Binding() != binding || reference.ConsumerIntentSha256 != intent))
                    throw Refused("binding-conflict");
                if (releasing)
                {
                    if (reference is null) throw Refused("reference-not-held");
                    already = reference.ReleasedAtUtc is not null;
                    if (!already) reference.ReleasedAtUtc = DateTime.UtcNow;
                }
                else
                {
                    if (reference?.ReleasedAtUtc is not null) throw Refused("released-reference-rejected");
                    already = reference is not null;
                    if (!already) db.ArtifactConsumerReferences.Add(new()
                    {
                        ArtifactId = artifactId, ConsumerOperationId = operationId, ProducerOperationId = binding.ProducerOperationId,
                        ProducerRunId = binding.ProducerRunId, ProducerIntentSha256 = binding.ProducerIntentSha256,
                        StorageKind = binding.StorageKind, StorageIdentity = binding.StorageIdentity, ContentLength = binding.ContentLength,
                        ContentSha256 = binding.ContentSha256, ConsumerIntentSha256 = intent,
                        InitialLeaseAttempt = job.AttemptCount, AcquiredAtUtc = DateTime.UtcNow
                    });
                }
            }
            CheckReferenceDeadline(token, deadline);
            await db.SaveChangesAsync(token);
            CheckReferenceDeadline(token, deadline);
            commitStarted = true;
            await transaction.CommitAsync(token);
            CheckReferenceDeadline(token, deadline);
            result = new(binding, already);
        }
        catch (Exception ex)
        {
            failure = commitStarted ? PublicRefusal("reconciliation-required") : ex switch
            {
                ArtifactReferenceRefusal known => new ArtifactReferenceException(known.Message),
                BackgroundOperationLeaseLostException => PublicRefusal("lease-rejected"),
                OperationCanceledException => new OperationCanceledException("artifact-reference-cancelled", token),
                _ => PublicRefusal("persistence-refused")
            };
            if (transaction is not null && !commitStarted)
            {
                try { await transaction.RollbackAsync(CancellationToken.None); }
                catch { failure = PublicRefusal("reconciliation-required"); }
            }
        }
        finally
        {
            try { if (transaction is not null) await transaction.DisposeAsync(); }
            catch { failure = PublicRefusal("reconciliation-required"); }
            try { if (scope is not null) await scope.Value.DisposeAsync(); }
            catch { failure = PublicRefusal("reconciliation-required"); }
        }
        if (failure is not null) throw failure;
        if (token.IsCancellationRequested || DateTime.UtcNow >= deadline) throw PublicRefusal("reconciliation-required");
        return result!;

    }

    private static ArtifactSourceBinding CurrentBinding(Artifact artifact, Guid producerId, string? run, string intent)
    {
        string identity = artifact.StorageKind switch
        {
            ArtifactStorageKind.Database => artifact.Id.ToString("D"),
            ArtifactStorageKind.FilePath when !string.IsNullOrEmpty(artifact.StoragePath) => artifact.StoragePath,
            ArtifactStorageKind.Opaque when ArtifactOpaqueContentBinding.TryParse(artifact.MetadataJson, out var opaque) => opaque!.ToMetadataJson(),
            _ => throw Refused("source-storage-rejected")
        };
        if (artifact.ContentLength is null or <= 0 || !ArtifactOpaqueContentBinding.IsValidSha256(artifact.ContentHash))
            throw Refused("source-binding-rejected");
        return new(artifact.Id, producerId, run, intent, artifact.StorageKind, identity, artifact.ContentLength.Value, artifact.ContentHash!);
    }

    private static void CheckReferenceDeadline(CancellationToken token, DateTime deadline)
    {
        token.ThrowIfCancellationRequested();
        if (DateTime.UtcNow >= deadline) throw Refused("lease-rejected");
    }

    // Dependency policies can construct the public exception. Only this private
    // marker identifies our own bounded refusal; all dependency text is replaced.
    private sealed class ArtifactReferenceRefusal(string code) : Exception(code);
    private static ArtifactReferenceRefusal Refused(string suffix) => new("artifact-reference-" + suffix);
    private static ArtifactReferenceException PublicRefusal(string suffix) => new("artifact-reference-" + suffix);
}
