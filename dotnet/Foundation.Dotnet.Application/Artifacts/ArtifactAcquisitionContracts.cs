namespace Foundation.Dotnet.Application.Artifacts;

public sealed class ArtifactAcquisitionPolicy
{
    public long MaxItemBytes { get; init; }

    public int MaxItemCount { get; init; } = 1;

    public long MaxAggregateBytes { get; init; }

    public long DatabaseStorageMaxBytes { get; init; }

    public bool AllowUnavailableScanner { get; init; }

    public bool AllowFaultedScanner { get; init; }
}

public sealed class ArtifactAcquisitionRequest
{
    public string FileName { get; init; } = string.Empty;

    public string? DeclaredContentType { get; init; }

    public long? DeclaredLength { get; init; }

    public Stream Content { get; init; } = Stream.Null;

    /// <summary>
    /// Opaque caller-owned retry key. It is never persisted verbatim; a
    /// SHA-256 hash is bound to the supplied operation/run reference.
    /// </summary>
    public string? IdempotencyKey { get; init; }

    public CreateArtifactRequest Artifact { get; init; } = new();

    public ArtifactAcquisitionPolicy Policy { get; init; } = new();
}

public sealed class ArtifactAcquisitionBatchRequest
{
    public IReadOnlyList<ArtifactAcquisitionRequest> Items { get; init; } = [];

    /// <summary>
    /// One common policy makes count and aggregate limits meaningful across
    /// all streamed items in this bounded batch.
    /// </summary>
    public ArtifactAcquisitionPolicy Policy { get; init; } = new();
}

public enum ArtifactInspectionStatus
{
    Passed = 1,
    Rejected = 2,
    NotDetermined = 3,
    ScannerUnavailable = 4,
    ScannerFaulted = 5
}

public enum ArtifactScannerStatus
{
    Allowed = 1,
    Blocked = 2,
    Unavailable = 3,
    Faulted = 4
}

public sealed record ArtifactSafetyScanRequest(
    string FileName,
    string? DeclaredContentType,
    long Length,
    string Sha256,
    string PrivateStagingPath);

public sealed record ArtifactSafetyScanResult(
    ArtifactScannerStatus Status,
    string SafeCode);

public interface IArtifactSafetyScanner
{
    Task<ArtifactSafetyScanResult> ScanAsync(
        ArtifactSafetyScanRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record ArtifactAcquisitionResult(
    Guid ArtifactId,
    ArtifactMetadataDto Metadata,
    ArtifactInspectionStatus InspectionStatus,
    string DetectedContentKind,
    string ScannerStatus,
    bool ReusedExisting = false);

public sealed class ArtifactAcquisitionIdempotencyConflictException(string message) : InvalidOperationException(message);

public interface IArtifactAcquisitionService
{
    Task<ArtifactAcquisitionResult> AcquireAsync(
        ArtifactAcquisitionRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ArtifactAcquisitionResult>> AcquireBatchAsync(
        ArtifactAcquisitionBatchRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record ArtifactSourceClaimRequest(
    Guid ArtifactId,
    Guid OperationId,
    string? RunId);

public sealed record ArtifactSourceClaimResult(
    Guid ArtifactId,
    Guid OperationId,
    string? RunId,
    bool AlreadyClaimed);

public interface IArtifactReferenceService
{
    Task<ArtifactSourceClaimResult> ClaimSourceAsync(
        ArtifactSourceClaimRequest request,
        CancellationToken cancellationToken = default);

    Task<ArtifactSourceClaimResult?> GetSourceClaimAsync(
        Guid artifactId,
        CancellationToken cancellationToken = default);

    Task ReleaseSourceClaimAsync(
        Guid artifactId,
        Guid operationId,
        CancellationToken cancellationToken = default);
}

public interface IArtifactPickupAuthorizer
{
    Task<bool> CanOpenAsync(
        ArtifactMetadataDto artifact,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// A host may attach one opaque, application-owned association to a pickup
    /// request. Existing artifact callers retain the context-free path; a host
    /// that requires resource-level association must explicitly consume it.
    /// </summary>
    Task<bool> CanOpenAsync(
        ArtifactMetadataDto artifact,
        ArtifactPickupAuthorizationContext? authorizationContext,
        CancellationToken cancellationToken = default) =>
        CanOpenAsync(artifact, cancellationToken);
}

/// <summary>
/// Opaque application association supplied only by a trusted host composition.
/// It is not a path, URL, storage key, or artifact metadata projection.
/// </summary>
public sealed record ArtifactPickupAuthorizationContext(string AssociationKey);

public sealed record ArtifactOpenRequest(
    Guid ArtifactId,
    ArtifactPickupAuthorizationContext? AuthorizationContext = null,
    long? MaximumContentLength = null);

public sealed record ArtifactStreamResult(
    Guid ArtifactId,
    Stream Content,
    string FileName,
    string MimeType,
    long Length,
    string? ContentHash) : IAsyncDisposable
{
    public bool VerifiedFile { get; init; }

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

public interface IArtifactStreamService
{
    Task<ArtifactStreamResult?> OpenReadAsync(
        Guid artifactId,
        CancellationToken cancellationToken = default);

    Task<ArtifactStreamResult?> OpenReadAsync(
        ArtifactOpenRequest request,
        CancellationToken cancellationToken = default) =>
        request is null || request.ArtifactId == Guid.Empty || request.MaximumContentLength.HasValue
            ? Task.FromResult<ArtifactStreamResult?>(null)
            : OpenReadAsync(request.ArtifactId, cancellationToken);
}
