using Foundation.Dotnet.Application.DataManifests;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.TableQueries;
using Foundation.Dotnet.Hosting.TableQueries;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Hosting.DataManifests;

internal sealed class FoundationTableDataManifestAdapter(
    IEnumerable<ITableQueryProvider> tableProviders,
    IEnumerable<ITableImportHandler> importHandlers,
    IOptions<FoundationTableQueryOptions> options,
    ITableValueBatchValidatorRegistry valueValidatorRegistry) : IDataManifestSource, IDataManifestActionProvider
{
    public const string ActionProviderKey = "foundation.table-query.v1";

    private static readonly IReadOnlyCollection<DataManifestActionKind> Actions =
    [
        DataManifestActionKind.Query,
        DataManifestActionKind.Export,
        DataManifestActionKind.Import,
        DataManifestActionKind.Open
    ];

    public string ProviderKey => ActionProviderKey;

    public IReadOnlyCollection<DataManifestActionKind> SupportedActions => Actions;

    public async Task<IReadOnlyCollection<DataManifestDefinition>> GetManifestsAsync(
        CancellationToken cancellationToken = default)
    {
        var providers = RequireUniqueByKey(tableProviders, provider => provider.TableKey, "table provider");
        var handlers = RequireUniqueByKey(importHandlers, handler => handler.TableKey, "table import handler");
        var manifests = new List<DataManifestDefinition>(providers.Count);

        foreach (var provider in providers.Values.OrderBy(provider => provider.TableKey, StringComparer.OrdinalIgnoreCase))
        {
            var definition = await provider.GetDefinitionAsync(cancellationToken);
            if (!string.Equals(provider.TableKey, definition.TableKey, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Table provider '{provider.TableKey}' returned definition '{definition.TableKey}'.");
            }

            handlers.TryGetValue(provider.TableKey, out var importHandler);
            if (definition.CanImport && importHandler is null)
            {
                throw new InvalidOperationException(
                    $"Table '{provider.TableKey}' enables import but has no registered import handler.");
            }

            if (!definition.CanImport && importHandler is not null)
            {
                throw new InvalidOperationException(
                    $"Table '{provider.TableKey}' registers an import handler but does not enable import.");
            }

            if ((definition.CanEdit || definition.CanInsert || definition.CanDelete || definition.CanEmpty) &&
                string.IsNullOrWhiteSpace(definition.MutationActionProviderKey))
            {
                throw new InvalidOperationException(
                    $"Table '{provider.TableKey}' declares a mutation capability without an explicit versioned manifest action provider.");
            }

            ValidateProviderAuthorization(definition);
            FoundationTableValueValidationPolicyValidator.Validate(
                definition,
                valueValidatorRegistry,
                importHandler);

            manifests.Add(CreateManifest(definition, importHandler, options.Value));
        }

        return manifests;
    }

    private static DataManifestDefinition CreateManifest(
        TableDefinitionDto definition,
        ITableImportHandler? importHandler,
        FoundationTableQueryOptions options)
    {
        var providerAuthorizationPermissions = definition.ProviderAuthorizationPermissionNames ?? [];
        var permissions = EffectivePermissions(
            definition.RequiredPermissionName,
            providerAuthorizationPermissions.Count > 0);
        var columns = definition.Columns.Select(column => new DataManifestColumnDefinition(
            column.Field,
            column.Title,
            column.DataType,
            column.VisibleByDefault,
            column.IncludeInUi,
            column.IncludeInExport,
            ExcelHeader: column.ExportHeader ?? column.Title,
            column.RendererKey,
            column.Format,
            column.Group,
            column.Width,
            column.IsKey,
            column.IsEditable,
            column.IsCalculated,
            column.EditControl switch
            {
                TableColumnEditControl.Text => DataManifestColumnEditControl.Text,
                TableColumnEditControl.SingleSelect => DataManifestColumnEditControl.SingleSelect,
                _ => null
            },
            column.ValueOptions?.Select(option =>
                new DataManifestColumnValueOptionDefinition(option.Value, option.Label)).ToList())).ToList();
        var filters = definition.Columns
            .Where(column => column.Filterable)
            .Select(column => new DataManifestFilterDefinition(
                column.Field,
                column.Title,
                column.DataType,
                column.FilterOperators is { Count: > 0 }
                    ? column.FilterOperators
                    : DefaultFilterOperators(column.DataType),
                column.MaxFilterValues))
            .ToList();
        var facets = (definition.Facets ?? [])
            .Select(facet => new DataManifestFacetDefinition(
                facet.Field,
                facet.Title,
                facet.DataType,
                facet.Multiple,
                facet.Options?.Select(option =>
                    new DataManifestFacetOptionDefinition(option.Value, option.Label)).ToList()))
            .ToList();
        var sorts = CreateSortDefinitions(definition);
        var actions = new List<DataManifestActionDefinition>
        {
            new(
                "query",
                DataManifestActionKind.Query,
                ActionProviderKey,
                permissions,
                RequiredAnyPermissionNames: providerAuthorizationPermissions)
        };

        if (definition.CanExport)
        {
            actions.Add(new(
                definition.DirectExportMaxRows is > 0 ? "direct-export" : "export",
                DataManifestActionKind.Export,
                ActionProviderKey,
                permissions,
                RequiredAnyPermissionNames: providerAuthorizationPermissions));
        }

        if (definition.CanImport)
        {
            actions.Add(new(
                "import",
                DataManifestActionKind.Import,
                ActionProviderKey,
                permissions.Concat([FoundationPermissionNames.TablesImport])
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                RequiredConfirmation: importHandler!.RequiredConfirmation));
        }

        if (definition.CanOpen)
        {
            actions.Add(new(
                "open",
                DataManifestActionKind.Open,
                ActionProviderKey,
                permissions,
                RequiredAnyPermissionNames: providerAuthorizationPermissions));
        }

        var mutationPermissions = permissions
            .Concat(definition.MutationPermissionNames ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        AddMutationAction(actions, definition.CanEdit, "edit", DataManifestActionKind.Edit,
            definition.MutationActionProviderKey, mutationPermissions);
        AddMutationAction(actions, definition.CanInsert, "insert", DataManifestActionKind.Insert,
            definition.MutationActionProviderKey, mutationPermissions);
        AddMutationAction(actions, definition.CanDelete, "delete", DataManifestActionKind.Delete,
            definition.MutationActionProviderKey, mutationPermissions);
        AddMutationAction(actions, definition.CanEmpty, "empty", DataManifestActionKind.Empty,
            definition.MutationActionProviderKey, mutationPermissions, definition.EmptyRequiredConfirmation);

        var processing = definition.Processing ?? new TableQueryProcessingGuardrailsDto();
        var paging = definition.Paging ?? new TablePagingDefinitionDto(options.DefaultTake, options.MaxTake);
        return new DataManifestDefinition(
            DataManifestVersions.V1,
            definition.TableKey,
            DataManifestKind.Table,
            definition.Title,
            Description: null,
            columns,
            actions,
            permissions,
            new DataManifestCapabilities(
                CanQuery: true,
                CanExport: definition.CanExport,
                CanImport: definition.CanImport,
                CanEdit: definition.CanEdit,
                CanInsert: definition.CanInsert,
                CanDelete: definition.CanDelete,
                CanEmpty: definition.CanEmpty,
                CanOpen: definition.CanOpen),
            definition.KeyFields ?? definition.Columns.Where(column => column.IsKey).Select(column => column.Field).ToList(),
            filters,
            facets,
            sorts,
            new DataManifestPagingDefinition(paging.DefaultTake, paging.MaxTake),
            definition.SearchEnabled,
            definition.SearchFields,
            new DataManifestProcessingDefinition(
                processing.ProcessingMode,
                processing.MaxMaterializedRows,
                processing.AllowsCalculatedFieldFiltering),
            SupportedFormats: SupportedFormats(definition, importHandler),
            TablePresentation: CreateTablePresentation(definition.Presentation),
            DiscoveryAnyPermissionNames: providerAuthorizationPermissions,
            ValueValidationRules: definition.ValueValidation?.Rules);
    }

    private static IReadOnlyList<DataManifestSortDefinition> CreateSortDefinitions(TableDefinitionDto definition)
    {
        var sortableColumns = definition.Columns
            .Where(column => column.Sortable)
            .ToDictionary(column => column.Field, StringComparer.OrdinalIgnoreCase);
        var visibleDefaultSort = definition.DefaultSort ?? (definition.StableSort ?? [])
            .Where(sort => sortableColumns.TryGetValue(sort.Field, out var column) && column.IncludeInUi)
            .ToList();
        var orderedDefaults = new List<DataManifestSortDefinition>();
        var defaultFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var sort in visibleDefaultSort)
        {
            if (!sortableColumns.TryGetValue(sort.Field, out var column))
            {
                throw new InvalidOperationException(
                    $"Table '{definition.TableKey}' declares visible default sort field '{sort.Field}' that is not sortable.");
            }

            if (!column.IncludeInUi)
            {
                throw new InvalidOperationException(
                    $"Table '{definition.TableKey}' declares hidden field '{sort.Field}' as a visible default sort.");
            }

            if (!defaultFields.Add(column.Field))
            {
                throw new InvalidOperationException(
                    $"Table '{definition.TableKey}' declares duplicate visible default sort field '{sort.Field}'.");
            }

            orderedDefaults.Add(new DataManifestSortDefinition(column.Field, column.Title, sort.Direction));
        }

        return orderedDefaults
            .Concat(sortableColumns.Values
                .Where(column => !defaultFields.Contains(column.Field))
                .Select(column => new DataManifestSortDefinition(column.Field, column.Title)))
            .ToList();
    }

    private static DataManifestTablePresentationDefinition? CreateTablePresentation(
        TablePresentationDefinitionDto? presentation)
    {
        if (presentation is null)
        {
            return null;
        }

        var rowActionMenu = presentation.RowActionMenu is null
            ? null
            : new DataManifestRowActionMenuDefinition(
                presentation.RowActionMenu.Title,
                presentation.RowActionMenu.ShowTitle,
                presentation.RowActionMenu.ShowTitleSeparator,
                presentation.RowActionMenu.SeparateDestructiveActions);
        return new DataManifestTablePresentationDefinition(
            presentation.CompactToolbarActionLabels,
            presentation.FilterPresentation == TableFilterPresentation.ToolbarFacets
                ? DataManifestFilterPresentation.ToolbarFacets
                : DataManifestFilterPresentation.Sheet,
            rowActionMenu,
            presentation.ActionLabels,
            presentation.SaveFilterLabel,
            presentation.RemoveFilterLabel);
    }

    private static void AddMutationAction(
        ICollection<DataManifestActionDefinition> actions,
        bool enabled,
        string actionKey,
        DataManifestActionKind kind,
        string? providerKey,
        IReadOnlyList<string> permissions,
        string? requiredConfirmation = null)
    {
        if (!enabled)
        {
            return;
        }

        actions.Add(new DataManifestActionDefinition(
            actionKey,
            kind,
            providerKey!,
            permissions,
            RequiredConfirmation: requiredConfirmation));
    }

    private static IReadOnlyList<string> EffectivePermissions(
        string? permissionName,
        bool usesProviderAuthorization) =>
        new[] { usesProviderAuthorization ? null : FoundationPermissionNames.TablesQuery, permissionName }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static void ValidateProviderAuthorization(TableDefinitionDto definition)
    {
        if (definition.ProviderAuthorizationPermissionNames is not { Count: > 0 } permissions)
        {
            return;
        }

        if (permissions.Any(string.IsNullOrWhiteSpace) ||
            permissions.Distinct(StringComparer.OrdinalIgnoreCase).Count() != permissions.Count)
        {
            throw new InvalidOperationException(
                $"Table '{definition.TableKey}' declares invalid provider-authorization permissions.");
        }

        if ((definition.CanExport && definition.DirectExportMaxRows is not > 0) ||
            definition.CanImport || definition.CanEdit || definition.CanInsert ||
            definition.CanDelete || definition.CanEmpty)
        {
            throw new InvalidOperationException(
                $"Table '{definition.TableKey}' may use provider authorization only for read-only query/open and bounded direct-export capabilities.");
        }
    }

    private static IReadOnlyList<string> SupportedFormats(
        TableDefinitionDto definition,
        ITableImportHandler? importHandler) =>
        (definition.CanExport ? new[] { "json", "csv", "xlsx" } : [])
            .Concat(importHandler?.SupportedFormats ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static IReadOnlyList<TableFilterOperator> DefaultFilterOperators(TableFieldDataType dataType) =>
        dataType switch
        {
            TableFieldDataType.Boolean =>
            [
                TableFilterOperator.Equals,
                TableFilterOperator.NotEquals,
                TableFilterOperator.In,
                TableFilterOperator.NotIn,
                TableFilterOperator.IsNull,
                TableFilterOperator.IsNotNull
            ],
            TableFieldDataType.String or TableFieldDataType.Json or TableFieldDataType.Other =>
            [
                TableFilterOperator.Equals,
                TableFilterOperator.NotEquals,
                TableFilterOperator.Contains,
                TableFilterOperator.StartsWith,
                TableFilterOperator.EndsWith,
                TableFilterOperator.In,
                TableFilterOperator.NotIn,
                TableFilterOperator.IsNull,
                TableFilterOperator.IsNotNull
            ],
            _ =>
            [
                TableFilterOperator.Equals,
                TableFilterOperator.NotEquals,
                TableFilterOperator.GreaterThan,
                TableFilterOperator.GreaterOrEqual,
                TableFilterOperator.LessThan,
                TableFilterOperator.LessOrEqual,
                TableFilterOperator.In,
                TableFilterOperator.NotIn,
                TableFilterOperator.IsNull,
                TableFilterOperator.IsNotNull,
                TableFilterOperator.Between
            ]
        };

    private static IReadOnlyDictionary<string, T> RequireUniqueByKey<T>(
        IEnumerable<T> values,
        Func<T, string> keySelector,
        string label)
    {
        var result = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in values)
        {
            var key = keySelector(value);
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new InvalidOperationException($"A registered {label} has an empty key.");
            }

            if (!result.TryAdd(key, value))
            {
                throw new InvalidOperationException($"Duplicate {label} key '{key}'.");
            }
        }

        return result;
    }
}
