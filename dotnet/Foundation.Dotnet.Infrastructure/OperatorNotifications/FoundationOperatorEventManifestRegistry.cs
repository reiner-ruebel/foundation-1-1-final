using Foundation.Dotnet.Application.OperatorNotifications;

namespace Foundation.Dotnet.Infrastructure.OperatorNotifications;

public sealed class FoundationOperatorEventManifestRegistry : IFoundationOperatorEventManifestRegistry
{
    private readonly IReadOnlyList<FoundationOperatorEventManifest> manifests;
    private readonly Dictionary<string, FoundationOperatorEventManifest> manifestsByApplicationId;
    private readonly Dictionary<string, FoundationOperatorEventDefinition> definitionsByKey;

    public FoundationOperatorEventManifestRegistry(IEnumerable<IFoundationOperatorEventManifestProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);

        manifests = BuildManifests(providers);
        manifestsByApplicationId = manifests.ToDictionary(
            manifest => manifest.ApplicationId,
            manifest => manifest,
            StringComparer.OrdinalIgnoreCase);
        definitionsByKey = manifests
            .SelectMany(manifest => manifest.EventDefinitions)
            .ToDictionary(
                definition => MapKey(definition.ApplicationId, definition.EventCode),
                definition => definition,
                StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<FoundationOperatorEventManifest> GetManifests() =>
        manifests
            .OrderBy(manifest => manifest.ApplicationDisplayName)
            .ThenBy(manifest => manifest.ApplicationId)
            .ToList();

    public FoundationOperatorEventManifest? FindManifest(string applicationId)
    {
        var normalizedApplicationId = NormalizeRequired(applicationId, nameof(applicationId));
        return manifestsByApplicationId.GetValueOrDefault(normalizedApplicationId);
    }

    public IReadOnlyList<FoundationOperatorEventDefinition> GetDefinitions(string applicationId)
    {
        var normalizedApplicationId = NormalizeRequired(applicationId, nameof(applicationId));
        return manifestsByApplicationId.TryGetValue(normalizedApplicationId, out var manifest)
            ? manifest.EventDefinitions
                .OrderBy(definition => definition.Category)
                .ThenBy(definition => definition.Feature)
                .ThenBy(definition => definition.EventCode)
                .ToList()
            : [];
    }

    public FoundationOperatorEventDefinition? FindDefinition(string applicationId, string eventCode)
    {
        var normalizedApplicationId = NormalizeRequired(applicationId, nameof(applicationId));
        var normalizedEventCode = NormalizeRequired(eventCode, nameof(eventCode));
        return definitionsByKey.GetValueOrDefault(MapKey(normalizedApplicationId, normalizedEventCode));
    }

    private static IReadOnlyList<FoundationOperatorEventManifest> BuildManifests(
        IEnumerable<IFoundationOperatorEventManifestProvider> providers)
    {
        var items = providers.Select(provider => provider.GetManifest()).ToList();

        foreach (var manifest in items)
        {
            ValidateManifest(manifest);
            manifest.ApplicationId = manifest.ApplicationId.Trim();
            manifest.ApplicationDisplayName = manifest.ApplicationDisplayName.Trim();

            foreach (var definition in manifest.EventDefinitions)
            {
                NormalizeDefinition(manifest, definition);
            }
        }

        var duplicateManifest = items
            .GroupBy(manifest => manifest.ApplicationId, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicateManifest is not null)
        {
            throw new InvalidOperationException(
                $"Duplicate Foundation operator event manifest '{duplicateManifest.Key}'.");
        }

        var duplicateDefinition = items
            .SelectMany(manifest => manifest.EventDefinitions)
            .GroupBy(
                definition => MapKey(definition.ApplicationId, definition.EventCode),
                StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicateDefinition is not null)
        {
            throw new InvalidOperationException(
                $"Duplicate Foundation operator event definition '{duplicateDefinition.Key}'.");
        }

        return items;
    }

    private static void ValidateManifest(FoundationOperatorEventManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        NormalizeRequired(manifest.ApplicationId, nameof(manifest.ApplicationId));
        NormalizeRequired(manifest.ApplicationDisplayName, nameof(manifest.ApplicationDisplayName));

        if (manifest.EventDefinitions.Count == 0)
        {
            throw new InvalidOperationException(
                $"Foundation operator event manifest '{manifest.ApplicationId}' must define at least one event.");
        }
    }

    private static void NormalizeDefinition(
        FoundationOperatorEventManifest manifest,
        FoundationOperatorEventDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        NormalizeRequired(definition.EventCode, nameof(definition.EventCode));
        NormalizeRequired(definition.DisplayName, nameof(definition.DisplayName));

        if (!string.IsNullOrWhiteSpace(definition.ApplicationId) &&
            !definition.ApplicationId.Equals(manifest.ApplicationId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Foundation operator event definition '{definition.EventCode}' application id must match manifest '{manifest.ApplicationId}'.");
        }

        definition.ApplicationId = manifest.ApplicationId;
        definition.EventCode = definition.EventCode.Trim();
        definition.DisplayName = definition.DisplayName.Trim();
        definition.Category = NormalizeOptional(definition.Category);
        definition.Feature = NormalizeOptional(definition.Feature);
        definition.Description = NormalizeOptional(definition.Description);
        definition.SafeSummaryTemplate = NormalizeOptional(definition.SafeSummaryTemplate);
        NormalizeList(definition.RecommendedContextKeys);
        NormalizeList(definition.AllowedContextKeys);
    }

    private static string MapKey(string applicationId, string eventCode) =>
        $"{applicationId.Trim()}::{eventCode.Trim()}";

    private static string NormalizeRequired(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Foundation operator notification {name} must not be empty.");
        }

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void NormalizeList(List<string> values)
    {
        var normalized = values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        values.Clear();
        values.AddRange(normalized);
    }
}
