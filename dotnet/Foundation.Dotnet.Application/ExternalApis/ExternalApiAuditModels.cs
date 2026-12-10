namespace Foundation.Dotnet.Application.ExternalApis;

public enum ExternalApiAuditBodyState
{
    NotCaptured = 0,
    Empty = 1,
    Captured = 2,
    Truncated = 3,
    Unsupported = 4
}

public enum ExternalApiAuditEvidenceDebtState
{
    Pending = 1,
    Retrying = 2,
    Recovered = 3,
    PermanentGap = 4
}

public enum ExternalApiAuditErrorCode
{
    None = 0,
    HttpNonSuccess = 1,
    Cancelled = 2,
    Timeout = 3,
    TransportFailure = 4
}

public enum ExternalApiAuditDebtFailureCode
{
    AuditStoreUnavailable = 1,
    AuditStoreRejected = 2,
    RetryExhausted = 3
}

public enum ExternalApiAuditQuerySortField
{
    CompletedAtUtc = 1,
    StartedAtUtc = 2,
    DurationMs = 3,
    ProviderName = 4,
    EndpointName = 5,
    Outcome = 6,
    StatusCode = 7,
    AttemptOrdinal = 8,
    LogicalCallId = 9
}

public enum ExternalApiAuditQuerySortDirection
{
    Ascending = 1,
    Descending = 2
}

public sealed record ExternalApiAuditQuerySort(
    ExternalApiAuditQuerySortField Field,
    ExternalApiAuditQuerySortDirection Direction);

public sealed class ExternalApiAuditQueryRequest
{
    public const int MaximumResultCount = 100_000;
    public const int MaximumFilterValues = 32;
    public const long MaximumReturnedEvidenceBytes = 64L * 1024 * 1024;

    public DateTime StartUtcInclusive { get; init; }

    public DateTime EndUtcExclusive { get; init; }

    public IReadOnlyList<string> ProviderNames { get; init; } = [];

    public IReadOnlyList<string> EndpointNames { get; init; } = [];

    public IReadOnlyList<ExternalApiAttemptOutcome> Outcomes { get; init; } = [];

    public IReadOnlyList<int> StatusCodes { get; init; } = [];

    public Guid? AuditId { get; init; }

    public Guid? LogicalCallId { get; init; }

    public string? BusinessCorrelationId { get; init; }

    public bool BusinessCorrelationContains { get; init; }

    public IReadOnlyList<ExternalApiAuditQuerySort> Sorts { get; init; } = [];

    public int Skip { get; init; }

    public int Take { get; init; } = 100;

    public long MaximumEvidenceBytes { get; init; } = MaximumReturnedEvidenceBytes;
}

public sealed record ExternalApiAuditQuerySummary(
    int LogicalCallCount,
    int AttemptCount,
    int SucceededAttemptCount,
    int FailedAttemptCount,
    int CancelledAttemptCount,
    int PayloadEvidenceAttemptCount,
    int TruncatedAttemptCount);

public sealed record ExternalApiAuditQueryResult(
    ExternalApiAuditQuerySummary Summary,
    IReadOnlyList<ExternalApiAuditAttemptWriteModel> Items,
    int TotalCount,
    int Skip,
    int Take);

public sealed record ExternalApiAuditAggregationItem(
    Guid AuditId,
    Guid LogicalCallId,
    int AttemptOrdinal,
    DateTime CompletedAtUtc,
    ExternalApiAttemptOutcome Outcome,
    bool HasPayloadEvidence,
    bool Truncated);

public sealed record ExternalApiAuditAggregationResult(
    ExternalApiAuditQuerySummary Summary,
    IReadOnlyList<ExternalApiAuditAggregationItem> Items,
    int TotalCount);

public interface IExternalApiAuditQueryService
{
    Task<ExternalApiAuditQueryResult> QueryAsync(
        ExternalApiAuditQueryRequest request,
        CancellationToken cancellationToken = default);

