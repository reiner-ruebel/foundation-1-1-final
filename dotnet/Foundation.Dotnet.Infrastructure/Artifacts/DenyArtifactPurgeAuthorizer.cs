using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

/// <summary>
/// Default host policy. Physical removal is impossible until an application
/// replaces this registration with an explicit bounded authorizer.
/// </summary>
public sealed class DenyArtifactPurgeAuthorizer : IArtifactPurgeAuthorizer
{
    public Task<ArtifactPurgeAuthorization> AuthorizeAsync(
        ArtifactMetadataDto artifact,
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ArtifactPurgeAuthorization(false));

    public Task<ArtifactPurgeAuthorization> AuthorizeReplayAsync(
        ArtifactPurgeReceiptDto receipt,
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ArtifactPurgeAuthorization(false));
}
