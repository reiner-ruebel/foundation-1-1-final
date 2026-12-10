using Foundation.Dotnet.Application.DataManifests;

namespace Foundation.Dotnet.Hosting.DataManifests;

internal sealed class FoundationDataManifestRegistry(
    IEnumerable<IDataManifestSource> sources,
    IEnumerable<IDataManifestActionProvider> actionProviders) : IDataManifestRegistry
{
    public async Task<IReadOnlyList<DataManifestDefinition>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var providers = BuildProviderMap(actionProviders);
        var manifests = new Dictionary<string, DataManifestDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var source in sources)
        {
            var sourceManifests = await source.GetManifestsAsync(cancellationToken)
                ?? throw new InvalidOperationException($"Data manifest source '{source.GetType().FullName}' returned null.");

            foreach (var manifest in sourceManifests)
            {
                FoundationDataManifestValidator.Validate(manifest, providers);
                if (!manifests.TryAdd(manifest.ManifestKey, manifest))
                {
                    throw new InvalidOperationException($"Duplicate data manifest identity '{manifest.ManifestKey}'.");
                }
            }
        }

        return manifests.Values
            .OrderBy(manifest => manifest.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(manifest => manifest.ManifestKey, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<DataManifestDefinition?> GetAsync(
        string manifestKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestKey);
        var manifests = await ListAsync(cancellationToken);
        return manifests.FirstOrDefault(manifest =>
            string.Equals(manifest.ManifestKey, manifestKey, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyDictionary<string, IDataManifestActionProvider> BuildProviderMap(
        IEnumerable<IDataManifestActionProvider> providers)
    {
        var result = new Dictionary<string, IDataManifestActionProvider>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in providers)
        {
            if (string.IsNullOrWhiteSpace(provider.ProviderKey))
            {
                throw new InvalidOperationException($"Data manifest action provider '{provider.GetType().FullName}' has an empty provider key.");
            }

            if (provider.SupportedActions.Count == 0)
            {
                throw new InvalidOperationException($"Data manifest action provider '{provider.ProviderKey}' supports no actions.");
            }

            if (provider.SupportedActions.Distinct().Count() != provider.SupportedActions.Count)
            {
                throw new InvalidOperationException($"Data manifest action provider '{provider.ProviderKey}' declares duplicate supported actions.");
            }

            if (provider.SupportedActions.Any(action => !Enum.IsDefined(action)))
            {
                throw new InvalidOperationException($"Data manifest action provider '{provider.ProviderKey}' declares an undefined supported action.");
            }

            if (!result.TryAdd(provider.ProviderKey, provider))
            {
                throw new InvalidOperationException($"Duplicate data manifest action provider key '{provider.ProviderKey}'.");
            }
        }

        return result;
    }
}
