using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Foundation.Dotnet.Hosting.Web;

internal static class FoundationWebApiServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationWebApi(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IValidateOptions<FoundationWebApiOptions>, FoundationWebApiOptionsValidator>();

        services
            .AddOptions<FoundationWebApiOptions>()
            .BindConfiguration(FoundationWebApiOptions.SectionName)
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Cors.PolicyName),
                $"{FoundationWebApiOptions.SectionName}:Cors:PolicyName must not be empty.")
            .ValidateOnStart();

        ConfigureJson(services);
        ConfigureCors(services, configuration);
        ConfigureProblemDetails(services);

        return services;
    }

    private static void ConfigureJson(IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.PropertyNameCaseInsensitive = true;
            options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.SerializerOptions.NumberHandling = JsonNumberHandling.AllowReadingFromString;
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
            options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
            options.SerializerOptions.WriteIndented = false;
        });
    }

    private static void ConfigureCors(IServiceCollection services, IConfiguration configuration)
    {
        var webApiOptions = new FoundationWebApiOptions();
        configuration.GetSection(FoundationWebApiOptions.SectionName).Bind(webApiOptions);

        var policyName = string.IsNullOrWhiteSpace(webApiOptions.Cors.PolicyName)
            ? "DefaultCors"
            : webApiOptions.Cors.PolicyName;

        services.AddCors(options =>
        {
            options.AddPolicy(policyName, policy =>
            {
                if (webApiOptions.Cors.AllowAnyOrigin)
                {
                    policy
                        .AllowAnyOrigin()
                        .AllowAnyHeader()
                        .AllowAnyMethod();

                    return;
                }

                if (webApiOptions.Cors.AllowedOrigins.Count > 0)
                {
                    policy
                        .WithOrigins([.. webApiOptions.Cors.AllowedOrigins])
                        .AllowAnyHeader()
                        .AllowAnyMethod();

                    return;
                }

                policy
                    .WithOrigins("http://localhost")
                    .AllowAnyHeader()
                    .AllowAnyMethod();
            });
        });
    }

    private static void ConfigureProblemDetails(IServiceCollection services)
    {
        services.AddProblemDetails(options =>
        {
            options.CustomizeProblemDetails = context =>
            {
                context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
                context.ProblemDetails.Extensions["timestampUtc"] = DateTime.UtcNow;
            };
        });

        services.AddExceptionHandler<FoundationExceptionHandler>();
    }
}
