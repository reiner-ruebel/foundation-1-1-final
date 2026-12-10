using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.FileManager;
using Foundation.Dotnet.Infrastructure.FileManager;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Hosting.FileManager;

/// <summary>
/// Adds only the strict manifest registry and authorization boundary. A host
/// must supply every keyed provider; no default or permissive substitute exists.
/// </summary>
public static class FoundationFileManagerServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationFileManager(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IFileManagerManifestRegistry, FileManagerManifestRegistry>();
        services.AddSingleton<FileManagerAuthorizationGate>();
        services.AddSingleton<IFileManagerArtifactLifecycleScope, FileManagerArtifactLifecycleScope>();
        services.AddSingleton<IFileManagerLifecycleAssociationLeaseProvider, FileManagerLifecycleAssociationLeaseProvider>();
        services.AddSingleton<IFileManagerLifecycleEventPolicyCoordinator, FileManagerLifecycleEventPolicyCoordinator>();
        services.AddSingleton<IFileManagerUploadCompletedEventPolicyCoordinator, FileManagerUploadCompletedEventPolicyCoordinator>();
        services.AddSingleton<FileManagerAuthorizedResourceGateway>();
        services.AddSingleton<FileManagerBrowseService>();
        services.AddSingleton<FileManagerOperationService>();
        services.AddSingleton<IFileManagerOpaqueShareSelectionRegistry, FileManagerOpaqueShareSelectionRegistry>();
        services.AddSingleton<FileManagerLifecycleAdmissionCoordinator>();
        services.AddSingleton<IFileManagerArchivePickupRegistry, FileManagerArchivePickupRegistry>();
        services.AddScoped<IFileManagerShareStore, SqlFileManagerShareStore>();
        services.AddScoped<FileManagerShareCoordinator>();
        services.AddSingleton<IFileManagerContentStoragePolicy, FoundationFileManagerContentStoragePolicy>();
        services.AddScoped<FileManagerContentCoordinator>();
        services.AddScoped<FileManagerArchiveCoordinator>();
        services.AddScoped<FileManagerPreviewCoordinator>();
        services.AddScoped<FileManagerLifecycleCoordinator>();
        services.AddOptions<FileManagerManifestStartupValidation>()
            .Configure<IFileManagerManifestRegistry>((validation, registry) => validation.FeatureKey = registry.Manifest.FeatureKey)
            .Validate(validation => FileManagerIdentifier.IsValid(validation.FeatureKey), "File Manager manifest registry did not validate.")
            .ValidateOnStart();

        return services;
    }

    private sealed class FileManagerManifestStartupValidation
    {
        public string FeatureKey { get; set; } = string.Empty;
    }

    private sealed class FoundationFileManagerContentStoragePolicy(
        IOptions<FoundationArtifactOptions> options) : IFileManagerContentStoragePolicy
    {
        public long DatabaseStorageMaxBytes => options.Value.MaxDatabaseContentBytes;
    }
}
