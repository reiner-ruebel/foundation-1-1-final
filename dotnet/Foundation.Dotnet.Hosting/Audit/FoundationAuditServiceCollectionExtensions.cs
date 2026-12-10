using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Hosting.Persistence;
using Foundation.Dotnet.Infrastructure.Audit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Foundation.Dotnet.Hosting.Audit;

public static class FoundationAuditServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationAudit(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        ValidateProductionAuditConfiguration(configuration);

        services
            .AddOptions<FoundationAuditOptions>()
            .BindConfiguration(FoundationAuditOptions.SectionName)
            .Validate(options => options.MaxRequestBodyBytes > 0, "Foundation:Audit:MaxRequestBodyBytes must be greater than zero.")
            .Validate(options => options.MaxResponseBodyBytes > 0, "Foundation:Audit:MaxResponseBodyBytes must be greater than zero.")
            .ValidateOnStart();

        services.AddHttpContextAccessor();
        services.TryAddSingleton<IFoundationAmbientExecutionContextAccessor, FoundationAmbientExecutionContextAccessor>();
        services.AddScoped<ICurrentExecutionContext, HttpContextCurrentExecutionContext>();
        services.AddSingleton<IHttpAuditRedactor, DefaultHttpAuditRedactor>();
        services.AddScoped<IHttpAuditWriter, SqlHttpAuditWriter>();
        services.AddScoped<IHttpAuditLogQueryService, SqlHttpAuditLogQueryService>();
        services.AddFoundationSql(configuration);

        return services;
    }

    private static void ValidateProductionAuditConfiguration(IConfiguration configuration)
    {
        if (!IsProduction(configuration))
        {
            return;
        }

        var options = configuration
            .GetSection(FoundationAuditOptions.SectionName)
            .Get<FoundationAuditOptions>() ?? new FoundationAuditOptions();

        if (!options.Enabled)
        {
            return;
        }

        var failures = new List<string>();
        if (options.StoreExceptionStackTrace)
        {
            failures.Add("Foundation:Audit:StoreExceptionStackTrace must be false.");
        }

        if ((options.CaptureRequestBody || options.CaptureResponseBody) &&
            !options.AllowProductionBodyCapture)
        {
            failures.Add("Foundation:Audit:CaptureRequestBody/CaptureResponseBody require Foundation:Audit:AllowProductionBodyCapture=true in Production.");
        }

        if (failures.Count > 0)
        {
            throw new InvalidOperationException(
                "Unsafe Foundation audit configuration for Production: " +
                string.Join(" ", failures));
        }
    }

    private static bool IsProduction(IConfiguration configuration)
    {
        var environmentName =
            configuration["ASPNETCORE_ENVIRONMENT"] ??
            configuration["DOTNET_ENVIRONMENT"] ??
            Environments.Production;

        return environmentName.Equals(Environments.Production, StringComparison.OrdinalIgnoreCase);
    }
}
