namespace Foundation.Dotnet.Application.BackgroundJobs;

public interface IBackgroundJobHandler<TPayload>
{
    Task ExecuteAsync(
        TPayload payload,
        IJobReporter reporter,
        CancellationToken cancellationToken);
}
