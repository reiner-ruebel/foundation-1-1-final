using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class UnavailableArtifactSafetyScanner : IArtifactSafetyScanner
{
    public Task<ArtifactSafetyScanResult> ScanAsync(
        ArtifactSafetyScanRequest request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ArtifactSafetyScanResult(
            ArtifactScannerStatus.Unavailable,
            "ScannerUnavailable"));
}

/// <summary>
/// Safe host default: a consumer must explicitly provide a resource-aware
/// authorizer before artifact content can be opened.
/// </summary>
public sealed class DenyArtifactPickupAuthorizer : IArtifactPickupAuthorizer
{
    public Task<bool> CanOpenAsync(
        ArtifactMetadataDto artifact,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
