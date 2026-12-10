using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

/// <summary>
/// Foundation cannot make application ownership decisions. Hosts must replace
/// this registration with an application policy before any lifecycle action
/// or activity query is allowed.
/// </summary>
public sealed class DenyArtifactLifecycleAuthorizer : IArtifactLifecycleAuthorizer
{
    public Task<bool> CanActAsync(
        ArtifactMetadataDto artifact,
        ArtifactLifecycleAction action,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task<bool> CanReadActivityAsync(
        ArtifactMetadataDto artifact,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
