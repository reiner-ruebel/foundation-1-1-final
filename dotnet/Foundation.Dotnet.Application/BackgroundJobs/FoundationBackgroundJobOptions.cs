namespace Foundation.Dotnet.Application.BackgroundJobs;

public sealed class FoundationBackgroundJobOptions
{
    public const string SectionName = "Foundation:BackgroundJobs";

    public bool Enabled { get; set; } = true;

    public string? WorkerId { get; set; }

    public int PollIntervalSeconds { get; set; } = 5;

    public int MaxConcurrentJobs { get; set; } = 2;

    public int LeaseDurationSeconds { get; set; } = 300;

    public int HeartbeatIntervalSeconds { get; set; } = 30;

    public int DefaultMaxAttempts { get; set; } = 3;

    public List<int> RetryDelaysSeconds { get; set; } = [60, 300, 900];

    public bool StoreExceptionStackTrace { get; set; }

    public bool StoreExceptionStackTraceInDevelopment { get; set; } = true;

    public int DefaultProgressEventMinSeconds { get; set; } = 30;

    public int DefaultProgressEventEveryNItems { get; set; } = 1000;

    /// <summary>
    /// Process-local minimum interval for live progress invalidation hints.
    /// Persisted progress/history is never coalesced or dropped. State,
    /// cancellation, retry, and terminal hints bypass this interval.
    /// </summary>
    public int LiveStatusProgressNotificationMinSeconds { get; set; } = 2;

    public int KeepSucceededJobsForDays { get; set; } = 180;

    public int KeepFailedJobsForDays { get; set; } = 365;
}
