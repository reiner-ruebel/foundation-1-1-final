using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Hosting.Persistence;
using Foundation.Dotnet.Infrastructure.Artifacts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Foundation.Dotnet.Hosting.Artifacts;

public static class FoundationArtifactServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationArtifacts(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationArtifactOptions>()
            .BindConfiguration(FoundationArtifactOptions.SectionName)
            .Validate(options => options.MaxDatabaseContentBytes > 0, "Foundation:Artifacts:MaxDatabaseContentBytes must be greater than zero.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.FileStorageRootPath), "Foundation:Artifacts:FileStorageRootPath must not be empty.")
            .ValidateOnStart();

        services.AddScoped<SqlArtifactService>();
        services.AddScoped<IArtifactService>(provider => provider.GetRequiredService<SqlArtifactService>());
        services.AddScoped<IArtifactPublicationService>(provider => provider.GetRequiredService<SqlArtifactService>());
        services.AddScoped<IArtifactProvisionalContentService>(provider => provider.GetRequiredService<SqlArtifactService>());
        services.AddScoped<IArtifactParentChildCreateService, SqlArtifactParentChildCreateService>();
        services.AddScoped<IArtifactAcquisitionService, SqlArtifactAcquisitionService>();
        services.AddScoped<IArtifactReferenceService, SqlArtifactReferenceService>();
        services.AddScoped<IArtifactStreamService, SqlArtifactStreamService>();
        services.AddScoped<SqlArtifactLifecycleService>();
        services.AddScoped<IArtifactLifecycleService>(provider => provider.GetRequiredService<SqlArtifactLifecycleService>());
        services.AddScoped<IArtifactRetentionCandidateService>(provider => provider.GetRequiredService<SqlArtifactLifecycleService>());
        services.AddScoped<IArtifactPurgeService, SqlArtifactPurgeService>();
        services.AddScoped<IArtifactSafetyScanner, UnavailableArtifactSafetyScanner>();
        services.AddScoped<IArtifactPickupAuthorizer, DenyArtifactPickupAuthorizer>();
        services.AddScoped<IArtifactLifecycleAuthorizer, DenyArtifactLifecycleAuthorizer>();
        services.AddScoped<IArtifactPurgeAuthorizer, DenyArtifactPurgeAuthorizer>();
        services.AddScoped<IArtifactLifecycleReferenceVeto, ArtifactBackgroundOperationLifecycleVeto>();
        services.AddScoped<IArtifactLifecycleReferenceVeto, ArtifactDurableReferencePurgeVeto>();
        services.AddScoped<IBackgroundOperationReferenceVeto, ArtifactOperationReferenceVeto>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddFoundationSql(configuration);

        return services;
    }
}
