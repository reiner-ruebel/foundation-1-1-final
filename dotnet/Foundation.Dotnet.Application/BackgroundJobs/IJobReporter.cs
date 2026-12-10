namespace Foundation.Dotnet.Application.BackgroundJobs;

public interface IJobReporter
{
    Task ReportAsync(
        JobProgressUpdate update,
        CancellationToken cancellationToken = default);
}
