namespace Foundation.Dotnet.Application.BackgroundJobs;

public sealed class BackgroundJobFilter
{
    public BackgroundJobStatus? Status { get; set; }

    public string? JobType { get; set; }

    public string? QueueName { get; set; }

    public DateTime? CreatedFromUtc { get; set; }

    public DateTime? CreatedToUtc { get; set; }

    public DateTime? StartedFromUtc { get; set; }

    public DateTime? StartedToUtc { get; set; }

    public DateTime? CompletedFromUtc { get; set; }

    public DateTime? CompletedToUtc { get; set; }

    public string? CreatedByUserName { get; set; }

    public string? CorrelationId { get; set; }

    public string? TraceId { get; set; }

    public string? Search { get; set; }

    public int Skip { get; set; }

    public int Take { get; set; } = 50;
}

public sealed record BackgroundJobListItem(
    Guid Id,
    string JobType,
    BackgroundJobStatus Status,
    int Priority,
    string QueueName,
    DateTime CreatedAtUtc,
    DateTime ScheduledAtUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    int AttemptCount,
    int MaxAttempts,
    string? ProgressMessage,
    decimal? ProgressPercent,
    long? ProgressCurrent,
    long? ProgressTotal,
    string? CreatedByUserName,
    string? CorrelationId,
    string? LastErrorType,
    string? LastErrorMessage);

public sealed record BackgroundJobDetail(
    Guid Id,
    string JobType,
    string? PayloadType,
    string? PayloadJson,
    BackgroundJobStatus Status,
    int Priority,
    string QueueName,
    DateTime CreatedAtUtc,
    DateTime ScheduledAtUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    int AttemptCount,
    int MaxAttempts,
    DateTime? NextAttemptAtUtc,
    string? LockedBy,
    DateTime? LockedUntilUtc,
    DateTime? HeartbeatAtUtc,
    string? LastErrorType,
    string? LastErrorMessage,
    string? LastErrorStackTrace,
    string? ProgressMessage,
    decimal? ProgressPercent,
    long? ProgressCurrent,
    long? ProgressTotal,
    DateTime? ProgressUpdatedAtUtc,
    Guid? ResultArtifactId,
    string? ResultArtifactType,
    string? ResultSummaryJson,
    string? CorrelationId,
    string? TraceId,
    string? RequestId,
    Guid? CreatedByAuditLogId,
    string? CreatedByUserId,
    string? CreatedByUserName,
    string? CreatedByCompanyId,
    string? CreatedByCompanyName,
    DateTime? CancellationRequestedAtUtc,
    string? CancellationReason,
    DateTime UpdatedAtUtc,
    string? OriginalActorUserId = null,
    string? EffectiveSubjectUserId = null,
    Guid? ImpersonationSessionId = null,
    DateTime? ImpersonationStartedAtUtc = null,
    DateTime? ImpersonationAbsoluteExpiresAtUtc = null,
    string? ImpersonationStartReason = null,
    string? ImpersonationCorrelationId = null);

public sealed record BackgroundJobEventItem(
    Guid Id,
    Guid BackgroundJobId,
    DateTime CreatedAtUtc,
    string EventType,
    string Severity,
    string? Message,
    BackgroundJobStatus? StatusBefore,
    BackgroundJobStatus? StatusAfter,
    decimal? ProgressPercent,
    long? ProgressCurrent,
    long? ProgressTotal,
    string? DataJson,
    string? ExceptionType,
    string? ExceptionMessage,
    string? ExceptionStackTrace);

public sealed class BackgroundJobCancelRequest
{
    public string? Reason { get; set; }
}
