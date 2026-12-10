using Foundation.Dotnet.Application.TableQueries;

namespace Foundation.Dotnet.Hosting.TableQueries;

internal sealed class FoundationTableQueryProviderRegistry(
    IEnumerable<ITableQueryProvider> providers) : ITableQueryProviderRegistry
{
    private readonly IReadOnlyDictionary<string, ITableQueryProvider> providersByKey = BuildProviderMap(providers);

    public IReadOnlyCollection<string> GetTableKeys() => providersByKey.Keys.ToList();

    public ITableQueryProvider? GetProvider(string tableKey) =>
        providersByKey.GetValueOrDefault(tableKey);

    private static IReadOnlyDictionary<string, ITableQueryProvider> BuildProviderMap(
        IEnumerable<ITableQueryProvider> providers)
    {
        var result = new Dictionary<string, ITableQueryProvider>(StringComparer.OrdinalIgnoreCase);
        foreach (var provider in providers)
        {
            if (string.IsNullOrWhiteSpace(provider.TableKey))
            {
                throw new InvalidOperationException($"Table provider '{provider.GetType().FullName}' has an empty table key.");
            }

            if (!result.TryAdd(provider.TableKey, provider))
            {
                throw new InvalidOperationException($"Duplicate table provider key '{provider.TableKey}'.");
            }
        }

        return result;
    }
}
