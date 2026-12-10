using System.Text.Json.Serialization;
using Foundation.Dotnet.Application.TableQueries;

namespace Foundation.Dotnet.Application.DataManifests;

public static class DataManifestVersions
{
    public const string V1 = "1.0";
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DataManifestKind
{
    Table = 1,
    Report = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DataManifestActionKind
{
    Query = 1,
    Run = 2,
    Export = 3,
    Import = 4,
    Edit = 5,
    Insert = 6,
    Delete = 7,
    Empty = 8,
    Open = 9
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DataManifestFilterControl
{
    Text = 1,
    SingleSelect = 2,
    MultiSelect = 3,
    Boolean = 4,
    NumberRange = 5,
    DateRange = 6,
    DatePreset = 7
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DataManifestFilterPresentation
{
    Sheet = 1,
    ToolbarFacets = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DataManifestColumnEditControl
{
    Text = 1,
    SingleSelect = 2
}

public sealed record DataManifestColumnValueOptionDefinition(
    string Value,
    string Label);

public sealed record DataManifestColumnDefinition(
    string Field,
    string Title,
    TableFieldDataType DataType,
    bool VisibleByDefault = true,
    bool IncludeInUi = true,
    bool IncludeInExport = true,
    string? ExcelHeader = null,
    string? RendererKey = null,
    string? Format = null,
    string? Group = null,
    int? Width = null,
    bool IsKey = false,
    bool IsEditable = false,
    bool IsCalculated = false,
    DataManifestColumnEditControl? EditControl = null,
    IReadOnlyList<DataManifestColumnValueOptionDefinition>? ValueOptions = null);

public sealed record DataManifestFilterDefinition(
    string Field,
    string Title,
    TableFieldDataType DataType,
    IReadOnlyList<TableFilterOperator> Operators,
    int? MaxValues = null,
    bool IsParameter = false,
    bool IncludeInUi = true,
    DataManifestFilterControl? Control = null);

public sealed record DataManifestFacetOptionDefinition(
    string Value,
    string Label);

public sealed record DataManifestFacetDefinition(
    string Field,
    string Title,
    TableFieldDataType DataType,
    bool Multiple = true,
    IReadOnlyList<DataManifestFacetOptionDefinition>? Options = null);

public sealed record DataManifestSortDefinition(
    string Field,
    string Title,
    TableSortDirection? DefaultDirection = null);

public sealed record DataManifestRowActionMenuDefinition(
    string Title = "Actions",
    bool ShowTitle = true,
    bool ShowTitleSeparator = true,
    bool SeparateDestructiveActions = true);

public sealed record DataManifestTablePresentationDefinition(
    bool CompactToolbarActionLabels = false,
    DataManifestFilterPresentation FilterPresentation = DataManifestFilterPresentation.Sheet,
    DataManifestRowActionMenuDefinition? RowActionMenu = null,
    IReadOnlyDictionary<string, string>? ActionLabels = null,
    string? SaveFilterLabel = null,
    string? RemoveFilterLabel = null);

public sealed record DataManifestPagingDefinition(
    int DefaultTake,
    int MaxTake);

public sealed record DataManifestProcessingDefinition(
    TableQueryProcessingMode Mode,
    int? MaxMaterializedRows = null,
    bool AllowsCalculatedFieldFiltering = false);

public sealed record DataManifestCapabilities(
    bool CanQuery = false,
    bool CanRun = false,
    bool CanExport = false,
    bool CanImport = false,
    bool CanEdit = false,
    bool CanInsert = false,
    bool CanDelete = false,
    bool CanEmpty = false,
    bool CanOpen = false);

public sealed record DataManifestActionDefinition(
    string ActionKey,
    DataManifestActionKind Kind,
    string ProviderKey,
    IReadOnlyList<string> RequiredPermissionNames,
    IReadOnlyList<DataManifestClaimRequirement>? RequiredClaimRequirements = null,
    string? RequiredConfirmation = null,
    IReadOnlyList<string>? RequiredAnyPermissionNames = null);

public sealed record DataManifestClaimRequirement(
    string ClaimType,
    IReadOnlyList<string> AllowedValues);

public sealed record DataManifestDefinition(
    string Version,
    string ManifestKey,
    DataManifestKind Kind,
    string Title,
    string? Description,
    IReadOnlyList<DataManifestColumnDefinition> Columns,
    IReadOnlyList<DataManifestActionDefinition> Actions,
    IReadOnlyList<string> DiscoveryPermissionNames,
    DataManifestCapabilities Capabilities,
    IReadOnlyList<string>? KeyFields = null,
    IReadOnlyList<DataManifestFilterDefinition>? Filters = null,
    IReadOnlyList<DataManifestFacetDefinition>? Facets = null,
    IReadOnlyList<DataManifestSortDefinition>? Sorts = null,
    DataManifestPagingDefinition? Paging = null,
    bool SearchEnabled = false,
    IReadOnlyList<string>? SearchFields = null,
    DataManifestProcessingDefinition? Processing = null,
    IReadOnlyList<string>? SupportedFormats = null,
    IReadOnlyList<string>? SupportedExecutionModes = null,
    IReadOnlyList<string>? SupportedOutputModes = null,
    IReadOnlyList<DataManifestClaimRequirement>? DiscoveryClaimRequirements = null,
    DataManifestTablePresentationDefinition? TablePresentation = null,
    IReadOnlyList<string>? DiscoveryAnyPermissionNames = null,
    IReadOnlyList<TableValueValidationRuleDto>? ValueValidationRules = null);
