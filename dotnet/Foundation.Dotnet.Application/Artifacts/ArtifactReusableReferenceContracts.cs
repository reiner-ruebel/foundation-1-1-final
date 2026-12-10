using System.Text.Json.Serialization;
using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.BackgroundJobs;

namespace Foundation.Dotnet.Application.Artifacts;

/// <summary>Optional private operation capability; legacy exclusive claims are unchanged.</summary>
public interface IBackgroundOperationArtifactReferences
{
    Task<ArtifactReusableReferenceResult> RegisterProducerAsync(ArtifactProducerRegistration request, CancellationToken cancellationToken = default);
    Task<ArtifactReusableReferenceResult> AcquireConsumerAsync(ArtifactSourceBinding source, CancellationToken cancellationToken = default);
    Task<ArtifactReusableReferenceResult> ReleaseConsumerAsync(ArtifactSourceBinding source, CancellationToken cleanupCancellationToken = default);
}

public enum ArtifactReferenceAction { RegisterProducer, AcquireConsumer, ReleaseConsumer }

/// <summary>
/// Default deny. The host must attest actual acquisition origin/bytes for registration,
/// and current persisted intent, resource and actor authority for every action.
/// JobId and AcquisitionKeyHash alone are not producer attestation. A release policy
/// must handle retained bindings with missing/damaged source metadata explicitly.
/// Dependencies must honor the bounded token; attribution is not authorization.
/// </summary>
public interface IArtifactReusableReferencePolicy
{
    Task<bool> CanChangeAsync(ArtifactReferenceAuthorization request, CancellationToken cancellationToken);
}

public sealed record ArtifactProducerRegistration(
    [property: JsonIgnore] Guid ArtifactId,
    [property: JsonIgnore] long ContentLength,
    [property: JsonIgnore] string ContentSha256)
{
    public void EnsureValid()
    {
        if (ArtifactId == Guid.Empty || ContentLength <= 0 || !ArtifactOpaqueContentBinding.IsValidSha256(ContentSha256))
            throw new ArgumentException("artifact-reference-request-rejected");
    }
    public override string ToString() => nameof(ArtifactProducerRegistration);
}

/// <summary>Exact private identity, never a bearer capability or proof of read/scanned bytes.</summary>
public sealed record ArtifactSourceBinding(
    [property: JsonIgnore] Guid ArtifactId,
    [property: JsonIgnore] Guid ProducerOperationId,
    [property: JsonIgnore] string? ProducerRunId,
    [property: JsonIgnore] string ProducerIntentSha256,
    [property: JsonIgnore] ArtifactStorageKind StorageKind,
    [property: JsonIgnore] string StorageIdentity,
    [property: JsonIgnore] long ContentLength,
    [property: JsonIgnore] string ContentSha256)
{
    public void EnsureValid()
    {
        if (ArtifactId == Guid.Empty || ProducerOperationId == Guid.Empty || ProducerRunId?.Length > 256 ||
            !ArtifactOpaqueContentBinding.IsValidSha256(ProducerIntentSha256) || ContentLength <= 0 ||
            !ArtifactOpaqueContentBinding.IsValidSha256(ContentSha256) || string.IsNullOrEmpty(StorageIdentity) ||
            StorageIdentity.Length > 2048 || StorageKind is not (ArtifactStorageKind.Database or ArtifactStorageKind.FilePath or ArtifactStorageKind.Opaque) ||
            (StorageKind == ArtifactStorageKind.Database && StorageIdentity != ArtifactId.ToString("D")) ||
            (StorageKind == ArtifactStorageKind.Opaque && (!ArtifactOpaqueContentBinding.TryParse(StorageIdentity, out var opaque) ||
                opaque!.ToMetadataJson() != StorageIdentity)))
            throw new ArgumentException("artifact-reference-request-rejected");
    }
    public override string ToString() => nameof(ArtifactSourceBinding);
}

public sealed record ArtifactReferenceAuthorization(
    [property: JsonIgnore] ArtifactReferenceAction Action,
    [property: JsonIgnore] Guid OperationId,
    [property: JsonIgnore] string JobType,
    [property: JsonIgnore] string QueueName,
    [property: JsonIgnore] string? PayloadType,
    [property: JsonIgnore] string PayloadJson,
    [property: JsonIgnore] FoundationExecutionContextSnapshot ExecutionContext,
    [property: JsonIgnore] BackgroundJobStatus Status,
    [property: JsonIgnore] DateTime? CancellationRequestedAtUtc,
    [property: JsonIgnore] ArtifactMetadataDto? CurrentArtifact,
    [property: JsonIgnore] ArtifactSourceBinding Source)
{
    public override string ToString() => nameof(ArtifactReferenceAuthorization);
}

public sealed record ArtifactReusableReferenceResult(
    [property: JsonIgnore] ArtifactSourceBinding Source,
    [property: JsonIgnore] bool AlreadyRecorded)
{
    public override string ToString() => nameof(ArtifactReusableReferenceResult);
}

/// <summary>Fixed code only; reconciliation-required never means rollback or absence.</summary>
public sealed class ArtifactReferenceException(string code) : InvalidOperationException(code);
