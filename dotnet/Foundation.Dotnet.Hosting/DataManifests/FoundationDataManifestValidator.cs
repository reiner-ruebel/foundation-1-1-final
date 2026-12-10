using Foundation.Dotnet.Application.DataManifests;
using Foundation.Dotnet.Application.TableQueries;

namespace Foundation.Dotnet.Hosting.DataManifests;

public static class FoundationDataManifestValidator
{
    public static void Validate(
        DataManifestDefinition manifest,
        IReadOnlyDictionary<string, IDataManifestActionProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(providers);

        if (!string.Equals(manifest.Version, DataManifestVersions.V1, StringComparison.Ordinal))
        {
            throw Invalid(manifest, $"version '{manifest.Version}' is unsupported; expected '{DataManifestVersions.V1}'");
        }

        RequireDefinedEnum(manifest, manifest.Kind, "manifest kind");
        RequireText(manifest, manifest.ManifestKey, "manifest key");
        RequireText(manifest, manifest.Title, "title");
        RequireUnique(manifest, manifest.Columns, column => column.Field, "column field");
        RequireUnique(manifest, manifest.Actions, action => action.ActionKey, "action key");
        RequireUnique(manifest, manifest.Filters ?? [], filter => filter.Field, "filter field");
        RequireUnique(manifest, manifest.Facets ?? [], facet => facet.Field, "facet field");
        RequireUnique(manifest, manifest.Sorts ?? [], sort => sort.Field, "sort field");
        RequireUniqueStrings(manifest, manifest.DiscoveryPermissionNames, "discovery permission");
        RequireUniqueStrings(manifest, manifest.DiscoveryAnyPermissionNames ?? [], "discovery alternative permission");
        RequireUniqueStrings(manifest, manifest.KeyFields ?? [], "key field");
        RequireUniqueStrings(manifest, manifest.SearchFields ?? [], "search field");
        RequireUniqueStrings(manifest, manifest.SupportedFormats ?? [], "supported format");
        RequireUniqueStrings(manifest, manifest.SupportedExecutionModes ?? [], "supported execution mode");
        RequireUniqueStrings(manifest, manifest.SupportedOutputModes ?? [], "supported output mode");

        var validationModeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in manifest.ValueValidationRules ?? [])
        {
            RequireText(manifest, rule.Field, "value-validation field");
            RequireText(manifest, rule.ValidatorKey, $"value-validation '{rule.Field}' validator key");
            if (rule.Modes is not { Count: > 0 } || rule.Modes.Any(mode => !Enum.IsDefined(mode)) ||
                rule.Modes.Distinct().Count() != rule.Modes.Count)
            {
                throw Invalid(manifest, $"value-validation '{rule.Field}' modes are invalid");
            }

            foreach (var mode in rule.Modes)
            {
                if (!validationModeKeys.Add($"{rule.Field}|{mode}"))
                {
                    throw Invalid(manifest, $"value-validation '{rule.Field}' mode '{mode}' is duplicated");
                }
            }

            if (rule.Modes.Contains(TableValueValidationMode.Import) && string.IsNullOrWhiteSpace(rule.SourceHeader))
            {
                throw Invalid(manifest, $"value-validation '{rule.Field}' import source header is required");
            }
        }

        if (manifest.Columns.Count == 0)
        {
            throw Invalid(manifest, "at least one column is required");
        }

        if (manifest.DiscoveryPermissionNames.Count == 0 &&
            (manifest.DiscoveryAnyPermissionNames?.Count ?? 0) == 0 &&
            (manifest.DiscoveryClaimRequirements?.Count ?? 0) == 0)
        {
            throw Invalid(manifest, "at least one discovery permission or claim requirement is required");
        }

        var columns = manifest.Columns.ToDictionary(column => column.Field, StringComparer.OrdinalIgnoreCase);
        foreach (var rule in manifest.ValueValidationRules ?? [])
        {
            RequireField(manifest, columns, rule.Field, "value-validation field");
        }
        foreach (var column in manifest.Columns)
        {
            RequireText(manifest, column.Field, "column field");
            RequireText(manifest, column.Title, $"column '{column.Field}' title");
            RequireDefinedEnum(manifest, column.DataType, $"column '{column.Field}' data type");
            if (column.Width is <= 0)
            {
                throw Invalid(manifest, $"column '{column.Field}' width must be positive");
            }

            if (column.EditControl is not null)
            {
                RequireDefinedEnum(manifest, column.EditControl.Value, $"column '{column.Field}' edit control");
                if (!column.IsEditable)
                {
                    throw Invalid(manifest, $"column '{column.Field}' edit control requires an editable column");
                }
            }

            RequireUnique(manifest, column.ValueOptions ?? [], option => option.Value, $"column '{column.Field}' value option");
            foreach (var option in column.ValueOptions ?? [])
            {
                RequireText(manifest, option.Label, $"column '{column.Field}' value option '{option.Value}' label");
            }

            if (column.EditControl == DataManifestColumnEditControl.SingleSelect &&
                (column.ValueOptions?.Count ?? 0) == 0)
            {
                throw Invalid(manifest, $"column '{column.Field}' single-select editor requires value options");
            }
        }

