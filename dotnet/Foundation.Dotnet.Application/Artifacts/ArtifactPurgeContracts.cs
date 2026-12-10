namespace Foundation.Dotnet.Application.Artifacts;

public enum ArtifactPurgeFailure
{
    None = 0,
    NotFound = 1,
    NotAuthorized = 2,
    InvalidRequest = 3,
    InvalidState = 4,
    RetentionNotElapsed = 5,
    ActiveReference = 6,
    RetentionHold = 7,
    UnsupportedStorage = 8,
    RequestConflict = 9,
    CleanupPending = 10,
    PersistenceFailure = 11
}

/// <summary>
/// A host-owned policy decision bound to one idempotent purge request. Reason
/// and policy values are bounded machine-readable codes, never free-form text.
/// </summary>
public sealed record ArtifactPurgeRequest(
    Guid ArtifactId,
    Guid RequestId,
    string PolicyCode,
    string ReasonCode,
    DateTime EligibleAtUtc,
    bool ManualRetentionOverride = false);

public sealed record ArtifactPurgeAuthorization(
    bool Allowed,
    string? ActorUserId = null,
    bool MayOverrideRetention = false);

public sealed record ArtifactPurgeReceiptDto(
    Guid Id,
    Guid ArtifactId,
    Guid RequestId,
    ArtifactStorageKind StorageKind,
    string ArtifactType,
    Guid? JobId,
    string? Producer,
    string RetentionCategory,
    string? ContentHash,
    string? ActorUserId,
    string PolicyCode,
    string ReasonCode,
    bool ManualRetentionOverride,
    DateTime EligibleAtUtc,
    DateTime DeletedAtUtc,
    DateTime PurgedAtUtc,
    bool PhysicalCleanupCompleted,
    DateTime? PhysicalCleanupCompletedAtUtc);

public sealed record ArtifactPurgeResult(
    Guid ArtifactId,
    Guid RequestId,
    bool Succeeded,
    ArtifactPurgeFailure Failure,
    ArtifactPurgeReceiptDto? Receipt,
    IReadOnlyList<string> VetoCodes);

/// <summary>
/// Foundation has no application ownership policy. Hosts must explicitly
/// authorize both a first purge and a receipt-only idempotent replay.
/// </summary>
public interface IArtifactPurgeAuthorizer
{
    Task<ArtifactPurgeAuthorization> AuthorizeAsync(
        ArtifactMetadataDto artifact,
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken = default);

    Task<ArtifactPurgeAuthorization> AuthorizeReplayAsync(
        ArtifactPurgeReceiptDto receipt,
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken = default);
}

public interface IArtifactPurgeService
{
    Task<ArtifactPurgeResult> PurgeAsync(
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken = default);

    Task<ArtifactPurgeReceiptDto?> GetReceiptAsync(
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken = default);
}
