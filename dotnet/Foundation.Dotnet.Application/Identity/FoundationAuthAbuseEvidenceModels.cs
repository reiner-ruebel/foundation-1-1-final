namespace Foundation.Dotnet.Application.Identity;

/// <summary>
/// Separately configured, privacy-safe evidence for authentication-abuse observations.
/// Leaving <see cref="CohortTokenSecret"/> empty keeps the feature inert, even when
/// <see cref="Enabled"/> is set accidentally.
/// </summary>
public sealed class FoundationAuthAbuseEvidenceOptions
{
    public bool Enabled { get; set; }

    /// <summary>
    /// A dedicated HMAC secret, optionally resolved from ${ENVIRONMENT_VARIABLE}.
    /// This must not reuse an authentication, JWT, or delivery secret.
    /// </summary>
    public string? CohortTokenSecret { get; set; }

    public string CohortTokenVersion { get; set; } = "v1";

    public int RetentionDays { get; set; } = 365;

    public int ScannerWindowSeconds { get; set; } = 600;

    public int ScannerDistinctUnknownAccountThreshold { get; set; } = 24;

    public int PeriodicAggregateIntervalMinutes { get; set; } = 5;
}

public enum FoundationAuthAbuseEvidenceKind
{
    BlockStart = 1,
    BlockAggregate = 2,
    Recovery = 3,
    ScannerStart = 4,
    ScannerAggregate = 5,
    ScannerRecovery = 6
}

public sealed record FoundationAuthAbuseEvidenceObservation(
    string? DirectSourceAddress,
    string? AccountKey,
    FoundationAuthAbusePhase Phase,
    bool KnownUser,
    FoundationAuthAbuseDecision? GuardDecision = null);

public sealed record FoundationAuthAbuseScannerSignal(
    Guid EventId,
    DateTime OccurredAtUtc,
    string AuthPhase,
    int FailureCount,
    int DistinctUnknownAccountCount,
    DateTime WindowStartedAtUtc,
    DateTime WindowEndsAtUtc,
    string SourceCohortToken);

public interface IFoundationAuthAbuseEvidenceScannerObserver
{
    Task OnScannerStartedAsync(
        FoundationAuthAbuseScannerSignal signal,
        CancellationToken cancellationToken = default);
}

public interface IFoundationAuthAbuseEvidenceService
{
    Task ObserveFailureAsync(
        FoundationAuthAbuseEvidenceObservation observation,
        CancellationToken cancellationToken = default);

    Task ObserveBlockedAsync(
        FoundationAuthAbuseEvidenceObservation observation,
        CancellationToken cancellationToken = default);

    Task ObserveSuccessAsync(
        FoundationAuthAbuseEvidenceObservation observation,
        CancellationToken cancellationToken = default);
}

public interface IFoundationAuthAbuseEvidenceMaintenanceService
{
    Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default);
}

public sealed class FoundationAuthAbuseEvidenceFilter
{
    public DateTime? OccurredFromUtc { get; set; }

    public DateTime? OccurredToUtc { get; set; }

    public string? Search { get; set; }

    public string? EventKind { get; set; }

    public string? AuthPhase { get; set; }

    public string? Classifier { get; set; }

    public string? CohortAlias { get; set; }

    public bool? KnownUser { get; set; }

    public int Skip { get; set; }

    public int Take { get; set; } = 100;

    public FoundationAuthAbuseEvidenceSortField SortBy { get; set; } = FoundationAuthAbuseEvidenceSortField.OccurredAtUtc;

    public bool SortDescending { get; set; } = true;
}

public enum FoundationAuthAbuseEvidenceSortField
{
    OccurredAtUtc = 1,
    EventKind = 2,
    AuthPhase = 3,
    CohortAlias = 4,
    ObservationCount = 5,
    DistinctUnknownAccountCount = 6
}

public sealed record FoundationAuthAbuseEvidenceProjection(
    Guid EventId,
    DateTime OccurredAtUtc,
    string EventKind,
    string AuthPhase,
    bool? KnownUser,
    string CohortAlias,
    DateTime WindowStartedAtUtc,
    DateTime WindowEndsAtUtc,
    int ObservationCount,
    int DistinctUnknownAccountCount,
    string Classifier,
    string RecoveryState);

public sealed record FoundationAuthAbuseEvidenceSummary(
    int TotalCount,
    int BlockStartCount,
    int ScannerStartCount,
    int RecoveryCount,
    int DistinctCohortAliasCount);

public sealed record FoundationAuthAbuseEvidenceQueryResult(
    IReadOnlyList<FoundationAuthAbuseEvidenceProjection> Items,
    int TotalCount,
    FoundationAuthAbuseEvidenceSummary Summary);

public interface IFoundationAuthAbuseEvidenceQueryService
{
    Task<FoundationAuthAbuseEvidenceQueryResult> QueryAsync(
        FoundationAuthAbuseEvidenceFilter filter,
        CancellationToken cancellationToken = default);
}

public sealed class FoundationAuthAbuseEvidenceRetentionJobPayload;