        foreach (var keyField in manifest.KeyFields ?? [])
        {
            RequireField(manifest, columns, keyField, "key field");
            if (!columns[keyField].IsKey)
            {
                throw Invalid(manifest, $"key field '{keyField}' must be marked as a key column");
            }
        }

        foreach (var keyColumn in manifest.Columns.Where(column => column.IsKey))
        {
            if (!(manifest.KeyFields ?? []).Contains(keyColumn.Field, StringComparer.OrdinalIgnoreCase))
            {
                throw Invalid(manifest, $"key column '{keyColumn.Field}' must be declared in key fields");
            }
        }

        foreach (var searchField in manifest.SearchFields ?? [])
        {
            RequireField(manifest, columns, searchField, "search field");
        }

        if (manifest.SearchEnabled != ((manifest.SearchFields?.Count ?? 0) > 0))
        {
            throw Invalid(manifest, "search capability must match declared search fields");
        }

        foreach (var filter in manifest.Filters ?? [])
        {
            if (!filter.IsParameter)
            {
                RequireField(manifest, columns, filter.Field, "filter");
            }
            else
            {
                RequireText(manifest, filter.Field, "filter parameter field");
            }
            RequireText(manifest, filter.Title, $"filter '{filter.Field}' title");
            RequireDefinedEnum(manifest, filter.DataType, $"filter '{filter.Field}' data type");
            foreach (var filterOperator in filter.Operators)
            {
                RequireDefinedEnum(manifest, filterOperator, $"filter '{filter.Field}' operator");
            }
            if (!filter.IsParameter && columns[filter.Field].DataType != filter.DataType)
            {
                throw Invalid(manifest, $"filter '{filter.Field}' data type must match its column");
            }
            if (filter.Operators.Count == 0 || filter.Operators.Distinct().Count() != filter.Operators.Count)
            {
                throw Invalid(manifest, $"filter '{filter.Field}' must declare unique operators");
            }

            if (filter.MaxValues is <= 0)
            {
                throw Invalid(manifest, $"filter '{filter.Field}' maximum values must be positive");
            }
        }

        foreach (var facet in manifest.Facets ?? [])
        {
            RequireField(manifest, columns, facet.Field, "facet");
            RequireText(manifest, facet.Title, $"facet '{facet.Field}' title");
            RequireDefinedEnum(manifest, facet.DataType, $"facet '{facet.Field}' data type");
            if (columns[facet.Field].DataType != facet.DataType)
            {
                throw Invalid(manifest, $"facet '{facet.Field}' data type must match its column");
            }
            RequireUnique(manifest, facet.Options ?? [], option => option.Value, $"facet '{facet.Field}' option");
        }

        foreach (var sort in manifest.Sorts ?? [])
        {
            RequireField(manifest, columns, sort.Field, "sort");
            RequireText(manifest, sort.Title, $"sort '{sort.Field}' title");
            if (sort.DefaultDirection is not null)
            {
                RequireDefinedEnum(manifest, sort.DefaultDirection.Value, $"sort '{sort.Field}' default direction");
            }
        }

        if (manifest.Paging is not null &&
            (manifest.Paging.DefaultTake <= 0 ||
             manifest.Paging.MaxTake <= 0 ||
             manifest.Paging.DefaultTake > manifest.Paging.MaxTake))
        {
            throw Invalid(manifest, "paging requires positive bounds with DefaultTake less than or equal to MaxTake");
        }

        if (manifest.Processing?.MaxMaterializedRows is <= 0)
        {
            throw Invalid(manifest, "processing maximum materialized rows must be positive");
        }

        if (manifest.Processing is not null)
        {
            RequireDefinedEnum(manifest, manifest.Processing.Mode, "processing mode");
        }

        ValidateClaimRequirements(manifest, manifest.DiscoveryClaimRequirements ?? [], "discovery");

        var actionKinds = new HashSet<DataManifestActionKind>();
        foreach (var action in manifest.Actions)
        {
            RequireText(manifest, action.ActionKey, "action key");
            RequireDefinedEnum(manifest, action.Kind, $"action '{action.ActionKey}' kind");
            RequireText(manifest, action.ProviderKey, $"action '{action.ActionKey}' provider key");
            RequireUniqueStrings(manifest, action.RequiredPermissionNames, $"action '{action.ActionKey}' permission");
            RequireUniqueStrings(
                manifest,
                action.RequiredAnyPermissionNames ?? [],
                $"action '{action.ActionKey}' alternative permission");
            ValidateClaimRequirements(
                manifest,
                action.RequiredClaimRequirements ?? [],
                $"action '{action.ActionKey}'");
            if (action.RequiredPermissionNames.Count == 0 &&
                (action.RequiredAnyPermissionNames?.Count ?? 0) == 0 &&
                (action.RequiredClaimRequirements?.Count ?? 0) == 0)
            {
                throw Invalid(manifest, $"action '{action.ActionKey}' requires at least one permission or claim requirement");
            }

            if (!actionKinds.Add(action.Kind))
            {
                throw Invalid(manifest, $"action kind '{action.Kind}' is declared more than once");
            }

            if (!providers.TryGetValue(action.ProviderKey, out var provider))
            {
                throw Invalid(manifest, $"action '{action.ActionKey}' references missing provider '{action.ProviderKey}'");
            }

            if (!provider.SupportedActions.Contains(action.Kind))
            {
                throw Invalid(manifest, $"provider '{action.ProviderKey}' does not support action '{action.Kind}'");
            }
        }

