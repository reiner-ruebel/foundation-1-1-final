namespace Foundation.Dotnet.Application.MigrationRuns;

/// <summary>
/// The small durable lifecycle for a caller-owned migration intent. The
/// descriptors carried by this contract are opaque, bounded values supplied
/// by the caller; this API neither derives nor interprets them.
/// </summary>
public enum MigrationRunState
{
    Created = 1,
    Active = 2,
    Cancelled = 3,
    Completed = 4,
    Failed = 5
}

/// <summary>
/// The bounded, client-safe classification for an aggregate reconciliation
/// envelope. It deliberately carries no individual result or exception detail.
/// </summary>
public enum MigrationReconciliationOutcome
{
    Completed = 1,
    Exception = 2
}

public sealed class CreateMigrationRunRequest
{
    /// <summary>
    /// Opaque caller-owned key used to make one creation intent retry-safe.
    /// It is transformed to a fixed fingerprint for uniqueness arbitration
    /// and is never returned by this contract.
    /// </summary>
    public string IntentKey { get; init; } = string.Empty;

    /// <summary>Opaque deterministic fingerprint of the complete intent.</summary>
    public string IntentFingerprint { get; init; } = string.Empty;

    /// <summary>Opaque fingerprint of the governing contract version.</summary>
    public string ContractFingerprint { get; init; } = string.Empty;

    /// <summary>Opaque fingerprint of the caller's mapping version.</summary>
    public string MappingFingerprint { get; init; } = string.Empty;
}

public sealed class RecordMigrationCrosswalkRequest
{
    public Guid RunId { get; init; }

    /// <summary>Caller-defined opaque kind discriminator.</summary>
    public string EntityKind { get; init; } = string.Empty;

    /// <summary>
    /// Caller-supplied deterministic opaque reference. Foundation does not
    /// construct, transform, log, or expose this value.
    /// </summary>
    public string OpaqueReference { get; init; } = string.Empty;

    /// <summary>Opaque reference for the corresponding recorded endpoint.</summary>
    public string CounterpartReference { get; init; } = string.Empty;

    /// <summary>Opaque fingerprint used to reject a contradictory replay.</summary>
    public string IntentFingerprint { get; init; } = string.Empty;
}

/// <summary>
/// Links one durable migration run to one already-durable Foundation
/// background operation. This request neither creates nor starts an
/// operation.
/// </summary>
public sealed class AssociateMigrationRunOperationRequest
{
    public Guid RunId { get; init; }

    public Guid OperationId { get; init; }
}

/// <summary>
/// Links a run to an already durable Foundation artifact. This request does
/// not acquire, read, create, or otherwise operate on artifact content.
/// </summary>
public sealed class LinkMigrationRunArtifactRequest
{
    public Guid RunId { get; init; }

    public Guid ArtifactId { get; init; }
}

/// <summary>
/// Stores a bounded aggregate reconciliation result. The optional evidence
/// artifact must already be durably linked to the same migration run.
/// </summary>
public sealed class RecordMigrationReconciliationRequest
{
    public Guid RunId { get; init; }

    public MigrationReconciliationOutcome Outcome { get; init; }

    public int TotalCount { get; init; }

    public int MatchedCount { get; init; }

    public int ExceptionCount { get; init; }

    public Guid? EvidenceArtifactId { get; init; }
}

/// <summary>
/// Client-safe run projection. It deliberately excludes all caller-supplied
/// opaque keys, references, and fingerprints.
/// </summary>
public sealed record MigrationRunRecord(
    Guid Id,
    MigrationRunState State,
    DateTime CreatedAtUtc,
    DateTime? ActivatedAtUtc,
    DateTime? CancellationRecordedAtUtc,
    DateTime? TerminalAtUtc);

/// <summary>
/// Client-safe crosswalk projection. It deliberately excludes the opaque
/// values that define a caller's mapping.
/// </summary>
public sealed record MigrationCrosswalkRecord(
    Guid Id,
    Guid RunId,
    DateTime CreatedAtUtc,
    bool ReusedExisting = false);

