namespace Foundation.Dotnet.Application.Artifacts;

public enum ArtifactLifecycleAction
{
    Recycle = 1,
    Restore = 2,
    Remove = 3
}

public enum ArtifactLifecycleFailure
{
    None = 0,
    NotFound = 1,
    NotAuthorized = 2,
    InvalidState = 3,
    ActiveReference = 4,
    PersistenceFailure = 5
}

/// <summary>
/// A bounded, machine-readable reason. Callers must not pass user-entered
/// archive text through this contract.
/// </summary>
public sealed record ArtifactLifecycleRequest(
    Guid ArtifactId,
    ArtifactLifecycleAction Action,
    string? ReasonCode = null);

public sealed record ArtifactLifecycleResult(
    Guid ArtifactId,
    ArtifactLifecycleAction Action,
    bool Succeeded,
    ArtifactLifecycleFailure Failure,
    ArtifactStatus? Status);

public sealed record ArtifactLifecycleActivityDto(
    Guid Id,
    Guid ArtifactId,
    ArtifactLifecycleAction Action,
    ArtifactStatus FromStatus,
    ArtifactStatus ToStatus,
    string? ActorUserId,
    string? ReasonCode,
    DateTime OccurredAtUtc,
    string? OriginalActorUserId = null,
    string? EffectiveSubjectUserId = null,
    Guid? ImpersonationSessionId = null,
    DateTime? ImpersonationStartedAtUtc = null,
    string? ImpersonationStartReason = null,
    string? ImpersonationCorrelationId = null);

public sealed record ArtifactLifecycleVeto(string Code);

public interface IArtifactLifecycleAuthorizer
{
    Task<bool> CanActAsync(
        ArtifactMetadataDto artifact,
        ArtifactLifecycleAction action,
        CancellationToken cancellationToken = default);

    Task<bool> CanReadActivityAsync(
        ArtifactMetadataDto artifact,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Consumers contribute active-work checks without exposing their workflow
/// vocabulary to Foundation's lifecycle store.
/// </summary>
public interface IArtifactLifecycleReferenceVeto
{
    Task<ArtifactLifecycleVeto?> GetVetoAsync(
        ArtifactMetadataDto artifact,
        ArtifactLifecycleAction action,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// A future retention owner may add an explicit hold check. No hold policy is
/// selected by the Foundation lifecycle primitive itself.
/// </summary>
public interface IArtifactRetentionVeto
{
    Task<ArtifactLifecycleVeto?> GetVetoAsync(
        ArtifactMetadataDto artifact,
        CancellationToken cancellationToken = default);
}

public interface IArtifactLifecycleService
{
    Task<ArtifactLifecycleResult> TransitionAsync(
        ArtifactLifecycleRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ArtifactLifecycleActivityDto>> GetActivityAsync(
        Guid artifactId,
        int take = 25,
        CancellationToken cancellationToken = default);
}

public sealed record ArtifactRetentionCandidateQuery(
    DateTime DeletedBeforeUtc,
    int Take = 50);

public sealed record ArtifactRetentionCandidateResult(
    Guid ArtifactId,
    DateTime DeletedAtUtc,
    bool Eligible,
    IReadOnlyList<string> VetoCodes);

/// <summary>
/// Read-only planning input for a later retention owner. It never schedules
/// work, chooses a duration, or deletes an artifact.
/// </summary>
public interface IArtifactRetentionCandidateService
{
    Task<IReadOnlyList<ArtifactRetentionCandidateResult>> QueryDryRunAsync(
        ArtifactRetentionCandidateQuery query,
        CancellationToken cancellationToken = default);
}
