using Foundation.Dotnet.Application.UiPreferences;
using Foundation.Dotnet.Hosting.Persistence;
using Foundation.Dotnet.Infrastructure.UiPreferences;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Hosting.UiPreferences;

public static class FoundationUiPreferenceServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationUiPreferences(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationUiPreferenceOptions>()
            .BindConfiguration(FoundationUiPreferenceOptions.SectionName)
            .Validate(options => options.MaxScopeLength > 0, "Foundation:UiPreferences:MaxScopeLength must be greater than zero.")
            .Validate(options => options.MaxKeyLength > 0, "Foundation:UiPreferences:MaxKeyLength must be greater than zero.")
            .Validate(options => options.MaxVersionLength > 0, "Foundation:UiPreferences:MaxVersionLength must be greater than zero.")
            .Validate(options => options.MaxValueJsonLength > 0, "Foundation:UiPreferences:MaxValueJsonLength must be greater than zero.")
            .ValidateOnStart();

        services.AddScoped<IFoundationUiPreferenceService, FoundationUiPreferenceService>();
        services.AddFoundationSql(configuration);

        return services;
    }
}
