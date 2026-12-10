namespace Foundation.Dotnet.Application.BackgroundJobs;

public static class BackgroundJobEventTypes
{
    public const string Queued = "Queued";
    public const string StatusChanged = "StatusChanged";
    public const string Progress = "Progress";
    public const string Error = "Error";
    public const string RetryScheduled = "RetryScheduled";
    public const string CancelRequested = "CancelRequested";
    public const string Cancelled = "Cancelled";
    public const string Succeeded = "Succeeded";
    public const string DeadLettered = "DeadLettered";
    public const string Heartbeat = "Heartbeat";
    public const string Checkpoint = "Checkpoint";
    public const string TerminalEffectCommitted = "TerminalEffectCommitted";
}
