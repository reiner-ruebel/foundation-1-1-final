using Foundation.Dotnet.OpenApi.Abstractions;
using Foundation.Dotnet.OpenApi.Filters;
using Foundation.Dotnet.OpenApi.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;

namespace Foundation.Dotnet.OpenApi.Extensions;

public static class OpenApiServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationOpenApi(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationOpenApiOptions>()
            .Bind(configuration.GetSection(FoundationOpenApiOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var options = configuration
            .GetSection(FoundationOpenApiOptions.SectionName)
            .Get<FoundationOpenApiOptions>() ?? new FoundationOpenApiOptions();

        if (IsProduction(configuration) &&
            options.Enabled &&
            !options.AllowProductionSwagger)
        {
            throw new InvalidOperationException(
                "Unsafe Foundation OpenAPI configuration for Production: " +
                "Foundation:OpenApi:Enabled requires Foundation:OpenApi:AllowProductionSwagger=true in Production.");
        }

        if (!options.Enabled)
        {
            return services;
        }

        services.AddEndpointsApiExplorer();

        services.AddSwaggerGen(swagger =>
        {
            swagger.OperationFilter<FoundationResponseHeaderOperationFilter>();
            swagger.SwaggerDoc(options.DocumentName, new OpenApiInfo
            {
                Title = options.Title,
                Version = options.Version
            });

            swagger.DocInclusionPredicate((_, apiDescription) =>
            {
                return !apiDescription.ActionDescriptor.EndpointMetadata
                    .OfType<ExcludeFromOpenApiAttribute>()
                    .Any();
            });
        });

        return services;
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
