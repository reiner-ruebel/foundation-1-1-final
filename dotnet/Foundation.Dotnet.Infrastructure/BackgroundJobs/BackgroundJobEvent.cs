using Foundation.Dotnet.Application.BackgroundJobs;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

public sealed class BackgroundJobEvent
{
    public Guid Id { get; set; }

    public Guid BackgroundJobId { get; set; }

    public BackgroundJob? BackgroundJob { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public string EventType { get; set; } = string.Empty;

    public string Severity { get; set; } = "Info";

    public string? Message { get; set; }

    public BackgroundJobStatus? StatusBefore { get; set; }

    public BackgroundJobStatus? StatusAfter { get; set; }

    public decimal? ProgressPercent { get; set; }

    public long? ProgressCurrent { get; set; }

    public long? ProgressTotal { get; set; }

    public string? DataJson { get; set; }

    public string? ExceptionType { get; set; }

    public string? ExceptionMessage { get; set; }

    public string? ExceptionStackTrace { get; set; }
}
