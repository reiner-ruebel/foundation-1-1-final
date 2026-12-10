using Foundation.Dotnet.Application.Settings;
using Foundation.Dotnet.Hosting.Persistence;
using Foundation.Dotnet.Infrastructure.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Hosting.Settings;

public static class FoundationSettingsServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationSettings(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationSettingsOptions>()
            .BindConfiguration(FoundationSettingsOptions.SectionName)
            .ValidateOnStart();

        services.AddSingleton<IFoundationSettingDefinitionRegistry, FoundationSettingDefinitionRegistry>();
        services.AddScoped<IFoundationSettingsService, FoundationSettingsService>();
        services.AddFoundationSql(configuration);

        return services;
    }
}