/// <summary>
/// Client-safe durable association. Future execution of the linked run must
/// use the existing <see cref="Foundation.Dotnet.Application.BackgroundJobs.IBackgroundOperationContext"/>
/// for checkpoints, cancellation observation, fenced recovery, and terminal
/// effects; this association has no separate operation lifecycle.
/// </summary>
public sealed record MigrationRunOperationAssociationRecord(
    Guid RunId,
    Guid OperationId,
    DateTime CreatedAtUtc,
    bool ReusedExisting = false);

/// <summary>
/// Client-safe immutable evidence link. It intentionally contains no artifact
/// metadata, content, path, URL, owner, or caller-owned opaque value.
/// </summary>
public sealed record MigrationRunArtifactAssociationRecord(
    Guid RunId,
    Guid ArtifactId,
    DateTime CreatedAtUtc,
    bool ReusedExisting = false);

/// <summary>
/// Client-safe aggregate reconciliation envelope. It intentionally excludes
/// individual references, raw exception detail, payloads, and unbounded text.
/// </summary>
public sealed record MigrationRunReconciliationRecord(
    Guid RunId,
    MigrationReconciliationOutcome Outcome,
    int TotalCount,
    int MatchedCount,
    int ExceptionCount,
    Guid? EvidenceArtifactId,
    DateTime CreatedAtUtc,
    DateTime CompletedAtUtc,
    bool ReusedExisting = false);

public sealed class MigrationRunIdempotencyConflictException(string message) : InvalidOperationException(message);

public sealed class MigrationCrosswalkConflictException(string message) : InvalidOperationException(message);

public sealed class MigrationRunStateConflictException(string message) : InvalidOperationException(message);

public sealed class MigrationRunOperationAssociationConflictException(string message) : InvalidOperationException(message);

public sealed class MigrationRunOperationStateConflictException(string message) : InvalidOperationException(message);

public sealed class MigrationRunArtifactAssociationConflictException(string message) : InvalidOperationException(message);

public sealed class MigrationRunReconciliationConflictException(string message) : InvalidOperationException(message);

public interface IMigrationRunService
{
    Task<MigrationRunRecord> CreateAsync(
        CreateMigrationRunRequest request,
        CancellationToken cancellationToken = default);

    Task<MigrationRunRecord?> GetAsync(
        Guid runId,
        CancellationToken cancellationToken = default);

    Task<MigrationRunRecord> ActivateAsync(
        Guid runId,
        CancellationToken cancellationToken = default);

    Task<MigrationRunRecord> CancelAsync(
        Guid runId,
        CancellationToken cancellationToken = default);

    Task<MigrationRunRecord> CompleteAsync(
        Guid runId,
        CancellationToken cancellationToken = default);

    Task<MigrationRunRecord> FailAsync(
        Guid runId,
        CancellationToken cancellationToken = default);

    Task<MigrationCrosswalkRecord> RecordCrosswalkAsync(
        RecordMigrationCrosswalkRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists one immutable association to an existing eligible operation.
    /// It never enqueues work or starts a worker.
    /// </summary>
    Task<MigrationRunOperationAssociationRecord> AssociateOperationAsync(
        AssociateMigrationRunOperationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists an immutable link to an existing artifact. It never reads or
    /// writes artifact content and never changes artifact lifecycle state.
    /// </summary>
    Task<MigrationRunArtifactAssociationRecord> LinkArtifactAsync(
        LinkMigrationRunArtifactRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists one immutable aggregate-only reconciliation envelope. It does
    /// not calculate reconciliation results or execute any migration work.
    /// </summary>
    Task<MigrationRunReconciliationRecord> RecordReconciliationAsync(
        RecordMigrationReconciliationRequest request,
        CancellationToken cancellationToken = default);
}
