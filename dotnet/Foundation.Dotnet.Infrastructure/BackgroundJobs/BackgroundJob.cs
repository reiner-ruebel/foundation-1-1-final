using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.MigrationRuns;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

public sealed class BackgroundJob
{
    public Guid Id { get; set; }

    public string JobType { get; set; } = string.Empty;

    public string? PayloadType { get; set; }

    public string PayloadJson { get; set; } = string.Empty;

    public BackgroundJobStatus Status { get; set; }

    public int Priority { get; set; }

    public string QueueName { get; set; } = "default";

    public BackgroundOperationDeliveryPreference DeliveryPreference { get; set; } =
        BackgroundOperationDeliveryPreference.None;

    public string? IdempotencyKey { get; set; }

    public string? PayloadIntentHash { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ScheduledAtUtc { get; set; }

    public DateTime? StartedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public int AttemptCount { get; set; }

    public int MaxAttempts { get; set; }

    public DateTime? NextAttemptAtUtc { get; set; }

    public string? LockedBy { get; set; }

    /// <summary>
    /// A new opaque claim token is generated for every successful lease. It
    /// fences stale executions even when two hosts share a WorkerId string.
    /// </summary>
    public Guid? LeaseToken { get; set; }

    public DateTime? LockedUntilUtc { get; set; }

    public DateTime? HeartbeatAtUtc { get; set; }

    public string? LastErrorType { get; set; }

    public string? LastErrorMessage { get; set; }

    public string? LastErrorStackTrace { get; set; }

    public string? ProgressMessage { get; set; }

    public decimal? ProgressPercent { get; set; }

    public long? ProgressCurrent { get; set; }

    public long? ProgressTotal { get; set; }

    public DateTime? ProgressUpdatedAtUtc { get; set; }

    public Guid? ResultArtifactId { get; set; }

    public string? ResultArtifactType { get; set; }

    public string? ResultSummaryJson { get; set; }

    public string? CorrelationId { get; set; }

    public string? TraceId { get; set; }

    public string? RequestId { get; set; }

    public Guid? CreatedByAuditLogId { get; set; }

    public string? CreatedByUserId { get; set; }

    public string? CreatedByUserName { get; set; }

    public string? CreatedByCompanyId { get; set; }

    public string? CreatedByCompanyName { get; set; }

    public string? OriginalActorUserId { get; set; }

    public string? EffectiveSubjectUserId { get; set; }

    public Guid? ImpersonationSessionId { get; set; }

    public DateTime? ImpersonationStartedAtUtc { get; set; }

    public DateTime? ImpersonationAbsoluteExpiresAtUtc { get; set; }

    public string? ImpersonationStartReason { get; set; }

    public string? ImpersonationCorrelationId { get; set; }

    public DateTime? CancellationRequestedAtUtc { get; set; }

    public string? CancellationReason { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public List<BackgroundJobEvent> Events { get; set; } = [];

    public List<BackgroundJobCheckpoint> Checkpoints { get; set; } = [];

    public List<BackgroundJobTerminalEffect> TerminalEffects { get; set; } = [];

    public MigrationRunOperationAssociation? MigrationRunOperationAssociation { get; set; }
}
