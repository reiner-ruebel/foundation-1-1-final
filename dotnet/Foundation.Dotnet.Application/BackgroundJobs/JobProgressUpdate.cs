namespace Foundation.Dotnet.Application.BackgroundJobs;

public sealed class JobProgressUpdate
{
    public string? Message { get; init; }

    public decimal? ProgressPercent { get; init; }

    public long? Current { get; init; }

    public long? Total { get; init; }

    public string? Severity { get; init; }

    public string? DataJson { get; init; }
}
