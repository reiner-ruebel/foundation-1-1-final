using Foundation.Dotnet.Application.BackgroundJobs;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

public sealed class BackgroundJobCheckpoint
{
    public Guid Id { get; set; }

    public Guid BackgroundJobId { get; set; }

    public BackgroundJob? BackgroundJob { get; set; }

    public string Key { get; set; } = string.Empty;

    public int Ordinal { get; set; }

    public BackgroundOperationCheckpointState State { get; set; }

    public string? Message { get; set; }

    public decimal? ProgressPercent { get; set; }

    public long? ProgressCurrent { get; set; }

    public long? ProgressTotal { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
