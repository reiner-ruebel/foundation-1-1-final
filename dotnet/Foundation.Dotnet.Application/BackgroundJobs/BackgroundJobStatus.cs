namespace Foundation.Dotnet.Application.BackgroundJobs;

public enum BackgroundJobStatus
{
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4,
    RetryScheduled = 5,
    CancellationRequested = 6,
    Cancelled = 7,
    DeadLettered = 8
}
