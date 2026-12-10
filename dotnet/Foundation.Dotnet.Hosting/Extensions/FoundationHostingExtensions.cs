using Foundation.Dotnet.Hosting.Logging;
using Foundation.Dotnet.Hosting.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Hosting.Extensions;

public static class FoundationHostingExtensions
{
    public static IServiceCollection AddFoundationHosting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddFoundationLoggingOptions(configuration);
        services.AddFoundationWebApi(configuration);

        return services;
    }
}
