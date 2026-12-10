using System.Text.Json;

namespace Foundation.Dotnet.Application.TableQueries;

public static class TableImportArtifactAssociations
{
    private const string PreviewPrefix = "foundation-table-import-preview:";
    private const string OperationPrefix = "foundation-table-import-operation:";
    private const string PreviewOperationProperty = "foundationTableImportPreviewOperationId";

    public static string CreatePreviewKey(Guid sourceArtifactId) =>
        $"{PreviewPrefix}{sourceArtifactId:N}";

    public static bool TryParsePreviewKey(string? associationKey, out Guid sourceArtifactId)
    {
        sourceArtifactId = Guid.Empty;
        return associationKey is not null &&
               associationKey.StartsWith(PreviewPrefix, StringComparison.Ordinal) &&
               Guid.TryParseExact(associationKey[PreviewPrefix.Length..], "N", out sourceArtifactId);
    }

    public static string CreateOperationKey(Guid operationId, Guid ownerUserId, Guid sourceArtifactId) =>
        $"{OperationPrefix}{operationId:N}:{ownerUserId:N}:{sourceArtifactId:N}";

    public static bool TryParseOperationKey(
        string? associationKey,
        out Guid operationId,
        out Guid ownerUserId,
        out Guid sourceArtifactId)
    {
        operationId = Guid.Empty;
        ownerUserId = Guid.Empty;
        sourceArtifactId = Guid.Empty;
        if (associationKey is null || !associationKey.StartsWith(OperationPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = associationKey[OperationPrefix.Length..].Split(':');
        return parts.Length == 3 &&
               Guid.TryParseExact(parts[0], "N", out operationId) &&
               Guid.TryParseExact(parts[1], "N", out ownerUserId) &&
               Guid.TryParseExact(parts[2], "N", out sourceArtifactId);
    }

    public static string CreatePreviewOperationTags(Guid operationId) =>
        $"{{\"{PreviewOperationProperty}\":\"{operationId:N}\"}}";

    public static bool TryParsePreviewOperationTags(string? tagsJson, out Guid operationId)
    {
        operationId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(tagsJson))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(tagsJson);
            return document.RootElement.TryGetProperty(PreviewOperationProperty, out var value) &&
                   Guid.TryParseExact(value.GetString(), "N", out operationId) && operationId != Guid.Empty;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}

public static class TableImportOperationTypes
{
    public const string JobType = "Foundation.TableImports.Execute";
    public const string Preview = "preview";
    public const string Apply = "apply";
}

public static class TableImportOperationPayloadValidator
{
    public const int MaximumSourceRows = 100_000;

    public static bool IsValid(TableImportOperationPayload? payload)
    {
        if (payload is null || payload.OwnerUserId == Guid.Empty || payload.SourceArtifactId == Guid.Empty ||
            payload.SourceRows < 0 || payload.SourceRows > MaximumSourceRows ||
            string.IsNullOrWhiteSpace(payload.TableKey) || payload.TableKey.Length > 200 ||
            payload.TableKey.Any(char.IsControl) ||
            payload.Format is not ("csv" or "xlsx") ||
            string.IsNullOrWhiteSpace(payload.Mode) || payload.Mode.Length > 64 ||
            payload.Mode.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '_' and not '-'))
        {
            return false;
        }

        if (string.Equals(payload.OperationType, TableImportOperationTypes.Preview, StringComparison.Ordinal))
        {
            return payload.PreviewArtifactId is null && payload.PreviewFingerprint is null;
        }

        return string.Equals(payload.OperationType, TableImportOperationTypes.Apply, StringComparison.Ordinal) &&
               payload.PreviewArtifactId is Guid previewArtifactId && previewArtifactId != Guid.Empty &&
               IsLowerHexSha256(payload.PreviewFingerprint);
    }

    private static bool IsLowerHexSha256(string? value) =>
        value is { Length: 64 } && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
}

public sealed class TableImportOperationPayload
{
    public string OperationType { get; set; } = string.Empty;

    public string TableKey { get; set; } = string.Empty;

    public string Format { get; set; } = "csv";

