namespace Foundation.Dotnet.Application.BackgroundJobs;

public sealed record BackgroundJobHandlerDescriptor(
    string JobType,
    Type PayloadType,
    Type HandlerType);
