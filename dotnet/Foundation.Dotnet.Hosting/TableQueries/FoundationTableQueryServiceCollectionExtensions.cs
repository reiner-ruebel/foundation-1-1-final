using Foundation.Dotnet.Application.TableQueries;
using Foundation.Dotnet.Application.DataManifests;
using Foundation.Dotnet.Hosting.BackgroundJobs;
using Foundation.Dotnet.Hosting.DataManifests;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Foundation.Dotnet.Hosting.TableQueries;

public static class FoundationTableQueryServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationTableQueries(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationTableQueryOptions>()
            .BindConfiguration(FoundationTableQueryOptions.SectionName)
            .Validate(options => options.DefaultTake > 0, "Foundation:TableQueries:DefaultTake must be greater than zero.")
            .Validate(options => options.MaxTake > 0, "Foundation:TableQueries:MaxTake must be greater than zero.")
            .Validate(options => options.DefaultTake <= options.MaxTake, "Foundation:TableQueries:DefaultTake must be less than or equal to MaxTake.")
            .Validate(options => options.MaxFilterValues > 0, "Foundation:TableQueries:MaxFilterValues must be greater than zero.")
            .Validate(options => options.MaxFilterValueLength > 0, "Foundation:TableQueries:MaxFilterValueLength must be greater than zero.")
            .Validate(options => options.MaxExportRows > 0, "Foundation:TableQueries:MaxExportRows must be greater than zero.")
            .Validate(options => options.MaxExportRows < int.MaxValue, "Foundation:TableQueries:MaxExportRows must be less than int.MaxValue.")
            .ValidateOnStart();

        services.AddScoped<ITableQueryProvider, SampleTableQueryProvider>();
        services.AddScoped<ITableQueryProvider, ArtifactsTableQueryProvider>();
        services.AddScoped<ITableQueryProvider, FoundationIdentityUsersTableQueryProvider>();
        services.AddScoped<ITableQueryProvider, FoundationIdentityRolesTableQueryProvider>();
        services.AddScoped<ITableQueryProvider, FoundationIdentityCompaniesTableQueryProvider>();
        services.AddScoped<ITableQueryProvider, FoundationIdentityAuditEventsTableQueryProvider>();
        services.AddScoped<ITableQueryProvider, FoundationSemanticActivityTableQueryProvider>();
        services.AddScoped<ITableQueryProviderRegistry, FoundationTableQueryProviderRegistry>();
        services.AddScoped<FoundationTableCompleteResultReader>();
        services.TryAddScoped<ITableExportAuthorizationPolicy, AllowAllTableExportAuthorizationPolicy>();
        services.AddScoped<FoundationTableExportOperationCoordinator>();
        services.AddFoundationBackgroundJobHandler<FoundationTableExportOperationHandler, TableExportOperationPayload>(
            TableExportOperationTypes.JobType);
        services.AddScoped<ITableImportHandlerRegistry, FoundationTableImportHandlerRegistry>();
        services.AddScoped<ITableValueBatchValidatorRegistry, FoundationTableValueBatchValidatorRegistry>();
        services.AddScoped<ITableValueValidationService, FoundationTableValueValidationService>();
        services.AddScoped<FoundationTableImportOperationCoordinator>();
        services.AddFoundationBackgroundJobHandler<FoundationTableImportOperationHandler, TableImportOperationPayload>(
            TableImportOperationTypes.JobType);
        services.AddScoped<FoundationTableDataManifestAdapter>();
        services.AddScoped<IDataManifestSource>(provider =>
            provider.GetRequiredService<FoundationTableDataManifestAdapter>());
        services.AddScoped<IDataManifestActionProvider>(provider =>
            provider.GetRequiredService<FoundationTableDataManifestAdapter>());
        services.AddScoped<IDataManifestRegistry, FoundationDataManifestRegistry>();

        return services;
    }
}
