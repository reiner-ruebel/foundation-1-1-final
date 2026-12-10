namespace Foundation.Dotnet.Application.BackgroundJobs;

public interface IBackgroundJobHandlerRegistry
{
    IReadOnlyList<BackgroundJobHandlerDescriptor> Handlers { get; }

    BackgroundJobHandlerDescriptor? Find(string jobType);
}
