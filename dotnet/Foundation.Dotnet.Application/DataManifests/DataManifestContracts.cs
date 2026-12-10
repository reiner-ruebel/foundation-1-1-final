namespace Foundation.Dotnet.Application.DataManifests;

public interface IDataManifestSource
{
    Task<IReadOnlyCollection<DataManifestDefinition>> GetManifestsAsync(
        CancellationToken cancellationToken = default);
}

public interface IDataManifestActionProvider
{
    string ProviderKey { get; }

    IReadOnlyCollection<DataManifestActionKind> SupportedActions { get; }
}

public interface IDataManifestRegistry
{
    Task<IReadOnlyList<DataManifestDefinition>> ListAsync(
        CancellationToken cancellationToken = default);

    Task<DataManifestDefinition?> GetAsync(
        string manifestKey,
        CancellationToken cancellationToken = default);
}
