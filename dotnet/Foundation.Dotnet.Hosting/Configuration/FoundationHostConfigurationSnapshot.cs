using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Foundation.Dotnet.Application.Configuration;

namespace Foundation.Dotnet.Hosting.Configuration;

public enum FoundationConfigurationValueKind { String, Boolean, Integer, Number }

public sealed record FoundationConfigurationRequirement(
    string Key,
    bool HostPrivate,
    FoundationConfigurationValueKind Kind = FoundationConfigurationValueKind.String,
    bool Required = false,
    string? RequiredWhenTrue = null,
    string? PairedWith = null);

public sealed record FoundationConfigurationLayer(string Name, string Json);
public sealed record FoundationConfigurationKeyState(string Key, string Source, bool Supplied);

/// <summary>
/// Frozen, validated configuration. The caller owns file containment and access
/// control; this type performs no I/O and never logs supplied documents or values.
/// </summary>
public sealed class FoundationHostConfigurationSnapshot : IFoundationHostConfigurationProvenance
{
    public const string EnvironmentMarker = "$environment";
    public IConfiguration Configuration { get; }
    public IReadOnlyList<FoundationConfigurationKeyState> KeyStates { get; }

    public bool MatchesHostValue(string key, string? value) =>
        IsSupplied(value) && KeyStates.Any(state => state.Key.Equals(key, StringComparison.OrdinalIgnoreCase) &&
            state.Source == "host" && state.Supplied) && string.Equals(Configuration[key], value, StringComparison.Ordinal);

    private FoundationHostConfigurationSnapshot(IConfiguration configuration,
        IReadOnlyList<FoundationConfigurationKeyState> keyStates)
    {
        Configuration = configuration;
        KeyStates = keyStates;
    }

    public static FoundationHostConfigurationSnapshot Create(
        IEnumerable<FoundationConfigurationLayer> publicLayers,
        string hostJson,
        string environment,
        IReadOnlyList<FoundationConfigurationRequirement> requirements)
    {
        // Input/document/parse exceptions have no inner exception or input text.
        if (string.IsNullOrWhiteSpace(environment)) throw Rejected("environment-required");
        var catalog = new Dictionary<string, FoundationConfigurationRequirement>(StringComparer.OrdinalIgnoreCase);
        foreach (var requirement in requirements)
        {
            if (string.IsNullOrWhiteSpace(requirement.Key) ||
                requirement.Key.Equals(EnvironmentMarker, StringComparison.OrdinalIgnoreCase) ||
                !Enum.IsDefined(requirement.Kind) || !catalog.TryAdd(requirement.Key, requirement))
                throw Rejected("invalid-catalog");
        }
        foreach (var rule in catalog.Values)
        {
            if (catalog.Keys.Any(key => key.StartsWith(rule.Key + ":", StringComparison.OrdinalIgnoreCase)))
                throw Rejected("conflicting-catalog-shape");
            if (rule.RequiredWhenTrue is { } condition &&
                (!catalog.TryGetValue(condition, out var conditionRule) ||
                 conditionRule.Kind != FoundationConfigurationValueKind.Boolean || conditionRule.HostPrivate))
                throw Rejected("invalid-condition");
            if (rule.PairedWith is { } pair && (!catalog.ContainsKey(pair) || pair.Equals(rule.Key, StringComparison.OrdinalIgnoreCase)))
                throw Rejected("invalid-pair");
        }

        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var origins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var layerNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var layer in publicLayers)
        {
            // Provenance labels come from trusted caller code, never a document.
            if (string.IsNullOrWhiteSpace(layer.Name) || layer.Name.Equals("host", StringComparison.OrdinalIgnoreCase) || !layerNames.Add(layer.Name))
                throw Rejected("invalid-layer-name");
            Merge(Parse(layer.Json, flat: false), false, layer.Name);
        }
        var host = Parse(hostJson, flat: true);
        if (!host.Remove(EnvironmentMarker, out var selectedEnvironment) ||
            !string.Equals(selectedEnvironment, environment, StringComparison.Ordinal))
            throw Rejected("environment-mismatch");
        Merge(host, true, "host");

