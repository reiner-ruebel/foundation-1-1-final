using Foundation.Dotnet.Application.Audit;

namespace Foundation.Dotnet.Application.BackgroundJobs;

/// <summary>
/// The durable operation view of a background job. It is deliberately free of
/// application workflow and artifact vocabulary.
/// </summary>
public interface IBackgroundOperationContext : IJobReporter
{
    Guid OperationId { get; }

    FoundationExecutionContextSnapshot ExecutionContext => FoundationExecutionContextSnapshot.Empty;

    /// <summary>
    /// The immutable persisted delivery intent. It is intentionally absent
    /// from client-safe operation status projections.
    /// </summary>
    BackgroundOperationDeliveryPreference DeliveryPreference => BackgroundOperationDeliveryPreference.None;

    CancellationToken CancellationToken { get; }

    /// <summary>A stable producer key for one named terminal effect.</summary>
    string GetTerminalEffectKey(string effectName);

    Task<BackgroundOperationCheckpointResult> CheckpointAsync(
        BackgroundOperationCheckpoint checkpoint,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reserves one durable terminal effect while this execution owns its
    /// fenced lease. A completed effect returns its durable result reference;
    /// an abandoned reservation can be recovered by a later lease owner.
    /// </summary>
    Task<BackgroundOperationTerminalEffectReservation> ReserveTerminalEffectAsync(
        string effectName,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Completes a reserved terminal effect after the consumer has produced
    /// its durable result. This protects the effect and its framework event
    /// inside Foundation's boundary; it is not a claim of exactly-once
    /// delivery to an arbitrary external provider.
    /// </summary>
    Task<BackgroundOperationTerminalEffectResult> CompleteTerminalEffectAsync(
        string effectName,
        string resultReference,
        CancellationToken cancellationToken = default);
}

public sealed record FoundationImpersonatedBackgroundJobAuthorizationRequest(
    Guid OperationId,
    string JobType,
    string PayloadJson,
    FoundationExecutionContextSnapshot ExecutionContext);

/// <summary>
/// Host-owned pickup authorization for durable work created by an
/// impersonated session. Foundation's default denies every such pickup.
/// </summary>
public interface IFoundationImpersonatedBackgroundJobPolicy
{
    Task<bool> CanExecuteAsync(
        FoundationImpersonatedBackgroundJobAuthorizationRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Optional handler contract for work that uses durable checkpoints and
/// terminal-effect keys. Existing <see cref="IBackgroundJobHandler{TPayload}"/>
/// implementations continue to run unchanged.
/// </summary>
public interface IBackgroundOperationHandler<TPayload> : IBackgroundJobHandler<TPayload>
{
    Task ExecuteAsync(
        TPayload payload,
        IBackgroundOperationContext operation,
        CancellationToken cancellationToken);
}

public sealed class BackgroundOperationCheckpoint
{
    public string Key { get; set; } = string.Empty;

    public int Ordinal { get; set; }

    public BackgroundOperationCheckpointState State { get; set; } = BackgroundOperationCheckpointState.Completed;

    public string? Message { get; set; }

    public decimal? ProgressPercent { get; set; }

    public long? Current { get; set; }

    public long? Total { get; set; }
}

public enum BackgroundOperationCheckpointState
{
    Started = 1,
    Completed = 2,
    Cancelled = 3
}

public enum BackgroundOperationTerminalEffectState
{
    Reserved = 1,
    Completed = 2
}

public sealed record BackgroundOperationCheckpointResult(
    Guid CheckpointId,
    bool AlreadyRecorded,
    bool CancellationRequested,
    CancellationToken CancellationToken)
{
    public void ThrowIfCancellationRequested() => CancellationToken.ThrowIfCancellationRequested();
}

public sealed record BackgroundOperationTerminalEffectResult(
    string EffectKey,
    bool Completed,
    string? ResultReference);

public sealed record BackgroundOperationTerminalEffectReservation(
    string EffectKey,
    bool IsCompleted,
    bool ReservedByCurrentLease,
    string? ResultReference);

/// <summary>
/// Raised when a handler attempts to persist operational state after its
/// claim was reclaimed or its lease expired. The worker treats it as a
/// cancellation signal and must not terminalize the stale execution.
/// </summary>
public sealed class BackgroundOperationLeaseLostException(string message) : OperationCanceledException(message);

public sealed record BackgroundOperationStatus(
    Guid OperationId,
    string JobType,
    BackgroundJobStatus Status,
    DateTime CreatedAtUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    int AttemptCount,
    int MaxAttempts,
    string? ProgressMessage,
    decimal? ProgressPercent,
    long? ProgressCurrent,
    long? ProgressTotal,
    DateTime? CancellationRequestedAtUtc,
    IReadOnlyList<BackgroundOperationCheckpointItem> Checkpoints,
    IReadOnlyList<BackgroundOperationHistoryItem> History,
    string? StatusSummary = null);

/// <summary>
/// Canonical client-safe operation snapshot. This is deliberately a copy of
/// the persisted owner projection rather than a transport-specific status
/// model, so polling and live reconciliation always read the same truth.
/// </summary>
public sealed record LiveOperationStatusSnapshot(
    Guid OperationId,
    string JobType,
    BackgroundJobStatus Status,
    DateTime CreatedAtUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    int AttemptCount,
    int MaxAttempts,
    string? ProgressMessage,
    decimal? ProgressPercent,
    long? ProgressCurrent,
    long? ProgressTotal,
    DateTime? CancellationRequestedAtUtc,
    IReadOnlyList<BackgroundOperationCheckpointItem> Checkpoints,
    IReadOnlyList<BackgroundOperationHistoryItem> History,
    string? StatusSummary)
{
    public static LiveOperationStatusSnapshot From(BackgroundOperationStatus operation) =>
        new(
            operation.OperationId,
            operation.JobType,
            operation.Status,
            operation.CreatedAtUtc,
            operation.StartedAtUtc,
            operation.CompletedAtUtc,
            operation.AttemptCount,
            operation.MaxAttempts,
            operation.ProgressMessage,
            operation.ProgressPercent,
            operation.ProgressCurrent,
            operation.ProgressTotal,
            operation.CancellationRequestedAtUtc,
            operation.Checkpoints,
            operation.History,
            operation.StatusSummary);
}

/// <summary>
/// Reads the sole client-safe snapshot from the existing owner-scoped durable
/// operation projection. It has no transport, cache, or client-state role.
/// </summary>
public interface ILiveOperationStatusSnapshotQueryService
{
    Task<LiveOperationStatusSnapshot?> GetForOwnerAsync(
        Guid operationId,
        string ownerUserId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// A post-commit, best-effort invalidation hint. Consumers always reconcile by
/// reading <see cref="ILiveOperationStatusSnapshotQueryService"/>; a hint is
/// never a transition, replay record, or second status ledger.
/// </summary>
public interface ILiveOperationStatusPublisher
{
    Task PublishAsync(
        Guid operationId,
        LiveOperationStatusChangeKind changeKind,
        CancellationToken cancellationToken = default);
}

public enum LiveOperationStatusChangeKind
{
    Queued = 1,
    Claimed = 2,
    Progress = 3,
    Checkpoint = 4,
    CancellationRequested = 5,
    RetryScheduled = 6,
    Succeeded = 7,
    Failed = 8,
    Cancelled = 9,
    DeadLettered = 10,
    TerminalEffectCompleted = 11
}

/// <summary>
/// Makes process-local emission coalescing deterministic in focused tests.
/// It is not a distributed clock or delivery guarantee.
/// </summary>
public interface ILiveOperationStatusClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemLiveOperationStatusClock : ILiveOperationStatusClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}

/// <summary>
/// Used when a host has not enabled the live adapter. Durable operations never
/// depend on a subscriber existing.
/// </summary>
public sealed class NullLiveOperationStatusPublisher : ILiveOperationStatusPublisher
{
    public Task PublishAsync(
        Guid operationId,
        LiveOperationStatusChangeKind changeKind,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed record BackgroundOperationCheckpointItem(
    string Key,
    int Ordinal,
    BackgroundOperationCheckpointState State,
    string? Message,
    decimal? ProgressPercent,
    long? Current,
    long? Total,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>
/// Privacy-safe owner history. It intentionally excludes payload, event data,
/// exception type/message/stack trace, lease holder, and cancellation reason.
/// </summary>
public sealed record BackgroundOperationHistoryItem(
    DateTime CreatedAtUtc,
    string EventType,
    string Severity,
    string? Message,
    BackgroundJobStatus? StatusBefore,
    BackgroundJobStatus? StatusAfter,
    decimal? ProgressPercent,
    long? ProgressCurrent,
    long? ProgressTotal);

public sealed record BackgroundOperationRetainedState(bool JobExists, bool LeaseOrLockPresent,
    bool ExactlyOneExpectedReservedEffect);

public interface IBackgroundOperationQueryService
{
    /// <summary>Host admission metadata only: checks every retained effect state
    /// globally, including orphan records. Does not expose owner or result content.
    /// Hosts must apply their own authorization; unsupported adapters fail closed.</summary>
    Task<bool> HasRetainedTerminalEffectsAsync(Guid operationId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("background-effect-existence-unavailable");

    /// <summary>Closed trusted-host metadata, including orphan/all-state effects; no raw lease or diagnostics.</summary>
    Task<BackgroundOperationRetainedState> GetRetainedStateAsync(Guid operationId, string expectedEffect,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("background-operation-retained-state-query-unavailable");

    Task<BackgroundOperationStatus?> GetForOwnerAsync(
        Guid operationId,
        string ownerUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one completed terminal-effect result through the same owner
    /// boundary as operation status. Consumers can use a durable effect as an
    /// authoritative workflow decision without exposing arbitrary operation
    /// payload or diagnostic state.
    /// </summary>
    Task<string?> GetCompletedTerminalEffectForOwnerAsync(
        Guid operationId,
        string ownerUserId,
        string effectName,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);

    /// <summary>
    /// Atomically resolves one caller/worker decision through the owner
    /// boundary. The first completed value wins; a later contender receives
    /// that durable winner rather than overwriting it.
    /// </summary>
    Task<string?> ResolveTerminalDecisionForOwnerAsync(
        Guid operationId,
        string ownerUserId,
        string effectName,
        string proposedResult,
        CancellationToken cancellationToken = default) =>
        GetCompletedTerminalEffectForOwnerAsync(
            operationId,
            ownerUserId,
            effectName,
            cancellationToken);
}

public sealed class BackgroundOperationCleanupRequest
{
    public bool DryRun { get; set; } = true;

    public int Take { get; set; } = 250;

    public DateTime? NowUtc { get; set; }
}

public sealed record BackgroundOperationCleanupResult(
    bool DryRun,
    int EligibleCount,
    int DeletedCount,
    int VetoedCount,
    IReadOnlyList<Guid> OperationIds);

public sealed record BackgroundOperationCleanupCandidate(
    Guid OperationId,
    string JobType,
    BackgroundJobStatus Status,
    DateTime CompletedAtUtc);

/// <summary>
/// A consumer can keep its operation record without granting Foundation any
/// knowledge of the consumer's artifact or lifecycle policy.
/// </summary>
public interface IBackgroundOperationReferenceVeto
{
    Task<bool> IsReferencedAsync(
        BackgroundOperationCleanupCandidate operation,
        CancellationToken cancellationToken = default);
}

public interface IBackgroundOperationMaintenanceService
{
    Task<BackgroundOperationCleanupResult> CleanupAsync(
        BackgroundOperationCleanupRequest request,
        CancellationToken cancellationToken = default);
}

public sealed class BackgroundJobIdempotencyConflictException(string message) : InvalidOperationException(message);

/// <summary>
/// A deliberately small operation-level choice. It is neither a global user
/// preference nor a producer/recipient policy.
/// </summary>
public enum BackgroundOperationDeliveryPreference
{
    None = 0,
    Email = 1
}