    Task<ExternalApiAuditAggregationResult> QueryAggregationAsync(
        ExternalApiAuditQueryRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record ExternalApiAuditBodyEvidence(
    ExternalApiAuditBodyState State,
    string? Content,
    long OriginalByteCount,
    long RedactedByteCount,
    string? RedactedSha256,
    bool Truncated,
    DateTime? PayloadExpiresAtUtc);

public sealed class ExternalApiAuditAttemptWriteModel
{
    public const int MaximumAttemptOrdinal = 16;

    public Guid Id { get; init; } = Guid.NewGuid();

    public Guid LogicalCallId { get; init; }

    public string? BusinessCorrelationId { get; init; }

    public Guid? OriginalActorUserId { get; init; }

    public Guid? EffectiveSubjectUserId { get; init; }

    public Guid? ImpersonationSessionId { get; init; }

    public DateTime? ImpersonationStartedAtUtc { get; init; }

    public DateTime? ImpersonationAbsoluteExpiresAtUtc { get; init; }

    public string? ImpersonationStartReason { get; init; }

    public string? ImpersonationCorrelationId { get; init; }

    public int AttemptOrdinal { get; init; }

    public string ProviderName { get; init; } = string.Empty;

    public string EndpointName { get; init; } = string.Empty;

    public string AuditManifestVersion { get; init; } = string.Empty;

    public string HttpMethod { get; init; } = string.Empty;

    public string? Scheme { get; init; }

    public string? Host { get; init; }

    public string Path { get; init; } = string.Empty;

    public string QueryNamesJson { get; init; } = "[]";

    public DateTime StartedAtUtc { get; init; }

    public DateTime CompletedAtUtc { get; init; }

    public long DurationMs { get; init; }

    public ExternalApiAttemptOutcome Outcome { get; init; }

    public int? StatusCode { get; init; }

    public ExternalApiAuditErrorCode ErrorCode { get; init; }

    public string RequestHeadersJson { get; init; } = "{}";

    public string ResponseHeadersJson { get; init; } = "{}";

    public ExternalApiAuditBodyEvidence RequestBody { get; init; } =
        new(ExternalApiAuditBodyState.NotCaptured, null, 0, 0, null, false, null);

    public ExternalApiAuditBodyEvidence ResponseBody { get; init; } =
        new(ExternalApiAuditBodyState.NotCaptured, null, 0, 0, null, false, null);

    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
}

public sealed record ExternalApiAuditAttemptCaptureModel
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LogicalCallId { get; init; }
    public string? BusinessCorrelationId { get; init; }
    public Guid? OriginalActorUserId { get; init; }
    public Guid? EffectiveSubjectUserId { get; init; }
    public Guid? ImpersonationSessionId { get; init; }
    public DateTime? ImpersonationStartedAtUtc { get; init; }
    public DateTime? ImpersonationAbsoluteExpiresAtUtc { get; init; }
    public string? ImpersonationStartReason { get; init; }
    public string? ImpersonationCorrelationId { get; init; }
    public int AttemptOrdinal { get; init; }
    public string ProviderName { get; init; } = string.Empty;
    public string EndpointName { get; init; } = string.Empty;
    public string HttpMethod { get; init; } = string.Empty;
    public string? Scheme { get; init; }
    public string? Host { get; init; }
    public string Path { get; init; } = string.Empty;
    public IReadOnlyCollection<string> QueryNames { get; init; } = [];
    public DateTime StartedAtUtc { get; init; }
    public DateTime CompletedAtUtc { get; init; }
    public long DurationMs { get; init; }
    public ExternalApiAttemptOutcome Outcome { get; init; }
    public int? StatusCode { get; init; }
    public ExternalApiAuditErrorCode ErrorCode { get; init; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> RequestHeaders { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string, IReadOnlyList<string>> ResponseHeaders { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
    public string? RequestBody { get; init; }
    public string? ResponseBody { get; init; }
    public bool RequestAvailable { get; init; } = true;
    public bool ResponseAvailable { get; init; } = true;
    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
}

public interface IExternalApiAuditRedactor
{
    ExternalApiAuditBodyEvidence RedactBody(
        string? body,
        bool capture,
        int maximumBytes,
        IReadOnlyCollection<string> allowedJsonPointers,
        IReadOnlyCollection<string> sensitiveJsonFields,
        DateTime completedAtUtc);

    string RedactHeaders(
        IReadOnlyDictionary<string, IReadOnlyList<string>> headers,
        IReadOnlyCollection<string> includedHeaders,
        IReadOnlyCollection<string> sensitiveHeaders);

    string CaptureQueryNames(IEnumerable<string> names);
}

public static class ExternalApiAuditEvidenceDebtPolicy
{
    public const int MaximumAttempts = 8;
    public const int DefaultMaximumAttempts = MaximumAttempts;
    public const int DefaultMaximumItemsPerPoll = 16;
    public static readonly TimeSpan MinimumRetryDelay = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaximumRetryDelay = TimeSpan.FromHours(1);
    public static readonly TimeSpan MinimumLeaseDuration = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaximumLeaseDuration = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan DefaultInitialRetryDelay = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan DefaultLeaseDuration = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(5);

    public static TimeSpan RetryDelay(int attemptCount)
    {
        if (attemptCount is < 1 or >= MaximumAttempts)
        {
            throw new ArgumentOutOfRangeException(nameof(attemptCount));
        }

        var seconds = Math.Pow(2, attemptCount - 1);
        return TimeSpan.FromSeconds(Math.Min(seconds, MaximumRetryDelay.TotalSeconds));
    }

    public static void ValidateEnqueue(
        Guid id,
        Guid auditAttemptId,
        int maximumAttempts,
        TimeSpan firstRetryDelay,
        ExternalApiAuditDebtFailureCode failureCode)
    {
        if (id == Guid.Empty || auditAttemptId == Guid.Empty ||
            maximumAttempts is < 1 or > MaximumAttempts ||
            !IsRetryDelay(firstRetryDelay) ||
            !Enum.IsDefined(failureCode))
        {
            throw new ArgumentException("Audit evidence debt enqueue values are invalid.", nameof(id));
        }
    }

    public static void ValidateClaim(string workerId, TimeSpan leaseDuration)
    {
        if (string.IsNullOrWhiteSpace(workerId) || workerId.Length > 128 ||
            leaseDuration < MinimumLeaseDuration || leaseDuration > MaximumLeaseDuration)
        {
            throw new ArgumentException("Audit evidence debt claim values are invalid.", nameof(workerId));
        }
    }

    public static void ValidateRetry(int attemptCount, int maximumAttempts, TimeSpan retryDelay)
    {
        if (maximumAttempts is < 1 or > MaximumAttempts ||
            attemptCount is < 1 || attemptCount >= maximumAttempts ||
            !IsRetryDelay(retryDelay))
        {
            throw new InvalidOperationException("Audit evidence debt retry is outside the bounded policy.");
        }
    }

    public static void ValidatePermanentGap(int attemptCount, int maximumAttempts)
    {
        if (maximumAttempts is < 1 or > MaximumAttempts || attemptCount != maximumAttempts)
        {
            throw new InvalidOperationException("A permanent audit gap requires exhausted bounded retries.");
        }
    }

    public static bool CanTransition(
        ExternalApiAuditEvidenceDebtState from,
        ExternalApiAuditEvidenceDebtState to) =>
        from switch
        {
            ExternalApiAuditEvidenceDebtState.Pending =>
                to is ExternalApiAuditEvidenceDebtState.Retrying or
                    ExternalApiAuditEvidenceDebtState.Recovered or
                    ExternalApiAuditEvidenceDebtState.PermanentGap,
            ExternalApiAuditEvidenceDebtState.Retrying =>
                to is ExternalApiAuditEvidenceDebtState.Retrying or
                    ExternalApiAuditEvidenceDebtState.Recovered or
                    ExternalApiAuditEvidenceDebtState.PermanentGap,
            ExternalApiAuditEvidenceDebtState.Recovered or
                ExternalApiAuditEvidenceDebtState.PermanentGap => false,
            _ => false
        };

    private static bool IsRetryDelay(TimeSpan value) =>
        value >= MinimumRetryDelay && value <= MaximumRetryDelay;
}
