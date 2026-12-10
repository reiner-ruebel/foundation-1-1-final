using Foundation.Dotnet.Application.CompanyMetadata;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.CompanyMetadata;

public sealed class FoundationCompanyMetadataDefinitionRegistry : IFoundationCompanyMetadataDefinitionRegistry
{
    private readonly IReadOnlyList<FoundationCompanyMetadataDefinition> definitions;
    private readonly Dictionary<string, FoundationCompanyMetadataDefinition> definitionsByKey;

    public FoundationCompanyMetadataDefinitionRegistry(
        IOptions<FoundationCompanyMetadataOptions> options,
        IEnumerable<IFoundationCompanyMetadataDefinitionProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(providers);

        definitions = BuildDefinitions(options.Value, providers);
        definitionsByKey = definitions.ToDictionary(
            definition => MapKey(definition.AppId, definition.Key),
            definition => definition,
            StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<FoundationCompanyMetadataDefinition> GetAllDefinitions() => definitions;

    public IReadOnlyList<FoundationCompanyMetadataDefinition> GetDefinitions(string appId)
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

    public FoundationCompanyMetadataDefinition? Find(string appId, string key)
    {
        var normalizedAppId = NormalizeRequired(appId, nameof(appId));
        var normalizedKey = NormalizeRequired(key, nameof(key));
        return definitionsByKey.GetValueOrDefault(MapKey(normalizedAppId, normalizedKey));
    }

    private static IReadOnlyList<FoundationCompanyMetadataDefinition> BuildDefinitions(
        FoundationCompanyMetadataOptions options,
        IEnumerable<IFoundationCompanyMetadataDefinitionProvider> providers)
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
            definition.Namespace = NormalizeOptional(definition.Namespace);
            definition.Category = NormalizeOptional(definition.Category);
            definition.Description = NormalizeOptional(definition.Description);
        }

        var duplicate = items
            .GroupBy(definition => MapKey(definition.AppId, definition.Key), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Duplicate Foundation company metadata definition '{duplicate.Key}'.");
        }

        return items;
    }

    private static void ValidateDefinition(FoundationCompanyMetadataDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        NormalizeRequired(definition.AppId, nameof(definition.AppId));
        NormalizeRequired(definition.Key, nameof(definition.Key));
        NormalizeRequired(definition.DisplayName, nameof(definition.DisplayName));

        if (definition.SchemaVersion <= 0)
        {
            throw new InvalidOperationException(
                $"Foundation company metadata definition '{definition.AppId}.{definition.Key}' schema version must be greater than zero.");
        }

        if (definition.IsSensitive && definition.IsEditableInAdmin)
        {
            throw new InvalidOperationException(
                $"Foundation company metadata definition '{definition.AppId}.{definition.Key}' is marked sensitive and editable. Sensitive editable company metadata is not supported in v0.");
        }

        if (definition.ValueType == FoundationCompanyMetadataValueType.Enum && definition.AllowedValues.Count == 0)
        {
            throw new InvalidOperationException(
                $"Foundation enum company metadata definition '{definition.AppId}.{definition.Key}' must declare allowed values.");
        }

        if (definition.ValueType == FoundationCompanyMetadataValueType.Decimal)
        {
            ValidateDecimalDefinition(definition);
        }

        if (definition.ValueType == FoundationCompanyMetadataValueType.Integer)
        {
            ValidateIntegerDefinition(definition);
        }

        if (!string.IsNullOrWhiteSpace(definition.DefaultValueJson))
        {
            FoundationCompanyMetadataValueValidator.ValidateForRegistration(definition, definition.DefaultValueJson);
        }
    }

    private static void ValidateIntegerDefinition(FoundationCompanyMetadataDefinition definition)
    {
        if (definition.MinimumInteger is not null &&
            definition.MaximumInteger is not null &&
            definition.MinimumInteger.Value > definition.MaximumInteger.Value)
        {
            throw new InvalidOperationException(
                $"Foundation company metadata definition '{definition.AppId}.{definition.Key}' minimum integer must not exceed maximum integer.");
        }
    }

    private static void ValidateDecimalDefinition(FoundationCompanyMetadataDefinition definition)
    {
        if (definition.MinimumDecimal is not null &&
            definition.MaximumDecimal is not null &&
            definition.MinimumDecimal.Value > definition.MaximumDecimal.Value)
        {
            throw new InvalidOperationException(
                $"Foundation company metadata definition '{definition.AppId}.{definition.Key}' minimum decimal must not exceed maximum decimal.");
        }

        if (definition.DecimalScale is < 0 or > 28)
        {
            throw new InvalidOperationException(
                $"Foundation company metadata definition '{definition.AppId}.{definition.Key}' decimal scale must be between 0 and 28.");
        }
    }

    private static string MapKey(string appId, string key) => $"{appId.Trim()}::{key.Trim()}";

    private static string NormalizeRequired(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Foundation company metadata {name} must not be empty.");
        }

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
