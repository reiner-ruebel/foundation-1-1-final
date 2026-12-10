using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.DataManifests;
using Foundation.Dotnet.Application.Exports;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.TableQueries;
using Foundation.Dotnet.Hosting.Identity;
using Foundation.Dotnet.Hosting.DataManifests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Foundation.Dotnet.Hosting.TableQueries;

public static class FoundationTableQueryWebApplicationExtensions
{
    private const int MaxImportSourceBytes = 64 * 1024 * 1024;

    public static IEndpointRouteBuilder MapFoundationTableQueryEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapFoundationDataManifestEndpoints();

        var group = app
            .MapGroup("/api/foundation/tables")
            .WithTags("Foundation Tables")
            .WithDescription("Internal registered table query endpoints.")
            .RequireAuthorization();

        group.MapGet(
                "/",
                async Task<Ok<IReadOnlyList<string>>> (
                    ITableQueryProviderRegistry registry,
                    IDataManifestRegistry manifestRegistry,
                    IPermissionChecker permissionChecker,
                    CancellationToken cancellationToken) =>
                {
                    await manifestRegistry.ListAsync(cancellationToken);
                    var keys = new List<string>();
                    foreach (var tableKey in registry.GetTableKeys().Order(StringComparer.OrdinalIgnoreCase))
                    {
                        var provider = registry.GetProvider(tableKey);
                        if (provider is null)
                        {
                            continue;
                        }

                        var definition = await provider.GetDefinitionAsync(cancellationToken);
                        if (await HasTableQueryAccessAsync(definition, permissionChecker, ownerUserId: null, cancellationToken))
                        {
                            keys.Add(tableKey);
                        }
                    }

                    return TypedResults.Ok<IReadOnlyList<string>>(keys);
                })
            .WithName("FoundationTableList")
            .WithSummary("Lists registered Foundation table query providers.");

