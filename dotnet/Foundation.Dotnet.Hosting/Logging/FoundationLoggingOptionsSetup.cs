using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Hosting.Logging;

internal static class FoundationLoggingOptionsSetup
{
    public static IServiceCollection AddFoundationLoggingOptions(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationLoggingOptions>()
            .Bind(configuration.GetSection(FoundationLoggingOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Path),
                $"{FoundationLoggingOptions.SectionName}:Path must not be empty.")
            .Validate(
                options => options.RetainedFileCountLimit > 0,
                $"{FoundationLoggingOptions.SectionName}:RetainedFileCountLimit must be greater than zero.")
            .ValidateOnStart();

        return services;
    }
}