        foreach (var rule in catalog.Values)
        {
            values.TryGetValue(rule.Key, out var value);
            var supplied = IsSupplied(value);
            if (!string.IsNullOrWhiteSpace(value) && !supplied) throw Rejected("placeholder-value", rule.Key);
            var required = rule.Required || (rule.RequiredWhenTrue is { } condition &&
                values.TryGetValue(condition, out var enabled) && bool.TryParse(enabled, out var flag) && flag);
            if (required && !supplied) throw Rejected("required-value-missing", rule.Key);
            if (supplied && rule.PairedWith is { } pair &&
                (!values.TryGetValue(pair, out var paired) || !IsSupplied(paired)))
                throw Rejected("paired-value-missing", pair);
            if (supplied && !ValidType(value!, rule.Kind)) throw Rejected("invalid-value-type", rule.Key);
        }

        // ConfigurationBuilder.Build exposes its mutable provider List through
        // IConfigurationRoot. Freeze the collection as well as provider.Set.
        var configuration = new ConfigurationRoot(Array.AsReadOnly<IConfigurationProvider>([new FrozenProvider(values)]));
        var states = catalog.Values.Select(rule => new FoundationConfigurationKeyState(rule.Key,
            origins.GetValueOrDefault(rule.Key, "absent"), IsSupplied(values.GetValueOrDefault(rule.Key)))).ToArray();
        return new(configuration, Array.AsReadOnly(states));

        void Merge(Dictionary<string, string?> layer, bool privateLayer, string name)
        {
            foreach (var (key, value) in layer)
            {
                // Unknown names themselves can be private dictionary entries.
                if (!catalog.TryGetValue(key, out var rule)) throw Rejected("unknown-key");
                if (rule.HostPrivate != privateLayer) throw Rejected("wrong-key-owner", rule.Key);
                values[rule.Key] = value;
                origins[rule.Key] = name;
            }
        }
    }

    private static Dictionary<string, string?> Parse(string json, bool flat)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw Rejected("invalid-document");
            RejectDuplicateProperties(document.RootElement);
            if (flat && document.RootElement.EnumerateObject().Any(property =>
                property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array))
                throw Rejected("host-must-be-flat");
            // Standard provider also rejects case-insensitive flattened duplicates.
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var configuration = new ConfigurationBuilder().AddJsonStream(stream).Build();
            using var configurationLifetime = (IDisposable)configuration;
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in configuration.AsEnumerable())
            {
                // TryGet distinguishes synthetic parents from actual JSON entries.
                if (configuration.Providers.Single().TryGet(entry.Key, out var value)) values.Add(entry.Key, value);
            }
            if (values.Keys.Any(key => values.Keys.Any(other => other.StartsWith(key + ":", StringComparison.OrdinalIgnoreCase))))
                throw Rejected("conflicting-key-shape");
            return values;
        }
        catch
        {
            throw Rejected("invalid-document");
        }
    }

    private static void RejectDuplicateProperties(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in node.EnumerateObject())
            {
                if (!seen.Add(property.Name)) throw Rejected("duplicate-property");
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
            foreach (var item in node.EnumerateArray()) RejectDuplicateProperties(item);
    }

    private static bool IsSupplied(string? value) => !string.IsNullOrWhiteSpace(value) &&
        !value.Trim().StartsWith('<') && !value.Trim().StartsWith("${", StringComparison.Ordinal);

    private static bool ValidType(string value, FoundationConfigurationValueKind kind) => kind switch
    {
        FoundationConfigurationValueKind.String => true,
        FoundationConfigurationValueKind.Boolean => bool.TryParse(value, out _),
        FoundationConfigurationValueKind.Integer => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        FoundationConfigurationValueKind.Number => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number),
        _ => false
    };

    private static InvalidOperationException Rejected(string code, string? catalogKey = null) =>
        new($"Host configuration rejected: {code}{(catalogKey is null ? "" : ": " + catalogKey)}.");

    private sealed class FrozenProvider : ConfigurationProvider
    {
        public FrozenProvider(Dictionary<string, string?> values) =>
            Data = new Dictionary<string, string?>(values, StringComparer.OrdinalIgnoreCase);
        public override void Set(string key, string? value) => throw Rejected("snapshot-read-only");
    }
}