    public string Mode { get; set; } = "upsert";

    public Guid SourceArtifactId { get; set; }

    public Guid? PreviewArtifactId { get; set; }

    public string? PreviewFingerprint { get; set; }

    public int SourceRows { get; set; }

    public Guid OwnerUserId { get; set; }
}

public sealed record TableImportOperationReceiptDto(
    Guid OperationId,
    string OperationType,
    string Status,
    int SourceRows,
    string StatusUrl,
    string ResultUrl);

public sealed class TableFilterCondition
{
    public string Field { get; set; } = string.Empty;

    public TableFilterOperator Operator { get; set; } = TableFilterOperator.Equals;

    public string? Value { get; set; }

    public string? ValueTo { get; set; }

    public List<string> Values { get; set; } = [];
}

public sealed class TableSortCondition
{
    public string Field { get; set; } = string.Empty;

    public TableSortDirection Direction { get; set; } = TableSortDirection.Asc;
}

public sealed class TableFacetRequest
{
    public string Field { get; set; } = string.Empty;
}

public sealed class TableQueryRequest
{
    public string? Search { get; set; }

    public List<TableFilterCondition> Filters { get; set; } = [];

    public List<TableSortCondition> Sort { get; set; } = [];

    public List<TableFacetRequest> Facets { get; set; } = [];

    public int Skip { get; set; }

