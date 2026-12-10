using Foundation.Dotnet.Application.Settings;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.Settings;

public sealed class FoundationSettingDefinitionRegistry : IFoundationSettingDefinitionRegistry
{
    private readonly IReadOnlyList<FoundationSettingDefinition> definitions;
    private readonly Dictionary<string, FoundationSettingDefinition> definitionsByKey;

    public FoundationSettingDefinitionRegistry(
        IOptions<FoundationSettingsOptions> options,
        IEnumerable<IFoundationSettingDefinitionProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(providers);

        definitions = BuildDefinitions(options.Value, providers);
        definitionsByKey = definitions.ToDictionary(
            definition => MapKey(definition.AppId, definition.Key),
            definition => definition,
            StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<FoundationSettingDefinition> GetDefinitions(string appId)
    {
        var normalizedAppId = NormalizeRequired(appId, nameof(appId));
        return definitions
            .Where(definition => string.Equals(definition.AppId, normalizedAppId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(definition => definition.SortOrder)
            .ThenBy(definition => definition.Category)
            .ThenBy(definition => definition.DisplayName)
            .ThenBy(definition => definition.Key)
            .ToList();
    }

    public FoundationSettingDefinition? Find(string appId, string key)
    {
        var normalizedAppId = NormalizeRequired(appId, nameof(appId));
        var normalizedKey = NormalizeRequired(key, nameof(key));
        return definitionsByKey.GetValueOrDefault(MapKey(normalizedAppId, normalizedKey));
    }

    private static IReadOnlyList<FoundationSettingDefinition> BuildDefinitions(
        FoundationSettingsOptions options,
        IEnumerable<IFoundationSettingDefinitionProvider> providers)
    {
        var items = options.Definitions
            .Concat(providers.SelectMany(provider => provider.GetDefinitions()))
            .ToList();

        foreach (var definition in items)
        {
            ValidateDefinition(definition);
            definition.AppId = definition.AppId.Trim();
            definition.Key = definition.Key.Trim();
            definition.DisplayName = definition.DisplayName.Trim();
        }

        var duplicate = items
            .GroupBy(definition => MapKey(definition.AppId, definition.Key), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Duplicate Foundation setting definition '{duplicate.Key}'.");
        }

        return items;
    }

    private static void ValidateDefinition(FoundationSettingDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        NormalizeRequired(definition.AppId, nameof(definition.AppId));
        NormalizeRequired(definition.Key, nameof(definition.Key));
        NormalizeRequired(definition.DisplayName, nameof(definition.DisplayName));
        NormalizeRequired(definition.DefaultValueJson, nameof(definition.DefaultValueJson));

        if (definition.IsSensitive)
        {
            throw new InvalidOperationException(
                $"Foundation setting definition '{definition.AppId}.{definition.Key}' is marked sensitive. Sensitive settings are not supported in v0.");
        }

        if (definition.ValueType == FoundationSettingValueType.Enum && definition.AllowedValues.Count == 0)
        {
            throw new InvalidOperationException(
                $"Foundation enum setting definition '{definition.AppId}.{definition.Key}' must declare allowed values.");
        }

        FoundationSettingValueValidator.Validate(definition, definition.DefaultValueJson);
    }

    private static string MapKey(string appId, string key) => $"{appId.Trim()}::{key.Trim()}";

    private static string NormalizeRequired(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Foundation setting {name} must not be empty.");
        }

        return value.Trim();
    }
}
