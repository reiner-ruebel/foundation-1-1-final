namespace Foundation.Dotnet.Application.BackgroundJobs;

public interface IBackgroundJobClient
{
    Task<Guid> EnqueueAsync<TPayload>(
        string jobType,
        TPayload payload,
        BackgroundJobEnqueueOptions? options = null,
        CancellationToken cancellationToken = default);
}