    public int? Take { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool CompleteResult { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public List<TableSortCondition> RequiredStableSort { get; set; } = [];
}

public sealed class TableExportRequest
{
    public string Format { get; set; } = "json";

    public string? Search { get; set; }

    public List<TableFilterCondition> Filters { get; set; } = [];

    public List<TableSortCondition> Sort { get; set; } = [];

    public int Skip { get; set; }

    public int? Take { get; set; }

    public bool Email { get; set; }
}

public sealed record TableExportOperationReceiptDto(
    Guid OperationId,
    string Status,
    int KnownRowCount,
    string StatusUrl,
    string ResultUrl,
    string CancelUrl);

public static class TableExportOperationTypes
{
    public const string JobType = "Foundation.Tables.Export.v1";
}

public sealed class TableExportOperationPayload
{
    public string TableKey { get; set; } = string.Empty;

    public string Format { get; set; } = string.Empty;

    public string? Search { get; set; }

    public List<TableFilterCondition> Filters { get; set; } = [];

    public List<TableSortCondition> Sort { get; set; } = [];

    public Guid OwnerUserId { get; set; }

    public int KnownRowCount { get; set; }

    public bool Email { get; set; }
}

public static class TableExportOperationPayloadValidator
{
    public static bool IsValid(TableExportOperationPayload? payload)
    {
        if (payload is null || payload.OwnerUserId == Guid.Empty || payload.KnownRowCount < 0 ||
            string.IsNullOrWhiteSpace(payload.TableKey) || payload.TableKey.Length > 256 ||
            payload.Format is not ("json" or "csv" or "xlsx") ||
            payload.Search?.Length > 1024 || payload.Filters is null || payload.Sort is null ||
            payload.Filters.Count > 64 || payload.Sort.Count > 16)
        {
            return false;
        }

        try
        {
            return JsonSerializer.SerializeToUtf8Bytes(payload).Length <= 64 * 1024;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }
}

public sealed record TableExportArtifactDeliveryRequest(
    Guid OperationId,
    Guid OwnerUserId,
    Guid ArtifactId,
    string FileName,
    string MimeType,
    int RowCount);

public interface ITableExportAuthorizationPolicy
{
    Task<bool> IsAuthorizedAsync(
        string tableKey,
        CancellationToken cancellationToken = default);

    Task<bool> IsAuthorizedAsync(
        Guid ownerUserId,
        string tableKey,
        CancellationToken cancellationToken = default);
}

public interface ITableExportDeliveryService
{
    Task<string> BindToPrivateExportsAsync(
        TableExportArtifactDeliveryRequest request,
        CancellationToken cancellationToken = default);

    async Task<IReadOnlyList<string>> BindManyToPrivateExportsAsync(
        IReadOnlyList<TableExportArtifactDeliveryRequest> requests,
        CancellationToken cancellationToken = default)
    {
        var result = new List<string>(requests.Count);
        foreach (var request in requests)
        {
            result.Add(await BindToPrivateExportsAsync(request, cancellationToken));
        }
        return result;
    }

    Task<IReadOnlyList<Guid>> FindBoundPrivateExportArtifactsAsync(
        Guid operationId,
        Guid ownerUserId,
        IReadOnlyList<Guid> candidateArtifactIds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    Task<Guid> PublishBellAsync(
        TableExportArtifactDeliveryRequest request,
        CancellationToken cancellationToken = default);

    Task<Guid?> PublishEmailAsync(
        TableExportArtifactDeliveryRequest request,
        Guid notificationId,
        CancellationToken cancellationToken = default);
}

public sealed class TableImportRequest
{
    public string Format { get; set; } = "csv";

    public Guid SourceArtifactId { get; set; }

    public string Mode { get; set; } = "upsert";

    public string? Confirm { get; set; }

    public Guid? PreviewArtifactId { get; set; }

    public string? PreviewFingerprint { get; set; }
}

public sealed class TableImportPreviewRequest
{
    public string Format { get; set; } = "csv";

    public Guid SourceArtifactId { get; set; }

    public string Mode { get; set; } = "upsert";
}

public sealed record TableColumnDefinitionDto(
    string Field,
    string Title,
    TableFieldDataType DataType,
    bool Filterable = true,
    bool Sortable = true,
    bool VisibleByDefault = true,
    string? RendererKey = null,
    string? Format = null,
    string? Group = null,
    int? Width = null,
    bool IsKey = false,
    bool IsEditable = false,
    bool IsCalculated = false,
    IReadOnlyList<TableFilterOperator>? FilterOperators = null,
    int? MaxFilterValues = null,
    bool IncludeInUi = true,
    bool IncludeInExport = true,
    string? ExportHeader = null,
    TableColumnEditControl? EditControl = null,
    IReadOnlyList<TableFacetOptionDefinitionDto>? ValueOptions = null);

public enum TableColumnEditControl
{
    Text = 1,
    SingleSelect = 2
}

public sealed record TableFacetOptionDefinitionDto(
    string Value,
    string Label);

public sealed record TableFacetDefinitionDto(
    string Field,
    string Title,
    TableFieldDataType DataType,
    bool Multiple = true,
    IReadOnlyList<TableFacetOptionDefinitionDto>? Options = null);

public sealed record TableFacetValueCountDto(
    string Value,
    string Label,
    int Count,
    bool Selected = false);

public sealed record TableFacetResultDto(
    string Field,
    string Title,
    IReadOnlyList<TableFacetValueCountDto> Values);

public sealed record TablePagingDefinitionDto(
    int DefaultTake,
    int MaxTake);

public sealed record TableQueryProcessingGuardrailsDto(
    TableQueryProcessingMode ProcessingMode = TableQueryProcessingMode.ServerSide,
    int? MaxMaterializedRows = null,
    bool AllowsCalculatedFieldFiltering = false);

public enum TableFilterPresentation
{
    Sheet = 1,
    ToolbarFacets = 2
}

public sealed record TableRowActionMenuPresentationDto(
    string Title = "Actions",
    bool ShowTitle = true,
    bool ShowTitleSeparator = true,
    bool SeparateDestructiveActions = true);

public sealed record TablePresentationDefinitionDto(
    bool CompactToolbarActionLabels = false,
    TableFilterPresentation FilterPresentation = TableFilterPresentation.Sheet,
    TableRowActionMenuPresentationDto? RowActionMenu = null,
    IReadOnlyDictionary<string, string>? ActionLabels = null,
    string? SaveFilterLabel = null,
    string? RemoveFilterLabel = null);

public sealed record TableDefinitionDto(
    string TableKey,
    string Title,
    IReadOnlyList<TableColumnDefinitionDto> Columns,
    bool CanEdit = false,
    bool CanInsert = false,
    bool CanDelete = false,
    bool CanExport = false,
    bool CanImport = false,
    IReadOnlyList<string>? KeyFields = null,
    IReadOnlyList<TableFacetDefinitionDto>? Facets = null,
    string? RequiredPermissionName = null,
    TableQueryProcessingGuardrailsDto? Processing = null,
    bool SearchEnabled = false,
    IReadOnlyList<string>? SearchFields = null,
    IReadOnlyList<TableSortCondition>? StableSort = null,
    TablePagingDefinitionDto? Paging = null,
    bool CanEmpty = false,
    string? MutationActionProviderKey = null,
    IReadOnlyList<string>? MutationPermissionNames = null,
    string? EmptyRequiredConfirmation = null,
    IReadOnlyList<TableSortCondition>? DefaultSort = null,
    TablePresentationDefinitionDto? Presentation = null,
    bool CanOpen = false,
    IReadOnlyList<string>? ProviderAuthorizationPermissionNames = null,
    int? DirectExportMaxRows = null,
    TableValueValidationPolicyDto? ValueValidation = null);

public sealed record TableQueryResultDto(
    string TableKey,
    string Title,
    IReadOnlyList<TableColumnDefinitionDto> Columns,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    int TotalCount,
    int Skip,
    int Take,
    IReadOnlyList<TableFacetResultDto>? Facets = null,
    int? UnfilteredTotalCount = null);

public sealed record TableExportResponseDto(
    string TableKey,
    string Format,
    int RowCount,
    Guid ArtifactId,
    string FileName,
    string MimeType,
    string DownloadUrl,
    DateTime UtcNow);

public sealed record TableImportResponseDto(
    string TableKey,
    string Format,
    string Mode,
    Guid SourceArtifactId,
    Guid ResultArtifactId,
    int RowsRead,
    int Created,
    int Updated,
    int Unchanged,
    int Rejected,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors,
    DateTime UtcNow);

public enum TableImportPreviewIssueSeverity
{
    Warning = 1,
    Error = 2
}

public sealed record TableImportPreviewIssue(
    int RowNumber,
    string? Field,
    string Code,
    TableImportPreviewIssueSeverity Severity,
    string? Message = null);

public sealed record TableImportPreviewResponseDto(
    string TableKey,
    string Format,
    string Mode,
    Guid SourceArtifactId,
    string SourceDigest,
    Guid PreviewArtifactId,
    string PreviewFingerprint,
    int RowsRead,
    int Accepted,
    int Created,
    int Updated,
    int Unchanged,
    int Rejected,
    int ExactDuplicates,
    int ConflictingDuplicates,
    IReadOnlyList<TableImportPreviewIssue> Issues,
    DateTime PreviewedUtc,
    Guid? ErrorArtifactId = null,
    string? ErrorDownloadUrl = null);

public sealed record TableImportHandlerRequest(
    string TableKey,
    string Format,
    string Mode,
    Guid SourceArtifactId,
    string ContentText,
    DateTime ImportedUtc,
    TableImportAcceptedPreview AcceptedPreview,
    Func<TableImportHandlerResult, CancellationToken, Task> BeforeCommitAsync,
    TableValueValidationRunResult? ValueValidation = null);

public sealed record TableImportAcceptedPreview(
    string PreviewFingerprint,
    int RowsRead,
    int Created,
    int Updated,
    int Unchanged,
    int Rejected,
    int ExactDuplicates,
    int ConflictingDuplicates);

public sealed record TableImportPreviewHandlerRequest(
    string TableKey,
    string Format,
    string Mode,
    Guid SourceArtifactId,
    string ContentText,
    TableValueValidationRunResult? ValueValidation = null);

public sealed record TableImportPreviewHandlerResult(
    string TableKey,
    string Format,
    string Mode,
    Guid SourceArtifactId,
    int RowsRead,
    int Accepted,
    int Created,
    int Updated,
    int Unchanged,
    int Rejected,
    int ExactDuplicates,
    int ConflictingDuplicates,
    IReadOnlyList<TableImportPreviewIssue> Issues,
    string? SemanticFingerprint = null);

public sealed record TableImportHandlerResult(
    string TableKey,
    string Format,
    string Mode,
    Guid SourceArtifactId,
    int RowsRead,
    int Created,
    int Updated,
    int Unchanged,
    int Rejected,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors);

public enum TableImportSourceHeaderOrder
{
    Any = 1,
    Exact = 2
}

public sealed record TableImportSourceSchema(
    IReadOnlyList<string> RequiredHeaders,
    IReadOnlyList<string>? OptionalHeaders = null,
    TableImportSourceHeaderOrder HeaderOrder = TableImportSourceHeaderOrder.Any);

public enum TableValueValidationMode
{
    Import = 1,
    Insert = 2,
    Edit = 3
}

public sealed record TableValueValidationRuleDto(
    string Field,
    string ValidatorKey,
    IReadOnlyList<TableValueValidationMode> Modes,
    string? SourceHeader = null);

public sealed record TableValueValidationPolicyDto(
    IReadOnlyList<TableValueValidationRuleDto> Rules);

public sealed record TableValueValidationValue(
    string Field,
    int RowNumber,
    string Value);

public sealed record TableValueValidationRequest(
    string TableKey,
    TableValueValidationMode Mode,
    IReadOnlyList<TableValueValidationValue> Values);

public sealed record TableValueValidationIssue(
    int RowNumber,
    string Field,
    string Code,
    string Message);

public sealed record TableValueValidationRejectedValue(
    string Field,
    string NormalizedValue);

public sealed record TableValueValidationRunResult(
    bool IsApplicable,
    bool IsAvailable,
    IReadOnlyList<TableValueValidationIssue> Issues,
    IReadOnlyList<TableValueValidationRejectedValue> RejectedValues,
    string? SemanticFingerprint);

public sealed record TableValueBatchValidationRequest(
    string TableKey,
    string Field,
    TableValueValidationMode Mode,
    IReadOnlyList<string> NormalizedValues);

public enum TableValueBatchValidationStatus
{
    Valid = 1,
    Invalid = 2
}

public sealed record TableValueBatchValidationOutcome(
    string NormalizedValue,
    TableValueBatchValidationStatus Status,
    string? Code = null,
    string? Message = null);

public sealed record TableValueBatchValidationResult(
    bool IsAvailable,
    IReadOnlyList<TableValueBatchValidationOutcome> Outcomes,
    string? UnavailableCode = null,
    string? UnavailableMessage = null);

public interface ITableValueBatchValidator
{
    string ValidatorKey { get; }

    string Normalize(string value);

    Task<TableValueBatchValidationResult> ValidateAsync(
        TableValueBatchValidationRequest request,
        CancellationToken cancellationToken = default);
}

public interface ITableValueBatchValidatorRegistry
{
    ITableValueBatchValidator? GetValidator(string validatorKey);
}

public interface ITableValueValidationService
{
    Task<TableValueValidationRunResult> ValidateAsync(
        TableValueValidationRequest request,
        CancellationToken cancellationToken = default);
}

public interface ITableQueryProvider
{
    string TableKey { get; }

    Task<TableDefinitionDto> GetDefinitionAsync(
        CancellationToken cancellationToken = default);

    Task<TableQueryResultDto> QueryAsync(
        TableQueryRequest request,
        CancellationToken cancellationToken = default);
}

public interface ITableQueryProviderRegistry
{
    IReadOnlyCollection<string> GetTableKeys();

    ITableQueryProvider? GetProvider(string tableKey);
}

public interface ITableImportHandler
{
    string TableKey { get; }

    string RequiredConfirmation { get; }

    TableImportSourceSchema SourceSchema { get; }

    IReadOnlyCollection<string> SupportedFormats { get; }

    IReadOnlyCollection<string> SupportedModes { get; }

    Task<TableImportPreviewHandlerResult> PreviewAsync(
        TableImportPreviewHandlerRequest request,
        CancellationToken cancellationToken = default);

    Task<TableImportHandlerResult> ImportAsync(
        TableImportHandlerRequest request,
        CancellationToken cancellationToken = default);
}

public interface ITableImportHandlerRegistry
{
    ITableImportHandler? GetHandler(string tableKey);
}
