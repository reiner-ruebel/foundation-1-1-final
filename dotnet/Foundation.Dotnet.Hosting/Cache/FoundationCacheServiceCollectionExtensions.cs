using Foundation.Dotnet.Application.Cache;
using Foundation.Dotnet.Hosting.Persistence;
using Foundation.Dotnet.Infrastructure.Cache;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Hosting.Cache;

public static class FoundationCacheServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationCache(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationCacheOptions>()
            .BindConfiguration(FoundationCacheOptions.SectionName)
            .Validate(options => !string.IsNullOrWhiteSpace(options.DefaultScope), "Foundation:Cache:DefaultScope must not be empty.")
            .Validate(options => options.Sql.MaxJsonContentBytes > 0, "Foundation:Cache:Sql:MaxJsonContentBytes must be greater than zero.")
            .ValidateOnStart();

        services.AddScoped<FoundationCacheService>();
        services.AddScoped<IFoundationCache>(provider => provider.GetRequiredService<FoundationCacheService>());
        services.AddScoped<IFoundationCacheEntryQueryService>(provider => provider.GetRequiredService<FoundationCacheService>());
        services.AddFoundationSql(configuration);

        return services;
    }
}