        if (manifest.TablePresentation?.ActionLabels is { } actionLabels)
        {
            var actionKeys = manifest.Actions.Select(action => action.ActionKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (actionKey, label) in actionLabels)
            {
                RequireText(manifest, actionKey, "table presentation action label key");
                RequireText(manifest, label, $"table presentation action '{actionKey}' label");
                if (!actionKeys.Contains(actionKey))
                {
                    throw Invalid(manifest, $"table presentation action label '{actionKey}' does not reference a declared action");
                }
            }
        }

        if (manifest.TablePresentation?.SaveFilterLabel is { } saveFilterLabel)
        {
            RequireText(manifest, saveFilterLabel, "table presentation save-filter label");
        }

        if (manifest.TablePresentation?.RemoveFilterLabel is { } removeFilterLabel)
        {
            RequireText(manifest, removeFilterLabel, "table presentation remove-filter label");
        }

        ValidateCapability(manifest, actionKinds, DataManifestActionKind.Query, manifest.Capabilities.CanQuery);
        ValidateCapability(manifest, actionKinds, DataManifestActionKind.Run, manifest.Capabilities.CanRun);
        ValidateCapability(manifest, actionKinds, DataManifestActionKind.Export, manifest.Capabilities.CanExport);
        ValidateCapability(manifest, actionKinds, DataManifestActionKind.Import, manifest.Capabilities.CanImport);
        ValidateCapability(manifest, actionKinds, DataManifestActionKind.Edit, manifest.Capabilities.CanEdit);
        ValidateCapability(manifest, actionKinds, DataManifestActionKind.Insert, manifest.Capabilities.CanInsert);
        ValidateCapability(manifest, actionKinds, DataManifestActionKind.Delete, manifest.Capabilities.CanDelete);
        ValidateCapability(manifest, actionKinds, DataManifestActionKind.Empty, manifest.Capabilities.CanEmpty);
        ValidateCapability(manifest, actionKinds, DataManifestActionKind.Open, manifest.Capabilities.CanOpen);
    }

    private static void ValidateCapability(
        DataManifestDefinition manifest,
        IReadOnlySet<DataManifestActionKind> actions,
        DataManifestActionKind kind,
        bool enabled)
    {
        if (actions.Contains(kind) != enabled)
        {
            throw Invalid(manifest, $"capability '{kind}' must match its action declaration");
        }
    }

    private static void RequireField(
        DataManifestDefinition manifest,
        IReadOnlyDictionary<string, DataManifestColumnDefinition> columns,
        string field,
        string source)
    {
        RequireText(manifest, field, $"{source} field");
        if (!columns.ContainsKey(field))
        {
            throw Invalid(manifest, $"{source} '{field}' does not reference a declared column");
        }
    }

    private static void RequireUnique<T>(
        DataManifestDefinition manifest,
        IEnumerable<T> values,
        Func<T, string> keySelector,
        string label)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in values)
        {
            var key = keySelector(value);
            RequireText(manifest, key, label);
            if (!keys.Add(key))
            {
                throw Invalid(manifest, $"duplicate {label} '{key}'");
            }
        }
    }

    private static void RequireUniqueStrings(
        DataManifestDefinition manifest,
        IEnumerable<string> values,
        string label) =>
        RequireUnique(manifest, values, value => value, label);

    private static void ValidateClaimRequirements(
        DataManifestDefinition manifest,
        IReadOnlyList<DataManifestClaimRequirement> requirements,
        string source)
    {
        RequireUnique(manifest, requirements, requirement => requirement.ClaimType, $"{source} claim type");
        foreach (var requirement in requirements)
        {
            RequireUniqueStrings(manifest, requirement.AllowedValues, $"{source} claim '{requirement.ClaimType}' allowed value");
            if (requirement.AllowedValues.Count == 0)
            {
                throw Invalid(manifest, $"{source} claim '{requirement.ClaimType}' requires at least one allowed value");
            }
        }
    }

    private static void RequireText(DataManifestDefinition manifest, string? value, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw Invalid(manifest, $"{label} must not be empty");
        }
    }

    private static void RequireDefinedEnum<TEnum>(
        DataManifestDefinition manifest,
        TEnum value,
        string label)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            throw Invalid(manifest, $"{label} '{value}' is undefined");
        }
    }

    private static InvalidOperationException Invalid(DataManifestDefinition manifest, string detail) =>
        new($"Data manifest '{manifest.ManifestKey}' is invalid: {detail}.");
}
