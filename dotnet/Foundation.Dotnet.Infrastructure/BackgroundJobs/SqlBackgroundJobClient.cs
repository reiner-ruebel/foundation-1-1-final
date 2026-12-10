using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

public sealed class SqlBackgroundJobClient(
    FoundationDbContext db,
    IOptions<FoundationBackgroundJobOptions> options,
    ICurrentExecutionContext? executionContext = null,
    ILiveOperationStatusPublisher? liveStatusPublisher = null) : IBackgroundJobClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int MaxIdempotencyKeyLength = 128;
    private readonly ILiveOperationStatusPublisher liveStatusPublisher =
        liveStatusPublisher ?? new NullLiveOperationStatusPublisher();

    public async Task<Guid> EnqueueAsync<TPayload>(
        string jobType,
        TPayload payload,
        BackgroundJobEnqueueOptions? enqueueOptions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobType);
        ArgumentNullException.ThrowIfNull(payload);

        var now = DateTime.UtcNow;
        var id = enqueueOptions?.JobId ?? Guid.NewGuid();
        var payloadType = typeof(TPayload).AssemblyQualifiedName;
        var maxAttempts = Math.Max(1, enqueueOptions?.MaxAttempts ?? options.Value.DefaultMaxAttempts);
        var queueName = string.IsNullOrWhiteSpace(enqueueOptions?.QueueName)
            ? "default"
            : enqueueOptions.QueueName;
        var payloadJson = JsonSerializer.Serialize(payload, JsonOptions);
        var idempotencyKey = NormalizeIdempotencyKey(enqueueOptions?.IdempotencyKey);
        var deliveryPreference = enqueueOptions?.DeliveryPreference ?? BackgroundOperationDeliveryPreference.None;
        var executionSnapshot = executionContext is null
            ? null
            : FoundationExecutionContextSnapshot.From(executionContext);
        var impersonation = executionSnapshot?.ImpersonationContext;
        var payloadIntentHash = idempotencyKey is null
            ? null
            : CreatePayloadIntentHash(jobType, queueName, payloadType, payloadJson, deliveryPreference);

        if (idempotencyKey is not null)
        {
            var existing = await FindIdempotentJobAsync(
                jobType,
                queueName,
                idempotencyKey,
                cancellationToken);
            if (existing is not null)
            {
                return ResolveExisting(existing, payloadIntentHash!);
            }
        }

        var job = new BackgroundJob
        {
            Id = id,
            JobType = jobType,
            PayloadType = payloadType,
            PayloadJson = payloadJson,
            Status = BackgroundJobStatus.Queued,
            Priority = enqueueOptions?.Priority ?? 0,
            QueueName = queueName,
            DeliveryPreference = deliveryPreference,
            IdempotencyKey = idempotencyKey,
            PayloadIntentHash = payloadIntentHash,
            CreatedAtUtc = now,
            ScheduledAtUtc = enqueueOptions?.ScheduledAtUtc ?? now,
            AttemptCount = 0,
            MaxAttempts = maxAttempts,
            CorrelationId = executionSnapshot?.CorrelationId,
            TraceId = executionSnapshot?.TraceId,
            RequestId = executionSnapshot?.RequestId,
            CreatedByUserId = executionSnapshot?.UserId,
            CreatedByUserName = executionSnapshot?.UserName,
            CreatedByCompanyId = executionSnapshot?.CompanyId,
            CreatedByCompanyName = executionSnapshot?.CompanyName,
            OriginalActorUserId = impersonation?.OriginalActorUserId.ToString("D"),
            EffectiveSubjectUserId = impersonation?.EffectiveSubjectUserId.ToString("D"),
            ImpersonationSessionId = impersonation?.ImpersonationSessionId,
            ImpersonationStartedAtUtc = impersonation?.StartedAtUtc,
            ImpersonationAbsoluteExpiresAtUtc = impersonation?.AbsoluteExpiresAtUtc,
            ImpersonationStartReason = impersonation?.StartReason,
            ImpersonationCorrelationId = impersonation?.CorrelationId,
            UpdatedAtUtc = now
        };

        db.BackgroundJobs.Add(job);
        db.BackgroundJobEvents.Add(new BackgroundJobEvent
        {
            Id = Guid.NewGuid(),
            BackgroundJobId = id,
            CreatedAtUtc = now,
            EventType = BackgroundJobEventTypes.Queued,
            Severity = "Info",
            Message = $"Queued job '{jobType}'.",
            StatusAfter = BackgroundJobStatus.Queued
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await PublishAfterCommitAsync(id, LiveOperationStatusChangeKind.Queued, cancellationToken);
            return id;
        }
        catch (DbUpdateException) when (idempotencyKey is not null)
        {
            // The filtered unique index is the relational concurrency guard. A
            // concurrent caller may have created the same key after our read.
            db.ChangeTracker.Clear();
            var existing = await FindIdempotentJobAsync(
                jobType,
                queueName,
                idempotencyKey,
                cancellationToken);
            if (existing is not null)
            {
                return ResolveExisting(existing, payloadIntentHash!);
            }

            throw;
        }
    }

    private async Task<BackgroundJob?> FindIdempotentJobAsync(
        string jobType,
        string queueName,
        string idempotencyKey,
        CancellationToken cancellationToken) =>
        await db.BackgroundJobs
            .AsNoTracking()
            .SingleOrDefaultAsync(
                job => job.JobType == jobType &&
                       job.QueueName == queueName &&
                       job.IdempotencyKey == idempotencyKey,
                cancellationToken);

    private static Guid ResolveExisting(BackgroundJob existing, string payloadIntentHash)
    {
        if (!string.Equals(existing.PayloadIntentHash, payloadIntentHash, StringComparison.Ordinal))
        {
            throw new BackgroundJobIdempotencyConflictException(
                $"Background job idempotency key '{existing.IdempotencyKey}' was already used with a different operation intent.");
        }

        return existing.Id;
    }

    private static string? NormalizeIdempotencyKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        if (normalized.Length > MaxIdempotencyKeyLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                $"Background job idempotency keys may not exceed {MaxIdempotencyKeyLength} characters.");
        }

        return normalized;
    }

    private static string CreatePayloadIntentHash(
        string jobType,
        string queueName,
        string? payloadType,
        string payloadJson,
        BackgroundOperationDeliveryPreference deliveryPreference)
    {
        var input = string.Join("\n", jobType, queueName, payloadType ?? string.Empty, payloadJson, deliveryPreference);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    }

    private async Task PublishAfterCommitAsync(
        Guid operationId,
        LiveOperationStatusChangeKind changeKind,
        CancellationToken cancellationToken)
    {
        try
        {
            await liveStatusPublisher.PublishAsync(operationId, changeKind, cancellationToken);
        }
        catch
        {
            // A live hint is never allowed to invalidate the durable enqueue.
        }
    }
}
