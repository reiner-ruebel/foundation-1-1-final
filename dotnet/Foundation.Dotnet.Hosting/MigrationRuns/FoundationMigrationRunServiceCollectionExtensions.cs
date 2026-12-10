using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.MigrationRuns;
using Foundation.Dotnet.Infrastructure.MigrationRuns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Foundation.Dotnet.Hosting.MigrationRuns;

public static class FoundationMigrationRunServiceCollectionExtensions
{
    /// <summary>
    /// Registers the durable generic migration-run core. This only makes the
    /// service available to a host; it starts no worker and applies no schema.
    /// </summary>
    public static IServiceCollection AddFoundationMigrationRuns(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IMigrationRunService, SqlMigrationRunService>();
        services.AddScoped<ICompanyHierarchyImportService, SqlCompanyHierarchyImportService>();
        services.AddScoped<ICompanyMetadataImportService, SqlCompanyMetadataImportService>();
        services.AddScoped<IPendingIdentityImportService, SqlPendingIdentityImportService>();
        services.AddScoped<IPendingCredentialProofEligibilityGate, SqlPendingCredentialProofEligibilityGate>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBackgroundOperationReferenceVeto, MigrationRunBackgroundOperationReferenceVeto>());
        return services;
    }
}
