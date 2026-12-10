using Foundation.Dotnet.Application.BackgroundJobs;

namespace Foundation.Dotnet.Hosting.BackgroundJobs;

internal sealed class FoundationBackgroundJobHandlerRegistry(
    IEnumerable<BackgroundJobHandlerDescriptor> descriptors) : IBackgroundJobHandlerRegistry
{
    private readonly IReadOnlyList<BackgroundJobHandlerDescriptor> handlers = descriptors
        .GroupBy(descriptor => descriptor.JobType, StringComparer.OrdinalIgnoreCase)
        .Select(group => group.First())
        .ToList();

    public IReadOnlyList<BackgroundJobHandlerDescriptor> Handlers => handlers;

    public BackgroundJobHandlerDescriptor? Find(string jobType) =>
        handlers.FirstOrDefault(handler =>
            string.Equals(handler.JobType, jobType, StringComparison.OrdinalIgnoreCase));
}