        group.MapGet(
                "/{tableKey}/definition",
                async Task<IResult> (
                    string tableKey,
                    ITableQueryProviderRegistry registry,
                    IDataManifestRegistry manifestRegistry,
                    IPermissionChecker permissionChecker,
                    CancellationToken cancellationToken) =>
                {
                    await manifestRegistry.ListAsync(cancellationToken);
                    var provider = registry.GetProvider(tableKey);
                    if (provider is null)
                    {
                        return TypedResults.NotFound();
                    }

                    var definition = await provider.GetDefinitionAsync(cancellationToken);
                    return await HasTableQueryAccessAsync(definition, permissionChecker, ownerUserId: null, cancellationToken)
                        ? TypedResults.Ok(definition)
                        : TypedResults.Forbid();
                })
            .WithName("FoundationTableDefinition")
            .WithSummary("Gets one registered Foundation table definition.")
            .Produces<TableDefinitionDto>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost(
                "/{tableKey}/query",
                async Task<IResult> (
                    string tableKey,
                    TableQueryRequest request,
                    ITableQueryProviderRegistry registry,
                    IDataManifestRegistry manifestRegistry,
                    IPermissionChecker permissionChecker,
                    CancellationToken cancellationToken) =>
                {
                    await manifestRegistry.ListAsync(cancellationToken);
                    var provider = registry.GetProvider(tableKey);
                    if (provider is null)
                    {
                        return TypedResults.NotFound();
                    }

                    try
                    {
                        var definition = await provider.GetDefinitionAsync(cancellationToken);
                        if (!await HasTableQueryAccessAsync(definition, permissionChecker, ownerUserId: null, cancellationToken))
                        {
                            return TypedResults.Forbid();
                        }

                        return TypedResults.Ok(await provider.QueryAsync(request, cancellationToken));
                    }
                    catch (InvalidOperationException exception)
                    {
                        return TypedResults.Problem(
                            title: "Invalid table query",
                            detail: exception.Message,
                            statusCode: StatusCodes.Status400BadRequest);
                    }
                })
            .WithName("FoundationTableQuery")
            .WithSummary("Queries one registered Foundation table provider.")
            .Produces<TableQueryResultDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost(
                "/{tableKey}/export",
                ExportAsync)
            .WithName("FoundationTableExport")
            .WithSummary("Exports one registered Foundation table query to a Foundation artifact.")
            .WithDescription("Requires foundation.tables.query. JSON, CSV, and XLSX artifacts are supported in v1.")
            .RequirePermission(FoundationPermissionNames.TablesQuery)
            .Accepts<TableExportRequest>("application/json")
            .Produces<TableExportResponseDto>()
            .Produces<TableExportOperationReceiptDto>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost(
                "/{tableKey}/export/download",
                DownloadExportAsync)
            .WithName("FoundationTableDirectExportDownload")
            .WithSummary("Downloads one bounded registered table query without creating an artifact.")
            .WithDescription("Requires the table provider's normal query authority and an explicit direct-export row bound. The response is never queued or retained as an artifact.")
            .Accepts<TableExportRequest>("application/json")
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost(
                "/{tableKey}/import/preview",
                PreviewImportAsync)
            .WithName("FoundationTableImportPreview")
            .WithSummary("Validates and classifies one registered Foundation table import without mutation.")
            .WithDescription("Requires foundation.tables.query and foundation.tables.import. The preview is deterministic, aggregate-only, and never applies rows.")
            .RequirePermission(FoundationPermissionNames.TablesQuery)
            .RequirePermission(FoundationPermissionNames.TablesImport)
            .DisallowFoundationImpersonation()
            .Accepts<TableImportPreviewRequest>("application/json")
            .Produces<TableImportPreviewResponseDto>()
            .Produces<TableImportOperationReceiptDto>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet(
                "/{tableKey}/import/template",
                DownloadImportTemplateAsync)
            .WithName("FoundationTableImportTemplate")
            .WithSummary("Downloads a header-only template for one registered Foundation table import.")
            .WithDescription("Requires foundation.tables.query and foundation.tables.import. The direct CSV or one-sheet XLSX response is generated from the registered import source schema and creates no artifact.")
            .RequirePermission(FoundationPermissionNames.TablesQuery)
            .RequirePermission(FoundationPermissionNames.TablesImport)
            .DisallowFoundationImpersonation()
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost(
                "/{tableKey}/import",
                ImportAsync)
            .WithName("FoundationTableImport")
            .WithSummary("Imports data into one registered Foundation table from a source artifact.")
            .WithDescription("Requires foundation.tables.query and foundation.tables.import plus an accepted matching preview. Apply remains fail-closed until the governed apply contract is enabled.")
            .RequirePermission(FoundationPermissionNames.TablesQuery)
            .RequirePermission(FoundationPermissionNames.TablesImport)
            .DisallowFoundationImpersonation()
            .Accepts<TableImportRequest>("application/json")
            .Produces<TableImportResponseDto>()
            .Produces<TableImportOperationReceiptDto>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status404NotFound);

        FoundationTableImportOperationEndpoints.Map(app);
        FoundationTableExportOperationEndpoints.Map(app);

        return app;
    }

    private static Task<IResult> PreviewImportAsync(
        string tableKey,
        TableImportPreviewRequest request,
        FoundationTableImportOperationCoordinator coordinator,
        CancellationToken cancellationToken) =>
        coordinator.DispatchPreviewAsync(tableKey, request, cancellationToken);

    private static async Task<IResult> DownloadImportTemplateAsync(
        string tableKey,
        string? format,
        ITableQueryProviderRegistry registry,
        IDataManifestRegistry manifestRegistry,
        ITableImportHandlerRegistry importRegistry,
        IExcelWorkbookWriter excelWorkbookWriter,
        IPermissionChecker permissionChecker,
        CancellationToken cancellationToken)
    {
        await manifestRegistry.ListAsync(cancellationToken);
        var provider = registry.GetProvider(tableKey);
        if (provider is null)
        {
            return TypedResults.NotFound();
        }

        var definition = await provider.GetDefinitionAsync(cancellationToken);
        if (!await HasTableQueryAccessAsync(definition, permissionChecker, ownerUserId: null, cancellationToken))
        {
            return TypedResults.Forbid();
        }

        if (!definition.CanImport)
        {
            return InvalidImportTemplate($"Table '{tableKey}' is not marked as importable.");
        }

        var handler = importRegistry.GetHandler(tableKey);
        if (handler is null)
        {
            return InvalidImportTemplate($"No import handler is registered for table '{tableKey}'.");
        }

        var requestedFormat = string.IsNullOrWhiteSpace(format) ? "xlsx" : format;
        var normalizedFormat = FoundationTableExportWriter.NormalizeFormat(requestedFormat);
        if (!handler.SupportedFormats.Contains(normalizedFormat, StringComparer.OrdinalIgnoreCase) ||
            normalizedFormat is not "csv" and not "xlsx")
        {
            return InvalidImportTemplate($"Table import template format '{requestedFormat}' is not supported.");
        }

        try
        {
            var template = await FoundationTableImportTemplateWriter.WriteAsync(
                normalizedFormat,
                definition.TableKey,
                definition.Title,
                handler.SourceSchema,
                excelWorkbookWriter,
                cancellationToken);
            var fileName = $"{FoundationTableExportWriter.CreateSafeTableKey(definition.TableKey)}-import-template.{template.Extension}";
            return Results.File(template.ContentBytes, template.MimeType, fileName, enableRangeProcessing: false);
        }
        catch (InvalidOperationException exception)
        {
            return InvalidImportTemplate(exception.Message);
        }
    }

    internal static async Task<IResult> PreviewImportCoreAsync(
        string tableKey,
        TableImportPreviewRequest request,
        ITableQueryProviderRegistry registry,
        IDataManifestRegistry manifestRegistry,
        ITableImportHandlerRegistry importRegistry,
        IArtifactService artifactService,
        IArtifactParentChildCreateService artifactParentChildCreateService,
        IArtifactStreamService artifactStreamService,
        IExcelWorkbookWriter excelWorkbookWriter,
        IPermissionChecker permissionChecker,
        TableImportBackgroundExecutionContext? backgroundContext,
        CancellationToken cancellationToken)
    {
        await manifestRegistry.ListAsync(cancellationToken);
        if (request.SourceArtifactId == Guid.Empty)
        {
            return InvalidImportPreview("SourceArtifactId is required.");
        }

        var provider = registry.GetProvider(tableKey);
        if (provider is null)
        {
            return TypedResults.NotFound();
        }

        var definition = await provider.GetDefinitionAsync(cancellationToken);
        if (!await HasTableAccessAsync(definition, permissionChecker, backgroundContext?.OwnerUserId, cancellationToken))
        {
            return TypedResults.Forbid();
        }

        if (!definition.CanImport)
        {
            return InvalidImportPreview($"Table '{tableKey}' is not marked as importable.");
        }

        var handler = importRegistry.GetHandler(tableKey);
        if (handler is null)
        {
            return InvalidImportPreview($"No import handler is registered for table '{tableKey}'.");
        }

        if (string.IsNullOrWhiteSpace(request.Format))
        {
            return InvalidImportPreview("Table import format is required.");
        }

        var format = FoundationTableExportWriter.NormalizeFormat(request.Format);
        var mode = request.Mode?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!handler.SupportedFormats.Contains(format, StringComparer.OrdinalIgnoreCase))
        {
            return InvalidImportPreview($"Table import format '{request.Format}' is not supported.");
        }

        if (!handler.SupportedModes.Contains(mode, StringComparer.OrdinalIgnoreCase))
        {
            return InvalidImportPreview($"Table import mode '{request.Mode}' is not supported.");
        }

        await using var source = await artifactStreamService.OpenReadAsync(
            CreateSourceOpenRequest(request.SourceArtifactId, backgroundContext),
            cancellationToken);
        if (source is null)
        {
            return InvalidImportPreview("The source artifact is not available.");
        }

        if (!IsImportSourceFormatCompatible(format, source.FileName, source.MimeType))
        {
            return InvalidImportPreview("The source artifact does not match the requested import format.");
        }

        try
        {
            if (source.Length > MaxImportSourceBytes)
            {
                throw new InvalidOperationException("The import source exceeds the supported boundary.");
            }

            await using var sourceBuffer = new MemoryStream();
            var copyBuffer = new byte[81920];
            while (true)
            {
                var bytesRead = await source.Content.ReadAsync(copyBuffer, cancellationToken);
                if (bytesRead == 0)
                {
                    break;
                }

                if (sourceBuffer.Length > MaxImportSourceBytes - bytesRead)
                {
                    throw new InvalidOperationException("The import source exceeds the supported boundary.");
                }

                await sourceBuffer.WriteAsync(copyBuffer.AsMemory(0, bytesRead), cancellationToken);
            }
            var sourceBytes = sourceBuffer.ToArray();
            var sourceDigest = Convert.ToHexString(SHA256.HashData(sourceBytes)).ToLowerInvariant();
            var importContent = format == "xlsx"
                ? FoundationTableExcelImportReader.ReadAsCsv(sourceBytes)
                : Encoding.UTF8.GetString(sourceBytes);
            var sourceInspection = FoundationTableImportOperationSourceInspector.InspectCsv(
                importContent,
                handler.SourceSchema);
            if (!sourceInspection.IsStructurallyValid)
            {
                return InvalidImportPreview(
                    FoundationTableImportOperationSourceInspector.CreateStructuralDiagnostic(
                        sourceInspection,
                        handler.SourceSchema) +
                    (backgroundContext is null ? " No background operation was created." : string.Empty));
            }

            var rawResult = await handler.PreviewAsync(new TableImportPreviewHandlerRequest(
                tableKey,
                format,
                mode,
                request.SourceArtifactId,
                importContent), cancellationToken);
            var result = ValidatePreviewResult(rawResult, tableKey, format, mode, request.SourceArtifactId);
            var orderedIssues = result.Issues
                .OrderBy(issue => issue.RowNumber)
                .ThenBy(issue => issue.Field, StringComparer.Ordinal)
                .ThenBy(issue => issue.Code, StringComparer.Ordinal)
                .ThenBy(issue => issue.Severity)
                .ThenBy(issue => issue.Message, StringComparer.Ordinal)
                .ToList();
            var previewFingerprint = ComputePreviewFingerprint(result, format, mode, sourceDigest, orderedIssues);
            var previewedUtc = DateTime.UtcNow;
            ExcelWorkbookWriteResult? errorWorkbook = null;
            if (orderedIssues.Count > 0)
            {
                errorWorkbook = await excelWorkbookWriter.WriteAsync(new ExcelWorkbookWriteRequest
                {
                    Options = new ExcelWorkbookOptions
                    {
                        Creator = "FoundationTableImportPreview",
                        CreatedUtc = new DateTimeOffset(previewedUtc)
                    },
                    Worksheets =
                    [
                        new ExcelWorksheetWriteRequest
                        {
                            Name = "Validation Errors",
                            Title = "Table import validation errors",
                            Columns =
                            [
                                new("rowNumber", "Row", TableFieldDataType.Integer),
                                new("field", "Field"),
                                new("code", "Code"),
                                new("severity", "Severity"),
                                new("message", "Message")
                            ],
                            Rows = orderedIssues.Select(issue => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
                            {
                                ["rowNumber"] = issue.RowNumber,
                                ["field"] = issue.Field,
                                ["code"] = issue.Code,
                                ["severity"] = issue.Severity.ToString(),
                                ["message"] = issue.Message
                            }).ToList()
                        }
                    ]
                }, cancellationToken);
            }

            var previewContent = JsonSerializer.Serialize(new
            {
                version = "1.0",
                finalReconciliationVersion = "foundation-table-import-v1",
                terminalCheckpoint = backgroundContext is null ? null : "reconciled",
                result.TableKey,
                format,
                mode,
                sourceArtifactId = request.SourceArtifactId,
                sourceDigest,
                operationId = backgroundContext?.OperationId,
                previewFingerprint,
                result.RowsRead,
                result.Accepted,
                result.Created,
                result.Updated,
                result.Unchanged,
                result.Rejected,
                result.ExactDuplicates,
                result.ConflictingDuplicates,
                issues = orderedIssues,
                hasErrorWorkbook = errorWorkbook is not null,
                previewedUtc
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
            var previewArtifactRequest = new CreateArtifactRequest
            {
                ArtifactType = ArtifactType.Json,
                StorageKind = ArtifactStorageKind.Database,
                Title = $"Table import preview: {result.TableKey}",
                Description = $"Aggregate no-mutation import preview for {definition.Title}.",
                Group = "Foundation.TableImportPreviews",
                TagsJson = backgroundContext is null
                    ? null
                    : TableImportArtifactAssociations.CreatePreviewOperationTags(backgroundContext.OperationId),
                MimeType = "application/json",
                FileName = $"{FoundationTableExportWriter.CreateSafeFileName(result.TableKey, previewedUtc, "json").Replace(".json", "-import-preview.json", StringComparison.Ordinal)}",
                ContentText = previewContent,
                ParentArtifactId = request.SourceArtifactId,
                Producer = "FoundationTableImportPreview",
                ProducerVersion = "v1",
                MetadataJson = JsonSerializer.Serialize(new
                {
                    version = "1.0",
                    finalReconciliationVersion = "foundation-table-import-v1",
                    terminalCheckpoint = backgroundContext is null ? null : "reconciled",
                    result.TableKey,
                    format,
                    mode,
                    sourceArtifactId = request.SourceArtifactId,
                    sourceDigest,
                    operationId = backgroundContext?.OperationId,
                    previewFingerprint,
                    result.RowsRead,
                    result.Accepted,
                    result.Created,
                    result.Updated,
                    result.Unchanged,
                    result.Rejected,
                    result.ExactDuplicates,
                    result.ConflictingDuplicates,
                    issues = orderedIssues,
                    hasErrorWorkbook = errorWorkbook is not null,
                    previewedUtc
                }, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                RetentionCategory = "FoundationTableImportPreviews"
            };

            Guid? errorArtifactId = null;
            Guid previewArtifactId;
            if (errorWorkbook is not null)
            {
                var artifactPair = await artifactParentChildCreateService.CreateAsync(
                    previewArtifactRequest,
                    parentArtifactId => new CreateArtifactRequest
                    {
                        ArtifactType = ArtifactType.Excel,
                        StorageKind = ArtifactStorageKind.Database,
                        Title = $"Table import validation errors: {result.TableKey}",
                        Description = $"Bounded validation issue workbook for preview {parentArtifactId:N}.",
                        Group = "Foundation.TableImportPreviewErrors",
                        MimeType = errorWorkbook.MimeType,
                        FileName = FoundationTableExportWriter.CreateSafeFileName(
                            $"{result.TableKey}-import-errors",
                            previewedUtc,
                            errorWorkbook.FileExtension),
                        ContentBytes = errorWorkbook.ContentBytes,
                        ParentArtifactId = parentArtifactId,
                        JobId = backgroundContext?.OperationId,
                        Producer = "FoundationTableImportPreviewErrors",
                        ProducerVersion = "v1",
                        MetadataJson = JsonSerializer.Serialize(new
                        {
                            result.TableKey,
                            format,
                            mode,
                            sourceArtifactId = request.SourceArtifactId,
                            sourceDigest,
                            operationId = backgroundContext?.OperationId,
                            previewArtifactId = parentArtifactId,
                            previewFingerprint,
                            issueCount = orderedIssues.Count
                        }, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                        RetentionCategory = "FoundationTableImportPreviewErrors"
                    },
                    cancellationToken);
                previewArtifactId = artifactPair.ParentArtifactId;
                errorArtifactId = artifactPair.ChildArtifactId;
            }
            else
            {
                previewArtifactId = await artifactService.CreateAsync(previewArtifactRequest, cancellationToken);
            }

            return TypedResults.Ok(new TableImportPreviewResponseDto(
                result.TableKey,
                format,
                mode,
                request.SourceArtifactId,
                sourceDigest,
                previewArtifactId,
                previewFingerprint,
                result.RowsRead,
                result.Accepted,
                result.Created,
                result.Updated,
                result.Unchanged,
                result.Rejected,
                result.ExactDuplicates,
                result.ConflictingDuplicates,
                orderedIssues,
                previewedUtc,
                errorArtifactId,
                errorArtifactId.HasValue
                    ? $"/api/foundation/artifacts/{errorArtifactId.Value}/download"
                    : null));
        }
        catch (InvalidOperationException)
        {
            return InvalidImportPreview("The source could not be safely previewed.");
        }
    }

    private static Task<IResult> ExportAsync(
        string tableKey,
        TableExportRequest request,
        FoundationTableExportOperationCoordinator coordinator,
        CancellationToken cancellationToken) =>
        coordinator.DispatchAsync(tableKey, request, cancellationToken);

    internal static async Task<IResult> DownloadExportAsync(
        string tableKey,
        TableExportRequest request,
        ITableQueryProviderRegistry registry,
        IDataManifestRegistry manifestRegistry,
        FoundationTableCompleteResultReader completeResultReader,
        IExcelWorkbookWriter excelWorkbookWriter,
        Microsoft.Extensions.Options.IOptions<FoundationArtifactOptions> artifactOptions,
        IPermissionChecker permissionChecker,
        ITableExportAuthorizationPolicy exportAuthorizationPolicy,
        CancellationToken cancellationToken)
    {
        if (!await exportAuthorizationPolicy.IsAuthorizedAsync(tableKey, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        await manifestRegistry.ListAsync(cancellationToken);
        var provider = registry.GetProvider(tableKey);
        if (provider is null)
        {
            return TypedResults.NotFound();
        }

        var definition = await provider.GetDefinitionAsync(cancellationToken);
        if (!await HasTableQueryAccessAsync(definition, permissionChecker, ownerUserId: null, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        if (!definition.CanExport || definition.DirectExportMaxRows is not > 0)
        {
            return DirectExportUnavailable("Immediate download is not enabled for this table.");
        }

        var format = FoundationTableExportWriter.NormalizeFormat(request.Format);
        if (format is not ("json" or "csv" or "xlsx"))
        {
            return TypedResults.Problem(
                title: "Invalid table export",
                detail: "The requested immediate-download format is not supported.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var query = new TableQueryRequest
        {
            Search = request.Search,
            Filters = request.Filters ?? [],
            Sort = request.Sort ?? []
        };

        try
        {
            var probe = await provider.QueryAsync(new TableQueryRequest
            {
                Search = query.Search,
                Filters = query.Filters,
                Sort = query.Sort,
                Skip = 0,
                Take = 1
            }, cancellationToken);
            if (probe.TotalCount < 0 || probe.Rows.Count > 1 || probe.TotalCount > definition.DirectExportMaxRows.Value)
            {
                return probe.TotalCount > definition.DirectExportMaxRows.Value
                    ? DirectExportUnavailable($"This export has {probe.TotalCount} rows and is too large for immediate download. Narrow the table filters and try again.")
                    : DirectExportUnavailable("The immediate export size could not be established safely.");
            }

            var result = await completeResultReader.ReadAsync(provider, definition, query, cancellationToken);
            if (result.TotalCount != result.Rows.Count || result.Rows.Count > definition.DirectExportMaxRows.Value)
            {
                return DirectExportUnavailable("This export is too large for immediate download. Narrow the table filters and try again.");
            }

            var exportedUtc = DateTime.UtcNow;
            var export = await FoundationTableExportWriter.WriteAsync(
                format,
                result,
                exportedUtc,
                excelWorkbookWriter,
                artifactOptions.Value.MaxDatabaseContentBytes,
                cancellationToken);
            var bytes = export.ContentBytes ?? Encoding.UTF8.GetBytes(export.ContentText ?? string.Empty);
            var fileName = FoundationTableExportWriter.CreateSafeFileName(result.TableKey, exportedUtc, export.Extension);
            return TypedResults.File(bytes, export.MimeType, fileName);
        }
        catch (InvalidOperationException)
        {
            return DirectExportUnavailable("This table cannot be downloaded immediately with the current filters. Narrow the filters and try again.");
        }
    }

    private static IResult DirectExportUnavailable(string detail) => TypedResults.Problem(
        title: "Table export unavailable",
        detail: detail,
        statusCode: StatusCodes.Status409Conflict);

    internal static async Task<IResult> ExportCoreAsync(
        string tableKey,
        TableExportRequest request,
        ITableQueryProviderRegistry registry,
        IDataManifestRegistry manifestRegistry,
        FoundationTableCompleteResultReader completeResultReader,
        IArtifactService artifactService,
        IExcelWorkbookWriter excelWorkbookWriter,
        Microsoft.Extensions.Options.IOptions<FoundationArtifactOptions> artifactOptions,
        IPermissionChecker permissionChecker,
        TableExportBackgroundExecutionContext? backgroundContext,
        CancellationToken cancellationToken)
    {
        await manifestRegistry.ListAsync(cancellationToken);
        var provider = registry.GetProvider(tableKey);
        if (provider is null)
        {
            return TypedResults.NotFound();
        }

        var definition = await provider.GetDefinitionAsync(cancellationToken);
        if (!await HasTableAccessAsync(definition, permissionChecker, backgroundContext?.OwnerUserId, cancellationToken))
        {
            return TypedResults.Forbid();
        }

        if (definition.DirectExportMaxRows is > 0)
        {
            return TypedResults.Problem(
                title: "Table export is immediate-download only",
                detail: "This table does not support durable export operations.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!definition.CanExport)
        {
            return TypedResults.Problem(
                title: "Table export is not enabled",
                detail: $"Table '{tableKey}' is not marked as exportable.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        try
        {
            var exportedUtc = DateTime.UtcNow;
            var query = new TableQueryRequest
            {
                Search = request.Search,
                Filters = request.Filters ?? [],
                Sort = request.Sort ?? []
            };
            var result = await completeResultReader.ReadAsync(
                provider,
                definition,
                query,
                cancellationToken);
            var export = await FoundationTableExportWriter.WriteAsync(
                request.Format,
                result,
                exportedUtc,
                excelWorkbookWriter,
                artifactOptions.Value.MaxDatabaseContentBytes,
                cancellationToken);
            var fileName = FoundationTableExportWriter.CreateSafeFileName(result.TableKey, exportedUtc, export.Extension);
            var metadataJson = JsonSerializer.Serialize(new
            {
                result.TableKey,
                export.Format,
                rowCount = result.Rows.Count,
                filteredTotal = result.TotalCount,
                result.Skip,
                result.Take,
                searchCount = string.IsNullOrWhiteSpace(request.Search) ? 0 : 1,
                filterCount = query.Filters.Count,
                sortCount = query.Sort.Count,
                exportedUtc
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web));

            var artifactId = await artifactService.CreateAsync(new CreateArtifactRequest
            {
                ArtifactType = export.ArtifactType,
                StorageKind = ArtifactStorageKind.Database,
                Status = backgroundContext is null ? ArtifactStatus.Available : ArtifactStatus.Created,
                Title = $"Table export: {result.TableKey}",
                Description = $"Generic Foundation table export for {result.Title}.",
                Group = "Foundation.TableExports",
                MimeType = export.MimeType,
                FileName = fileName,
                ContentText = export.ContentText,
                ContentBytes = export.ContentBytes,
                JobId = backgroundContext?.OperationId,
                RunId = backgroundContext?.OperationId.ToString("N"),
                Producer = "FoundationTableExport",
                ProducerVersion = "v1",
                MetadataJson = metadataJson,
                RetentionCategory = "FoundationTableExports"
            }, cancellationToken);

            return TypedResults.Ok(new TableExportResponseDto(
                result.TableKey,
                export.Format,
                result.Rows.Count,
                artifactId,
                fileName,
                export.MimeType,
                $"/api/foundation/artifacts/{artifactId}/download",
                exportedUtc));
        }
        catch (InvalidOperationException exception)
        {
            return TypedResults.Problem(
                title: "Invalid table export",
                detail: exception.Message,
                statusCode: StatusCodes.Status400BadRequest);
        }
    }

    private static Task<IResult> ImportAsync(
        string tableKey,
        TableImportRequest request,
        FoundationTableImportOperationCoordinator coordinator,
        CancellationToken cancellationToken) =>
        coordinator.DispatchApplyAsync(tableKey, request, cancellationToken);

    internal static async Task<IResult> ImportCoreAsync(
        string tableKey,
        TableImportRequest request,
        ITableQueryProviderRegistry registry,
        IDataManifestRegistry manifestRegistry,
        ITableImportHandlerRegistry importRegistry,
        IArtifactService artifactService,
        IArtifactProvisionalContentService artifactProvisionalContentService,
        IArtifactPublicationService artifactPublicationService,
        IArtifactReferenceService artifactReferenceService,
        IArtifactStreamService artifactStreamService,
        IPermissionChecker permissionChecker,
        TableImportBackgroundExecutionContext? backgroundContext,
        CancellationToken cancellationToken)
    {
        await manifestRegistry.ListAsync(cancellationToken);
        if (request.SourceArtifactId == Guid.Empty)
        {
            return TypedResults.Problem(
                title: "Invalid table import",
                detail: "SourceArtifactId is required.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var provider = registry.GetProvider(tableKey);
        if (provider is null)
        {
            return TypedResults.NotFound();
        }

        var definition = await provider.GetDefinitionAsync(cancellationToken);
        if (!await HasTableAccessAsync(definition, permissionChecker, backgroundContext?.OwnerUserId, cancellationToken))
        {
            return TypedResults.Forbid();
        }

        if (!definition.CanImport)
        {
            return TypedResults.Problem(
                title: "Table import is not enabled",
                detail: $"Table '{tableKey}' is not marked as importable.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var handler = importRegistry.GetHandler(tableKey);
        if (handler is null)
        {
            return TypedResults.Problem(
                title: "Table import handler is missing",
                detail: $"No import handler is registered for table '{tableKey}'.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (string.IsNullOrWhiteSpace(request.Format))
        {
            return InvalidImportApply("Table import format is required.");
        }

        var format = FoundationTableExportWriter.NormalizeFormat(request.Format);
        var mode = request.Mode?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!handler.SupportedFormats.Contains(format, StringComparer.OrdinalIgnoreCase))
        {
            return TypedResults.Problem(
                title: "Invalid table import",
                detail: $"Table import format '{request.Format}' is not supported.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (!handler.SupportedModes.Contains(mode, StringComparer.OrdinalIgnoreCase))
        {
            return TypedResults.Problem(
                title: "Invalid table import",
                detail: $"Table import mode '{request.Mode}' is not supported.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (request.PreviewArtifactId is null || request.PreviewArtifactId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.PreviewFingerprint))
        {
            return InvalidImportApply("An accepted preview artifact and fingerprint are required; no rows were changed.");
        }

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(request.Confirm ?? string.Empty),
                Encoding.UTF8.GetBytes(handler.RequiredConfirmation)))
        {
            return InvalidImportApply("The required apply confirmation did not match; no rows were changed.");
        }

        var applyOperationId = backgroundContext?.OperationId ?? Guid.NewGuid();
        var previewClaimed = false;
        var handlerCommitted = false;
        ArtifactMetadataDto? recoveredResultArtifact = null;
        TableImportOperationPayload? backgroundPayload = null;
        if (backgroundContext is not null)
        {
            backgroundPayload = backgroundContext.Payload ??
                throw new InvalidOperationException("Durable table import payload is unavailable.");
            var availableResult = await FoundationTableImportOperationResults.FindResultArtifactAsync(
                artifactService,
                backgroundContext.OperationId,
                backgroundPayload!,
                ArtifactStatus.Available,
                cancellationToken);
            if (availableResult is not null)
            {
                return TypedResults.Ok(await FoundationTableImportOperationResults.ReadApplyArtifactAsync(
                    artifactService,
                    availableResult,
                    backgroundContext.OperationId,
                    backgroundPayload!,
                    artifactProvisionalContentService,
                    cancellationToken)
                    ?? throw new InvalidOperationException("Available table import result evidence is invalid."));
            }

            recoveredResultArtifact = await FoundationTableImportOperationResults.FindResultArtifactAsync(
                artifactService,
                backgroundContext.OperationId,
                backgroundPayload!,
                ArtifactStatus.Created,
                cancellationToken);
            if (recoveredResultArtifact is not null &&
                await FoundationTableImportOperationResults.ReadApplyArtifactAsync(
                    artifactService,
                    recoveredResultArtifact,
                    backgroundContext.OperationId,
                    backgroundPayload,
                    artifactProvisionalContentService,
                    cancellationToken) is null)
            {
                throw new InvalidOperationException("Recovered table import result evidence is invalid.");
            }
        }

        Guid? resultArtifactId = recoveredResultArtifact?.Id;
        var commitAuthorizationRequested = false;
        try
        {
            await using var preview = await artifactStreamService.OpenReadAsync(
                CreatePreviewOpenRequest(request.PreviewArtifactId.Value, request.SourceArtifactId, backgroundContext),
                cancellationToken);
            if (preview is null || !string.Equals(preview.MimeType, "application/json", StringComparison.OrdinalIgnoreCase))
            {
                return InvalidImportApply("The source or preview artifact is not available for this apply.");
            }

            var previewMetadata = await artifactService.GetAsync(request.PreviewArtifactId.Value, cancellationToken);
            if (previewMetadata is null ||
                previewMetadata.ArtifactType != ArtifactType.Json ||
                previewMetadata.Status != ArtifactStatus.Available ||
                !string.Equals(previewMetadata.Group, "Foundation.TableImportPreviews", StringComparison.Ordinal) ||
                !string.Equals(previewMetadata.MimeType, "application/json", StringComparison.OrdinalIgnoreCase) ||
                previewMetadata.ParentArtifactId != request.SourceArtifactId ||
                !string.Equals(previewMetadata.Producer, "FoundationTableImportPreview", StringComparison.Ordinal) ||
                !string.Equals(previewMetadata.ProducerVersion, "v1", StringComparison.Ordinal) ||
                !string.Equals(previewMetadata.RetentionCategory, "FoundationTableImportPreviews", StringComparison.Ordinal))
            {
                return InvalidImportApply("The source or preview artifact is not available for this apply.");
            }

            await using var source = await artifactStreamService.OpenReadAsync(
                CreateSourceOpenRequest(request.SourceArtifactId, backgroundContext),
                cancellationToken);
            if (source is null || !IsImportSourceFormatCompatible(format, source.FileName, source.MimeType))
            {
                return InvalidImportApply("The source or preview artifact is not available for this apply.");
            }

            var sourceBytes = await ReadBoundedAsync(source.Content, MaxImportSourceBytes, cancellationToken);
            var previewBytes = await ReadBoundedAsync(preview.Content, 1024 * 1024, cancellationToken);
            var sourceDigest = Convert.ToHexString(SHA256.HashData(sourceBytes)).ToLowerInvariant();
            var stored = JsonSerializer.Deserialize<StoredImportPreview>(
                previewBytes,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (stored is null ||
                !string.Equals(stored.TableKey, tableKey, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(stored.Format, format, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(stored.Mode, mode, StringComparison.OrdinalIgnoreCase) ||
                stored.SourceArtifactId != request.SourceArtifactId ||
                !string.Equals(stored.SourceDigest, sourceDigest, StringComparison.Ordinal) ||
                !string.Equals(stored.PreviewFingerprint, request.PreviewFingerprint.Trim(), StringComparison.Ordinal) ||
                stored.Rejected != 0 || stored.ConflictingDuplicates != 0 ||
                stored.Issues is null || stored.Issues.Any(issue => issue.Severity == TableImportPreviewIssueSeverity.Error))
            {
                return InvalidImportApply("The preview is not an accepted matching preview; no rows were changed.");
            }

            var importContent = format == "xlsx"
                ? FoundationTableExcelImportReader.ReadAsCsv(sourceBytes)
                : Encoding.UTF8.GetString(sourceBytes);
            var sourceInspection = FoundationTableImportOperationSourceInspector.InspectCsv(
                importContent,
                handler.SourceSchema);
            if (!sourceInspection.IsStructurallyValid)
            {
                return InvalidImportApply(
                    FoundationTableImportOperationSourceInspector.CreateStructuralDiagnostic(
                        sourceInspection,
                        handler.SourceSchema) +
                    " No rows were changed.");
            }

            var rawPreview = await handler.PreviewAsync(new TableImportPreviewHandlerRequest(
                tableKey,
                format,
                mode,
                request.SourceArtifactId,
                importContent), cancellationToken);
            var currentPreview = ValidatePreviewResult(rawPreview, tableKey, format, mode, request.SourceArtifactId);
            var orderedIssues = currentPreview.Issues
                .OrderBy(issue => issue.RowNumber)
                .ThenBy(issue => issue.Field, StringComparer.Ordinal)
                .ThenBy(issue => issue.Code, StringComparer.Ordinal)
                .ThenBy(issue => issue.Severity)
                .ThenBy(issue => issue.Message, StringComparer.Ordinal)
                .ToList();
            var currentFingerprint = ComputePreviewFingerprint(
                currentPreview,
                format,
                mode,
                sourceDigest,
                orderedIssues);
            if (!string.Equals(currentFingerprint, stored.PreviewFingerprint, StringComparison.Ordinal) ||
                currentPreview.Rejected != 0 || currentPreview.ConflictingDuplicates != 0 ||
                orderedIssues.Any(issue => issue.Severity == TableImportPreviewIssueSeverity.Error))
            {
                if (recoveredResultArtifact is not null &&
                    IsCommittedStateReconciled(currentPreview, stored) &&
                    await artifactPublicationService.PublishAsync(recoveredResultArtifact.Id, CancellationToken.None))
                {
                    handlerCommitted = true;
                    var publishedResultArtifact = await FoundationTableImportOperationResults.FindResultArtifactAsync(
                        artifactService,
                        backgroundContext!.OperationId,
                        backgroundPayload!,
                        ArtifactStatus.Available,
                        CancellationToken.None)
                        ?? throw new InvalidOperationException("Published table import result evidence is unavailable.");
                    return TypedResults.Ok(await FoundationTableImportOperationResults.ReadApplyArtifactAsync(
                        artifactService,
                        publishedResultArtifact,
                        backgroundContext.OperationId,
                        backgroundPayload!,
                        artifactProvisionalContentService,
                        CancellationToken.None)
                        ?? throw new InvalidOperationException("Recovered table import result evidence is invalid."));
                }

                return InvalidImportApply("The preview is stale or no longer accepted; no rows were changed.");
            }

            await artifactReferenceService.ClaimSourceAsync(
                new ArtifactSourceClaimRequest(
                    request.PreviewArtifactId.Value,
                    applyOperationId,
                    applyOperationId.ToString("N")),
                cancellationToken);
            previewClaimed = true;

            var importedUtc = DateTime.UtcNow;
            var acceptedPreview = new TableImportAcceptedPreview(
                currentFingerprint,
                currentPreview.RowsRead,
                currentPreview.Created,
                currentPreview.Updated,
                currentPreview.Unchanged,
                currentPreview.Rejected,
                currentPreview.ExactDuplicates,
                currentPreview.ConflictingDuplicates);
            var applied = await handler.ImportAsync(new TableImportHandlerRequest(
                tableKey,
                format,
                mode,
                request.SourceArtifactId,
                importContent,
                importedUtc,
                acceptedPreview,
                async (candidate, callbackCancellationToken) =>
                {
                    if (commitAuthorizationRequested)
                    {
                        throw new InvalidOperationException("Import handler requested commit authorization more than once.");
                    }

                    commitAuthorizationRequested = true;
                    ValidateApplyResult(candidate, tableKey, format, mode, request.SourceArtifactId, acceptedPreview);
                    if (recoveredResultArtifact is not null)
                    {
                        return;
                    }

                    var resultContent = JsonSerializer.Serialize(new
                    {
                        version = "1.0",
                        finalReconciliationVersion = "foundation-table-import-v1",
                        operationId = backgroundContext?.OperationId,
                        terminalCheckpoint = backgroundContext is null ? null : "reconciled",
                        tableKey,
                        format,
                        mode,
                        sourceArtifactId = request.SourceArtifactId,
                        sourceDigest,
                        previewArtifactId = request.PreviewArtifactId.Value,
                        previewFingerprint = currentFingerprint,
                        candidate.RowsRead,
                        candidate.Created,
                        candidate.Updated,
                        candidate.Unchanged,
                        candidate.Rejected,
                        exactDuplicates = acceptedPreview.ExactDuplicates,
                        conflictingDuplicates = acceptedPreview.ConflictingDuplicates,
                        candidate.Warnings,
                        importedUtc
                    }, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
                    resultArtifactId = await artifactService.CreateAsync(new CreateArtifactRequest
                    {
                        ArtifactType = ArtifactType.Json,
                        StorageKind = ArtifactStorageKind.Database,
                        Status = ArtifactStatus.Created,
                        Title = $"Table import result: {tableKey}",
                        Description = "Aggregate governed table import apply result.",
                        Group = "Foundation.TableImportResults",
                        MimeType = "application/json",
                        FileName = $"{FoundationTableExportWriter.CreateSafeFileName(tableKey, importedUtc, "json").Replace(".json", "-import-result.json", StringComparison.Ordinal)}",
                        ContentText = resultContent,
                        ParentArtifactId = request.PreviewArtifactId.Value,
                        JobId = backgroundContext?.OperationId,
                        Producer = "FoundationTableImportApply",
                        ProducerVersion = "v1",
                        MetadataJson = resultContent,
                        RetentionCategory = "FoundationTableImportResults"
                    }, callbackCancellationToken);
                }), cancellationToken);
            handlerCommitted = true;
            ValidateApplyResult(applied, tableKey, format, mode, request.SourceArtifactId, acceptedPreview);
            if (resultArtifactId is null)
            {
                throw new InvalidOperationException("Import handler did not obtain commit authorization.");
            }

            if (!await artifactPublicationService.PublishAsync(resultArtifactId.Value, CancellationToken.None))
            {
                throw new InvalidOperationException("Import result evidence could not be published.");
            }

            return TypedResults.Ok(new TableImportResponseDto(
                tableKey,
                format,
                mode,
                request.SourceArtifactId,
                resultArtifactId.Value,
                applied.RowsRead,
                applied.Created,
                applied.Updated,
                applied.Unchanged,
                applied.Rejected,
                applied.Warnings,
                applied.Errors,
                importedUtc));
        }
        catch (OperationCanceledException)
        {
            if (previewClaimed && !handlerCommitted && resultArtifactId is null)
            {
                await TryReleasePreviewClaimAsync(
                    artifactReferenceService,
                    request.PreviewArtifactId!.Value,
                    applyOperationId);
            }

            throw;
        }
        catch (Exception)
        {
            if (previewClaimed && !handlerCommitted && resultArtifactId is null)
            {
                await TryReleasePreviewClaimAsync(
                    artifactReferenceService,
                    request.PreviewArtifactId!.Value,
                    applyOperationId);
            }

            if (backgroundContext is not null)
            {
                throw;
            }

            return handlerCommitted
                ? InvalidImportApply("The import committed but result publication is pending; the accepted preview remains locked.")
                : InvalidImportApply("The import could not be safely applied; no available result artifact was created.");
        }
    }

    private static IResult InvalidImportPreview(string detail) =>
        TypedResults.Problem(
            title: "Invalid table import preview",
            detail: detail,
            statusCode: StatusCodes.Status400BadRequest);

    private static IResult InvalidImportTemplate(string detail) =>
        TypedResults.Problem(
            title: "Invalid table import template",
            detail: detail,
            statusCode: StatusCodes.Status400BadRequest);

    private static IResult InvalidImportApply(string detail) =>
        TypedResults.Problem(
            title: "Invalid table import apply",
            detail: detail,
            statusCode: StatusCodes.Status400BadRequest);

    private static async Task TryReleasePreviewClaimAsync(
        IArtifactReferenceService artifactReferenceService,
        Guid previewArtifactId,
        Guid operationId)
    {
        try
        {
            await artifactReferenceService.ReleaseSourceClaimAsync(
                previewArtifactId,
                operationId,
                CancellationToken.None);
        }
        catch
        {
            // A retained failure claim is safer than permitting an uncertain replay.
        }
    }

    private static bool IsCommittedStateReconciled(
        TableImportPreviewHandlerResult current,
        StoredImportPreview accepted) =>
        current.RowsRead == accepted.RowsRead &&
        current.Accepted == accepted.Accepted &&
        current.Created == 0 &&
        current.Updated == 0 &&
        current.Unchanged == accepted.Accepted &&
        current.Rejected == 0 &&
        current.ConflictingDuplicates == 0 &&
        current.Issues.All(issue => issue.Severity != TableImportPreviewIssueSeverity.Error);

    private static async Task<byte[]> ReadBoundedAsync(
        Stream content,
        int maximumLength,
        CancellationToken cancellationToken)
    {
        await using var buffer = new MemoryStream();
        var copyBuffer = new byte[81920];
        while (true)
        {
            var bytesRead = await content.ReadAsync(copyBuffer, cancellationToken);
            if (bytesRead == 0)
            {
                break;
            }

            if (buffer.Length > maximumLength - bytesRead)
            {
                throw new InvalidOperationException("Artifact content exceeds the supported boundary.");
            }

            await buffer.WriteAsync(copyBuffer.AsMemory(0, bytesRead), cancellationToken);
        }

        return buffer.ToArray();
    }

    private static string ComputePreviewFingerprint(
        TableImportPreviewHandlerResult result,
        string format,
        string mode,
        string sourceDigest,
        IReadOnlyList<TableImportPreviewIssue> orderedIssues)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            tableKey = result.TableKey.ToLowerInvariant(),
            format,
            mode,
            sourceDigest,
            result.RowsRead,
            result.Accepted,
            result.Created,
            result.Updated,
            result.Unchanged,
            result.Rejected,
            result.ExactDuplicates,
            result.ConflictingDuplicates,
            result.SemanticFingerprint,
            issues = orderedIssues
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    internal static bool IsImportSourceFormatCompatible(string format, string fileName, string mimeType)
    {
        var extension = Path.GetExtension(fileName);
        var mimeTypeUnavailable = string.IsNullOrWhiteSpace(mimeType);
        return format switch
        {
            "csv" => string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase) &&
                     (mimeTypeUnavailable ||
                      string.Equals(mimeType, "text/csv", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(mimeType, "application/csv", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(mimeType, "application/vnd.ms-excel", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(mimeType, "application/octet-stream", StringComparison.OrdinalIgnoreCase)),
            "xlsx" => string.Equals(extension, ".xlsx", StringComparison.OrdinalIgnoreCase) &&
                      (mimeTypeUnavailable ||
                       string.Equals(mimeType, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(mimeType, "application/octet-stream", StringComparison.OrdinalIgnoreCase)),
            _ => false
        };
    }

    private static TableImportPreviewHandlerResult ValidatePreviewResult(
        TableImportPreviewHandlerResult result,
        string tableKey,
        string format,
        string mode,
        Guid sourceArtifactId)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!string.Equals(result.TableKey, tableKey, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(result.Format, format, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(result.Mode, mode, StringComparison.OrdinalIgnoreCase) ||
            result.SourceArtifactId != sourceArtifactId)
        {
            throw new InvalidOperationException("Import preview handler returned a mismatched preview identity.");
        }

        var counts = new[]
        {
            result.RowsRead,
            result.Accepted,
            result.Created,
            result.Updated,
            result.Unchanged,
            result.Rejected,
            result.ExactDuplicates,
            result.ConflictingDuplicates
        };
        if (counts.Any(count => count < 0) ||
            (long)result.Accepted + result.Rejected != result.RowsRead ||
            (long)result.Created + result.Updated + result.Unchanged != result.Accepted ||
            result.ExactDuplicates > result.Unchanged ||
            result.ConflictingDuplicates > result.Rejected)
        {
            throw new InvalidOperationException("Import preview handler returned inconsistent aggregate counts.");
        }

        if (result.Issues is null || result.Issues.Count > 1000)
        {
            throw new InvalidOperationException("Import preview handler returned more than 1000 bounded issues.");
        }

        if (result.SemanticFingerprint is not null &&
            (result.SemanticFingerprint.Length != 64 ||
             !result.SemanticFingerprint.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f')))
        {
            throw new InvalidOperationException("Import preview handler returned an invalid semantic fingerprint.");
        }

        foreach (var issue in result.Issues)
        {
            if (issue is null ||
                issue.RowNumber < 0 ||
                issue.Field?.Length > 128 ||
                issue.Field?.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '_' and not '-') == true ||
                string.IsNullOrWhiteSpace(issue.Code) ||
                issue.Code.Length > 64 ||
                issue.Code.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '_' and not '-') ||
                issue.Message?.Length > 256 ||
                issue.Message?.Any(char.IsControl) == true ||
                !Enum.IsDefined(issue.Severity))
            {
                throw new InvalidOperationException("Import preview handler returned an invalid bounded issue.");
            }
        }

        return result;
    }

    private static void ValidateApplyResult(
        TableImportHandlerResult result,
        string tableKey,
        string format,
        string mode,
        Guid sourceArtifactId,
        TableImportAcceptedPreview acceptedPreview)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!string.Equals(result.TableKey, tableKey, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(result.Format, format, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(result.Mode, mode, StringComparison.OrdinalIgnoreCase) ||
            result.SourceArtifactId != sourceArtifactId ||
            result.RowsRead != acceptedPreview.RowsRead ||
            result.Created != acceptedPreview.Created ||
            result.Updated != acceptedPreview.Updated ||
            result.Unchanged != acceptedPreview.Unchanged ||
            result.Rejected != 0 ||
            result.Errors is null || result.Errors.Count != 0)
        {
            throw new InvalidOperationException("Import handler returned a result that did not reconcile with the accepted preview.");
        }

        if (result.Warnings is null || result.Warnings.Count > 100)
        {
            throw new InvalidOperationException("Import handler returned invalid bounded warning codes.");
        }

        foreach (var warning in result.Warnings)
        {
            if (string.IsNullOrWhiteSpace(warning) ||
                warning.Length > 64 ||
                warning.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '_' and not '-'))
            {
                throw new InvalidOperationException("Import handler returned invalid bounded warning codes.");
            }
        }
    }

    private static async Task<bool> HasTableAccessAsync(
        TableDefinitionDto definition,
        IPermissionChecker permissionChecker,
        Guid? ownerUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(definition.RequiredPermissionName))
        {
            return true;
        }

        return ownerUserId is null
            ? await permissionChecker.IsGrantedAsync(definition.RequiredPermissionName, cancellationToken)
            : await permissionChecker.IsGrantedAsync(ownerUserId.Value, definition.RequiredPermissionName, cancellationToken);
    }

    internal static async Task<bool> HasTableQueryAccessAsync(
        TableDefinitionDto definition,
        IPermissionChecker permissionChecker,
        Guid? ownerUserId,
        CancellationToken cancellationToken)
    {
        var providerPermissions = definition.ProviderAuthorizationPermissionNames;
        if (providerPermissions is not { Count: > 0 })
        {
            if (!await IsGrantedAsync(
                    permissionChecker,
                    ownerUserId,
                    FoundationPermissionNames.TablesQuery,
                    cancellationToken))
            {
                return false;
            }
        }
        else
        {
            var granted = false;
            foreach (var permissionName in providerPermissions)
            {
                if (await IsGrantedAsync(permissionChecker, ownerUserId, permissionName, cancellationToken))
                {
                    granted = true;
                    break;
                }
            }

            if (!granted)
            {
                return false;
            }
        }

        return await HasTableAccessAsync(definition, permissionChecker, ownerUserId, cancellationToken);
    }

    private static Task<bool> IsGrantedAsync(
        IPermissionChecker permissionChecker,
        Guid? ownerUserId,
        string permissionName,
        CancellationToken cancellationToken) =>
        ownerUserId is null
            ? permissionChecker.IsGrantedAsync(permissionName, cancellationToken)
            : permissionChecker.IsGrantedAsync(ownerUserId.Value, permissionName, cancellationToken);

    private static ArtifactOpenRequest CreateSourceOpenRequest(
        Guid sourceArtifactId,
        TableImportBackgroundExecutionContext? backgroundContext) =>
        new(
            sourceArtifactId,
            backgroundContext is null
                ? null
                : new ArtifactPickupAuthorizationContext(
                    TableImportArtifactAssociations.CreateOperationKey(
                        backgroundContext.OperationId,
                        backgroundContext.OwnerUserId,
                        sourceArtifactId)),
            MaxImportSourceBytes);

    private static ArtifactOpenRequest CreatePreviewOpenRequest(
        Guid previewArtifactId,
        Guid sourceArtifactId,
        TableImportBackgroundExecutionContext? backgroundContext) =>
        new(
            previewArtifactId,
            new ArtifactPickupAuthorizationContext(
                backgroundContext is null
                    ? TableImportArtifactAssociations.CreatePreviewKey(sourceArtifactId)
                    : TableImportArtifactAssociations.CreateOperationKey(
                        backgroundContext.OperationId,
                        backgroundContext.OwnerUserId,
                        sourceArtifactId)),
            1024 * 1024);

    private sealed record StoredImportPreview(
        string TableKey,
        string Format,
        string Mode,
        Guid SourceArtifactId,
        string SourceDigest,
        string PreviewFingerprint,
        int RowsRead,
        int Accepted,
        int Created,
        int Updated,
        int Unchanged,
        int Rejected,
        int ExactDuplicates,
        int ConflictingDuplicates,
        IReadOnlyList<TableImportPreviewIssue> Issues);
}

internal sealed record TableImportBackgroundExecutionContext(
    Guid OperationId,
    Guid OwnerUserId,
    TableImportOperationPayload? Payload,
    Guid? ProvisionalResultArtifactId = null);

internal sealed record TableExportBackgroundExecutionContext(
    Guid OperationId,
    Guid OwnerUserId);
