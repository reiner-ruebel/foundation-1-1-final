using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.DataManifests;
using Foundation.Dotnet.Application.Exports;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.Notifications;
using Foundation.Dotnet.Application.TableQueries;
using Foundation.Dotnet.Hosting.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Hosting.TableQueries;

public static class FoundationTableImportOperationSourceInspector
{
    public sealed record Inspection(
        int DataRows,
        int StructurallyUsableRows,
        int HeaderCount,
        int RequiredHeaderCount,
        int OptionalHeaderCount,
        int MissingRequiredHeaderCount,
        int UnexpectedHeaderCount,
        int DuplicateHeaderCount,
        int MismatchedFieldCountRows,
        bool HeaderOrderMatches)
    {
        public bool IsStructurallyValid =>
            MissingRequiredHeaderCount == 0 &&
            UnexpectedHeaderCount == 0 &&
            DuplicateHeaderCount == 0 &&
            MismatchedFieldCountRows == 0 &&
            HeaderOrderMatches;
    }

    public static int CountCsvDataRows(string csv)
        => InspectCsvRecords(csv).DataRows;

    public static Inspection InspectCsv(string csv, TableImportSourceSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ValidateSchema(schema);

        var records = InspectCsvRecords(csv);
        var required = schema.RequiredHeaders
            .Select(header => header.Trim())
            .ToArray();
        var optional = (schema.OptionalHeaders ?? [])
            .Select(header => header.Trim())
            .ToArray();
        var allowed = required.Concat(optional).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var headers = records.Headers;
        var headerSet = headers.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = required.Count(header => !headerSet.Contains(header));
        var unexpected = headers.Count(header => string.IsNullOrWhiteSpace(header) || !allowed.Contains(header));
        var duplicate = headers.Count - headerSet.Count;
        var orderMatches = schema.HeaderOrder != TableImportSourceHeaderOrder.Exact ||
            headers.SequenceEqual(required, StringComparer.OrdinalIgnoreCase);
        var headerValid = missing == 0 && unexpected == 0 && duplicate == 0 && orderMatches;
        var structurallyUsable = headerValid
            ? records.DataRows - records.MismatchedFieldCountRows
            : 0;

        return new Inspection(
            records.DataRows,
            structurallyUsable,
            headers.Count,
            required.Length,
            optional.Length,
            missing,
            unexpected,
            duplicate,
            records.MismatchedFieldCountRows,
            orderMatches);
    }

    public static string CreateStructuralDiagnostic(
        Inspection inspection,
        TableImportSourceSchema schema)
    {
        var expectedHeaders = string.Join(", ", schema.RequiredHeaders);
        var optional = inspection.OptionalHeaderCount == 0
            ? string.Empty
            : $" Up to {Counted(inspection.OptionalHeaderCount, "optional header")} are also allowed.";
        var order = inspection.HeaderOrderMatches
            ? string.Empty
            : " The required headers are not in the expected order.";
        return $"{Counted(inspection.DataRows, "data row")} read; {Counted(inspection.StructurallyUsableRows, "row")} structurally usable. " +
               $"The source has {Counted(inspection.HeaderCount, "header")}; this table requires {inspection.RequiredHeaderCount}: {expectedHeaders}." +
               optional +
               $" Missing required headers: {inspection.MissingRequiredHeaderCount}. " +
               $"Unsupported headers: {inspection.UnexpectedHeaderCount}. " +
               $"Duplicate headers: {inspection.DuplicateHeaderCount}. " +
               $"Rows with a different field count: {inspection.MismatchedFieldCountRows}." +
               order;
    }

    private static string Counted(int count, string singular) =>
        $"{count} {(count == 1 ? singular : singular + "s")}";

    private static CsvRecordInspection InspectCsvRecords(string csv)
    {
        if (string.IsNullOrEmpty(csv))
        {
            return new CsvRecordInspection([], 0, 0);
        }

        var headers = new List<string>();
        var currentHeaderField = new StringBuilder();
        var currentFieldCount = 1;
        var dataRows = 0;
        var mismatchedFieldCountRows = 0;
        var inQuotes = false;
        var hasContent = false;
        var recordStarted = false;
        var headerConsumed = false;
        for (var index = 0; index < csv.Length; index++)
        {
            var character = csv[index];
            if (character == '"')
            {
                recordStarted = true;
                if (inQuotes && index + 1 < csv.Length && csv[index + 1] == '"')
                {
                    index++;
                    if (!headerConsumed)
                    {
                        currentHeaderField.Append('"');
                    }

                    hasContent = true;
                    continue;
                }

                inQuotes = !inQuotes;
                continue;
            }

            if (!inQuotes && character == ',')
            {
                if (!headerConsumed)
                {
                    CompleteHeaderField();
                }

                currentFieldCount++;
                recordStarted = true;
                hasContent = true;
                continue;
            }

            if (!inQuotes && (character == '\r' || character == '\n'))
            {
                if (character == '\r' && index + 1 < csv.Length && csv[index + 1] == '\n')
                {
                    index++;
                }

                CompleteRecord();
                hasContent = false;
                recordStarted = false;
                continue;
            }

            recordStarted = true;
            if (!headerConsumed)
            {
                currentHeaderField.Append(character);
            }

            if (!char.IsWhiteSpace(character))
            {
                hasContent = true;
            }
        }

        if (inQuotes)
        {
            throw new InvalidOperationException("CSV source contains an unterminated quoted field.");
        }

        if (recordStarted)
        {
            CompleteRecord();
        }

        return new CsvRecordInspection(headers, dataRows, mismatchedFieldCountRows);

        void CompleteRecord()
        {
            if (!headerConsumed)
            {
                CompleteHeaderField();
                headerConsumed = true;
            }
            else if (hasContent)
            {
                dataRows++;
                if (currentFieldCount != headers.Count)
                {
                    mismatchedFieldCountRows++;
                }
            }

            currentFieldCount = 1;
        }

        void CompleteHeaderField()
        {
            var header = currentHeaderField.ToString().Trim();
            headers.Add(headers.Count == 0 ? header.TrimStart('\uFEFF') : header);
            currentHeaderField.Clear();
        }
    }

    private static void ValidateSchema(TableImportSourceSchema schema)
    {
        var required = schema.RequiredHeaders ?? throw new InvalidOperationException("Import source schema is invalid.");
        var optional = schema.OptionalHeaders ?? [];
        var combined = required.Concat(optional).ToArray();
        if (required.Count == 0 ||
            combined.Any(string.IsNullOrWhiteSpace) ||
            combined.Distinct(StringComparer.OrdinalIgnoreCase).Count() != combined.Length ||
            schema.HeaderOrder == TableImportSourceHeaderOrder.Exact && optional.Count != 0)
        {
            throw new InvalidOperationException("Import source schema is invalid.");
        }
    }

    private sealed record CsvRecordInspection(
        IReadOnlyList<string> Headers,
        int DataRows,
        int MismatchedFieldCountRows);
}

internal sealed class FoundationTableImportOperationCoordinator(
    IServiceProvider services,
    ITableQueryProviderRegistry registry,
    IDataManifestRegistry manifestRegistry,
    ITableImportHandlerRegistry importRegistry,
    IArtifactService artifactService,
    IArtifactProvisionalContentService artifactProvisionalContentService,
    IArtifactParentChildCreateService artifactParentChildCreateService,
    IArtifactPublicationService artifactPublicationService,
    IArtifactReferenceService artifactReferenceService,
    IArtifactStreamService artifactStreamService,
    IExcelWorkbookWriter excelWorkbookWriter,
    IPermissionChecker permissionChecker)
{
    internal const int BackgroundThresholdRows = 10_000;
    private const int MaxImportSourceBytes = 64 * 1024 * 1024;
    internal static readonly TimeSpan WaitBudget = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IResult> DispatchPreviewAsync(
        string tableKey,
        TableImportPreviewRequest request,
        CancellationToken cancellationToken)
    {
        var client = services.GetService<IBackgroundJobClient>();
        var operations = services.GetService<IBackgroundOperationQueryService>();
        var currentUser = services.GetService<ICurrentUserContext>();
        if (client is null || operations is null || currentUser?.UserId is not Guid ownerUserId || ownerUserId == Guid.Empty)
        {
            return await FoundationTableQueryWebApplicationExtensions.PreviewImportCoreAsync(
                tableKey,
                request,
                registry,
                manifestRegistry,
                importRegistry,
                artifactService,
                artifactParentChildCreateService,
                artifactStreamService,
                excelWorkbookWriter,
                permissionChecker,
                null,
                cancellationToken);
        }

        var validation = await ValidateDispatchAsync(tableKey, request.Format, request.Mode, null, cancellationToken);
        if (validation is not null)
        {
            return validation;
        }

        var format = FoundationTableExportWriter.NormalizeFormat(request.Format);
        var mode = request.Mode.Trim().ToLowerInvariant();
        FoundationTableImportOperationSourceInspector.Inspection sourceInspection;
        try
        {
            var handler = importRegistry.GetHandler(tableKey)!;
            sourceInspection = await InspectSourceAsync(
                request.SourceArtifactId,
                format,
                handler.SourceSchema,
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return InvalidDispatch("The import source is not available or valid for the requested format.");
        }

        if (!sourceInspection.IsStructurallyValid)
        {
            return InvalidDispatch(
                FoundationTableImportOperationSourceInspector.CreateStructuralDiagnostic(
                    sourceInspection,
                    importRegistry.GetHandler(tableKey)!.SourceSchema) +
                " No background operation was created.");
        }

        var payload = new TableImportOperationPayload
        {
            OperationType = TableImportOperationTypes.Preview,
            TableKey = tableKey,
            Format = format,
            Mode = mode,
            SourceArtifactId = request.SourceArtifactId,
            SourceRows = sourceInspection.DataRows,
            OwnerUserId = ownerUserId
        };
        return await EnqueueAndWaitAsync(client, operations, payload, ownerUserId, cancellationToken);
    }

    public async Task<IResult> DispatchApplyAsync(
        string tableKey,
        TableImportRequest request,
        CancellationToken cancellationToken)
    {
        var client = services.GetService<IBackgroundJobClient>();
        var operations = services.GetService<IBackgroundOperationQueryService>();
        var currentUser = services.GetService<ICurrentUserContext>();
        if (client is null || operations is null || currentUser?.UserId is not Guid ownerUserId || ownerUserId == Guid.Empty)
        {
            return await FoundationTableQueryWebApplicationExtensions.ImportCoreAsync(
                tableKey,
                request,
                registry,
                manifestRegistry,
                importRegistry,
                artifactService,
                artifactProvisionalContentService,
                artifactPublicationService,
                artifactReferenceService,
                artifactStreamService,
                permissionChecker,
                null,
                cancellationToken);
        }

        var validation = await ValidateDispatchAsync(tableKey, request.Format, request.Mode, request, cancellationToken);
        if (validation is not null)
        {
            return validation;
        }

        var format = FoundationTableExportWriter.NormalizeFormat(request.Format);
        var mode = request.Mode.Trim().ToLowerInvariant();
        FoundationTableImportOperationSourceInspector.Inspection sourceInspection;
        try
        {
            var handler = importRegistry.GetHandler(tableKey)!;
            sourceInspection = await InspectSourceAsync(
                request.SourceArtifactId,
                format,
                handler.SourceSchema,
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return InvalidDispatch("The import source is not available or valid for the requested format.");
        }

        if (!sourceInspection.IsStructurallyValid)
        {
            return InvalidDispatch(
                FoundationTableImportOperationSourceInspector.CreateStructuralDiagnostic(
                    sourceInspection,
                    importRegistry.GetHandler(tableKey)!.SourceSchema) +
                " No background operation was created.");
        }

        var payload = new TableImportOperationPayload
        {
            OperationType = TableImportOperationTypes.Apply,
            TableKey = tableKey,
            Format = format,
            Mode = mode,
            SourceArtifactId = request.SourceArtifactId,
            PreviewArtifactId = request.PreviewArtifactId,
            PreviewFingerprint = request.PreviewFingerprint!.Trim(),
            SourceRows = sourceInspection.DataRows,
            OwnerUserId = ownerUserId
        };
        return await EnqueueAndWaitAsync(client, operations, payload, ownerUserId, cancellationToken);
    }

    private async Task<IResult?> ValidateDispatchAsync(
        string tableKey,
        string? requestedFormat,
        string? requestedMode,
        TableImportRequest? apply,
        CancellationToken cancellationToken)
    {
        await manifestRegistry.ListAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(tableKey) || string.IsNullOrWhiteSpace(requestedFormat) ||
            string.IsNullOrWhiteSpace(requestedMode))
        {
            return InvalidDispatch("The table, format, and mode are required.");
        }

        var provider = registry.GetProvider(tableKey);
        if (provider is null)
        {
            return TypedResults.NotFound();
        }

        var definition = await provider.GetDefinitionAsync(cancellationToken);
        if (!definition.CanImport ||
            (!string.IsNullOrWhiteSpace(definition.RequiredPermissionName) &&
             !await permissionChecker.IsGrantedAsync(definition.RequiredPermissionName, cancellationToken)))
        {
            return TypedResults.NotFound();
        }

        var handler = importRegistry.GetHandler(tableKey);
        var format = FoundationTableExportWriter.NormalizeFormat(requestedFormat);
        var mode = requestedMode.Trim().ToLowerInvariant();
        if (handler is null ||
            !handler.SupportedFormats.Contains(format, StringComparer.OrdinalIgnoreCase) ||
            !handler.SupportedModes.Contains(mode, StringComparer.OrdinalIgnoreCase))
        {
            return InvalidDispatch("The requested table import format or mode is not supported.");
        }

        if (apply is not null &&
            (apply.PreviewArtifactId is null || apply.PreviewArtifactId == Guid.Empty ||
             string.IsNullOrWhiteSpace(apply.PreviewFingerprint) ||
             !CryptographicOperations.FixedTimeEquals(
                 Encoding.UTF8.GetBytes(apply.Confirm ?? string.Empty),
                 Encoding.UTF8.GetBytes(handler.RequiredConfirmation))))
        {
            return InvalidDispatch("An accepted preview and the exact apply confirmation are required.");
        }

        return null;
    }

    private async Task<IResult> EnqueueAndWaitAsync(
        IBackgroundJobClient client,
        IBackgroundOperationQueryService operations,
        TableImportOperationPayload payload,
        Guid ownerUserId,
        CancellationToken cancellationToken)
    {
        if (!TableImportOperationPayloadValidator.IsValid(payload))
        {
            return InvalidDispatch("The import source exceeds the supported durable operation bounds.");
        }

        Guid operationId;
        try
        {
            operationId = await client.EnqueueAsync(
                TableImportOperationTypes.JobType,
                payload,
                new BackgroundJobEnqueueOptions
                {
                    JobId = Guid.NewGuid(),
                    QueueName = "table-imports",
                    MaxAttempts = 3,
                    IdempotencyKey = CreateIdempotencyKey(payload)
                },
                cancellationToken);
        }
        catch (BackgroundJobIdempotencyConflictException)
        {
            return TypedResults.Problem(
                title: "Conflicting table import operation",
                detail: "The same table import source was already submitted with different operation intent.",
                statusCode: StatusCodes.Status409Conflict);
        }
        var statusUrl = $"/api/foundation/tables/import-operations/{operationId}";
        var resultUrl = $"{statusUrl}/result";

        if (payload.SourceRows <= BackgroundThresholdRows)
        {
            var deadline = DateTime.UtcNow + WaitBudget;
            while (DateTime.UtcNow < deadline)
            {
                var operation = await operations.GetForOwnerAsync(operationId, ownerUserId.ToString(), cancellationToken);
                if (operation?.Status == BackgroundJobStatus.Succeeded)
                {
                    var result = await FoundationTableImportOperationResults.ReadAsync(
                        artifactService,
                        operationId,
                        payload,
                        cancellationToken);
                    if (result is not null)
                    {
                        return TypedResults.Ok(result);
                    }
                }

                if (operation?.Status is BackgroundJobStatus.Failed or BackgroundJobStatus.Cancelled or BackgroundJobStatus.DeadLettered)
                {
                    return CreateAcceptedReceipt(operationId, payload, operation.Status, statusUrl, resultUrl);
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
            }
        }

        var current = await operations.GetForOwnerAsync(operationId, ownerUserId.ToString(), cancellationToken);
        return CreateAcceptedReceipt(
            operationId,
            payload,
            current?.Status ?? BackgroundJobStatus.Queued,
            statusUrl,
            resultUrl);
    }

    private static IResult CreateAcceptedReceipt(
        Guid operationId,
        TableImportOperationPayload payload,
        BackgroundJobStatus status,
        string statusUrl,
        string resultUrl) =>
        TypedResults.Accepted(
            statusUrl,
            new TableImportOperationReceiptDto(
                operationId,
                payload.OperationType,
                status.ToString(),
                payload.SourceRows,
                statusUrl,
                resultUrl));

    private async Task<FoundationTableImportOperationSourceInspector.Inspection> InspectSourceAsync(
        Guid sourceArtifactId,
        string format,
        TableImportSourceSchema schema,
        CancellationToken cancellationToken)
    {
        if (sourceArtifactId == Guid.Empty)
        {
            throw new InvalidOperationException("Source artifact is required.");
        }

        await using var source = await artifactStreamService.OpenReadAsync(
            new ArtifactOpenRequest(sourceArtifactId, null, MaxImportSourceBytes),
            cancellationToken);
        if (source is null || source.Length > MaxImportSourceBytes)
        {
            throw new InvalidOperationException("Source artifact is unavailable.");
        }

        if (!FoundationTableQueryWebApplicationExtensions.IsImportSourceFormatCompatible(
                format,
                source.FileName,
                source.MimeType))
        {
            throw new InvalidOperationException("Source format does not match.");
        }

        await using var buffer = new MemoryStream();
        var copyBuffer = new byte[81920];
        while (true)
        {
            var bytesRead = await source.Content.ReadAsync(copyBuffer, cancellationToken);
            if (bytesRead == 0)
            {
                break;
            }

            if (buffer.Length > MaxImportSourceBytes - bytesRead)
            {
                throw new InvalidOperationException("Source artifact exceeds the supported boundary.");
            }

            await buffer.WriteAsync(copyBuffer.AsMemory(0, bytesRead), cancellationToken);
        }

        var csv = format == "xlsx"
            ? FoundationTableExcelImportReader.ReadAsCsv(buffer.ToArray())
            : Encoding.UTF8.GetString(buffer.ToArray());
        return FoundationTableImportOperationSourceInspector.InspectCsv(csv, schema);
    }

    internal static string CreateIdempotencyKey(TableImportOperationPayload payload)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            payload.OperationType,
            tableKey = payload.TableKey.ToLowerInvariant(),
            payload.SourceArtifactId,
            payload.PreviewArtifactId,
            payload.OwnerUserId
        }, JsonOptions);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        return $"table-import:{digest}";
    }

    private static IResult InvalidDispatch(string detail) => TypedResults.Problem(
        title: "Invalid table import operation",
        detail: detail,
        statusCode: StatusCodes.Status400BadRequest);
}

internal sealed class FoundationTableImportOperationHandler(
    ITableQueryProviderRegistry registry,
    IDataManifestRegistry manifestRegistry,
    ITableImportHandlerRegistry importRegistry,
    IArtifactService artifactService,
    IArtifactProvisionalContentService artifactProvisionalContentService,
    IArtifactParentChildCreateService artifactParentChildCreateService,
    IArtifactPublicationService artifactPublicationService,
    IArtifactReferenceService artifactReferenceService,
    IArtifactStreamService artifactStreamService,
    IExcelWorkbookWriter excelWorkbookWriter,
    IPermissionChecker permissionChecker,
    IServiceProvider services)
    : IBackgroundOperationHandler<TableImportOperationPayload>
{
    private const string ResultEffect = "table-import-result";

    public Task ExecuteAsync(
        TableImportOperationPayload payload,
        IJobReporter reporter,
        CancellationToken cancellationToken) =>
        reporter is IBackgroundOperationContext operation
            ? ExecuteAsync(payload, operation, cancellationToken)
            : throw new InvalidOperationException("Table import execution requires a durable operation context.");

    public async Task ExecuteAsync(
        TableImportOperationPayload payload,
        IBackgroundOperationContext operation,
        CancellationToken cancellationToken)
    {
        try
        {
            await ExecuteCoreAsync(payload, operation, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            throw new InvalidOperationException("Table import operation failed safely.");
        }
    }

    private async Task ExecuteCoreAsync(
        TableImportOperationPayload payload,
        IBackgroundOperationContext operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (!TableImportOperationPayloadValidator.IsValid(payload))
        {
            throw new InvalidOperationException("Table import operation payload is invalid.");
        }

        if (!await permissionChecker.IsGrantedAsync(
                payload.OwnerUserId,
                FoundationPermissionNames.TablesImport,
                cancellationToken))
        {
            throw new InvalidOperationException("Table import operation is unavailable.");
        }

        var started = await operation.CheckpointAsync(new BackgroundOperationCheckpoint
        {
            Key = "validated",
            Ordinal = 10,
            State = BackgroundOperationCheckpointState.Completed,
            Message = "Import ownership and current permission validated.",
            ProgressPercent = 10,
            Current = 0,
            Total = payload.SourceRows
        }, cancellationToken);
        started.ThrowIfCancellationRequested();

        var reservation = await operation.ReserveTerminalEffectAsync(ResultEffect, cancellationToken);
        if (!reservation.IsCompleted)
        {
            var existingArtifact = await FoundationTableImportOperationResults.FindResultArtifactAsync(
                artifactService,
                operation.OperationId,
                payload,
                ArtifactStatus.Available,
                cancellationToken);
            if (existingArtifact is not null)
            {
                var existingEvidence = await FoundationTableImportOperationResults.ReadAsync(
                    artifactService,
                    operation.OperationId,
                    payload,
                    cancellationToken);
                if (existingEvidence is null)
                {
                    throw new InvalidOperationException("Table import operation result evidence is unavailable.");
                }

                await operation.CheckpointAsync(CreateReconciledCheckpoint(payload), CancellationToken.None);
                await operation.CompleteTerminalEffectAsync(
                    ResultEffect,
                    existingArtifact.Id.ToString("N"),
                    CancellationToken.None);
                await operation.CheckpointAsync(CreateReconciledCheckpoint(payload), CancellationToken.None);
                reservation = reservation with { IsCompleted = true, ResultReference = existingArtifact.Id.ToString("N") };
            }
            else if (string.Equals(payload.OperationType, TableImportOperationTypes.Apply, StringComparison.Ordinal))
            {
                var provisionalArtifact = await FoundationTableImportOperationResults.FindResultArtifactAsync(
                    artifactService,
                    operation.OperationId,
                    payload,
                    ArtifactStatus.Created,
                    cancellationToken);
                if (provisionalArtifact is not null &&
                    await FoundationTableImportOperationResults.ReadApplyArtifactAsync(
                        artifactService,
                        provisionalArtifact,
                        operation.OperationId,
                        payload,
                        artifactProvisionalContentService,
                        cancellationToken) is null)
                {
                    throw new InvalidOperationException("Table import operation result evidence is unavailable.");
                }
            }
            else if (await FoundationTableImportOperationResults.HasBoundResultEvidenceAsync(
                         artifactService,
                         operation.OperationId,
                         payload,
                         cancellationToken))
            {
                throw new InvalidOperationException("Table import operation result evidence is unavailable.");
            }
        }

        if (!reservation.IsCompleted)
        {
            var context = new TableImportBackgroundExecutionContext(
                operation.OperationId,
                payload.OwnerUserId,
                payload);
            IResult result;
            try
            {
                if (string.Equals(payload.OperationType, TableImportOperationTypes.Preview, StringComparison.Ordinal))
                {
                    result = await FoundationTableQueryWebApplicationExtensions.PreviewImportCoreAsync(
                        payload.TableKey,
                        new TableImportPreviewRequest
                        {
                            Format = payload.Format,
                            Mode = payload.Mode,
                            SourceArtifactId = payload.SourceArtifactId
                        },
                        registry,
                        manifestRegistry,
                        importRegistry,
                        artifactService,
                        artifactParentChildCreateService,
                        artifactStreamService,
                        excelWorkbookWriter,
                        permissionChecker,
                        context,
                        cancellationToken);
                }
                else
                {
                    var handler = importRegistry.GetHandler(payload.TableKey)
                        ?? throw new InvalidOperationException("Table import operation is unavailable.");
                    result = await FoundationTableQueryWebApplicationExtensions.ImportCoreAsync(
                        payload.TableKey,
                        new TableImportRequest
                        {
                            Format = payload.Format,
                            Mode = payload.Mode,
                            SourceArtifactId = payload.SourceArtifactId,
                            PreviewArtifactId = payload.PreviewArtifactId,
                            PreviewFingerprint = payload.PreviewFingerprint,
                            Confirm = handler.RequiredConfirmation
                        },
                        registry,
                        manifestRegistry,
                        importRegistry,
                        artifactService,
                        artifactProvisionalContentService,
                        artifactPublicationService,
                        artifactReferenceService,
                        artifactStreamService,
                        permissionChecker,
                        context,
                        cancellationToken);
                }
            }

            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                throw new InvalidOperationException("Table import operation failed safely.");
            }


            var artifactId = result is IValueHttpResult { Value: TableImportPreviewResponseDto preview }
                ? preview.PreviewArtifactId
                : result is IValueHttpResult { Value: TableImportResponseDto applied }
                    ? applied.ResultArtifactId
                    : throw new InvalidOperationException(CreateRejectedOperationMessage());
            if (await FoundationTableImportOperationResults.ReadAsync(
                    artifactService,
                    operation.OperationId,
                    payload,
                    CancellationToken.None) is null)
            {
                throw new InvalidOperationException("Table import operation result evidence is unavailable.");
            }

            await operation.CheckpointAsync(CreateReconciledCheckpoint(payload), CancellationToken.None);
            await operation.CompleteTerminalEffectAsync(ResultEffect, artifactId.ToString("N"), CancellationToken.None);
            await operation.CheckpointAsync(CreateReconciledCheckpoint(payload), CancellationToken.None);
        }

        await operation.CheckpointAsync(new BackgroundOperationCheckpoint
        {
            Key = "completed",
            Ordinal = 30,
            State = BackgroundOperationCheckpointState.Completed,
            Message = "Import operation completed.",
            ProgressPercent = 100,
            Current = payload.SourceRows,
            Total = payload.SourceRows
        }, CancellationToken.None);

        var notifications = services.GetService<IFoundationNotificationPublisher>();
        var completionNotification = CreateCompletionNotification(
            payload,
            operation.OperationId,
            DateTime.UtcNow);
        if (notifications is not null && completionNotification is not null)
        {
            await notifications.PublishAsync(
                completionNotification,
                CancellationToken.None);
        }
    }

    private static string CreateRejectedOperationMessage() =>
        "Table import operation was rejected safely.";

    private static BackgroundOperationCheckpoint CreateReconciledCheckpoint(TableImportOperationPayload payload) =>
        new()
        {
            Key = "reconciled",
            Ordinal = 20,
            State = BackgroundOperationCheckpointState.Completed,
            Message = "Canonical aggregate result reconciled.",
            ProgressPercent = 95,
            Current = payload.SourceRows,
            Total = payload.SourceRows
        };

    internal static FoundationNotificationPublishRequest? CreateCompletionNotification(
        TableImportOperationPayload payload,
        Guid operationId,
        DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (!string.Equals(payload.OperationType, TableImportOperationTypes.Apply, StringComparison.Ordinal))
        {
            return null;
        }

        return new FoundationNotificationPublishRequest
        {
            RecipientSubjectKey = FoundationNotificationSubjectKeys.FromAuthenticatedUserId(payload.OwnerUserId),
            Descriptor = FoundationNotificationDescriptors.TableImportCompleted,
            IdempotencyKey = FoundationNotificationIdempotencyKey.FromLogicalEventId(operationId),
            ExpiresAtUtc = utcNow.AddDays(30),
            DestinationReference = FoundationNotificationDestinationReference.FromOpaqueId(operationId)
        };
    }
}

internal static class FoundationTableImportOperationResults
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<object?> ReadAsync(
        IArtifactService artifacts,
        Guid operationId,
        TableImportOperationPayload payload,
        CancellationToken cancellationToken)
    {
        ArtifactMetadataDto? artifact;
        try
        {
            artifact = await FindResultArtifactAsync(
                artifacts,
                operationId,
                payload,
                ArtifactStatus.Available,
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        if (artifact is null)
        {
            return null;
        }

        var producer = artifact.Producer!;

        var content = await artifacts.GetContentAsync(artifact.Id, cancellationToken);
        var json = content?.ContentText ?? (content?.ContentBytes is null ? null : Encoding.UTF8.GetString(content.ContentBytes));
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        if (producer == "FoundationTableImportApply")
        {
            return await ReadApplyArtifactAsync(
                artifacts,
                artifact,
                operationId,
                payload,
                provisionalContent: null,
                cancellationToken);
        }

        StoredPreviewResult? preview;
        StoredPreviewResult? metadata;
        try
        {
            preview = JsonSerializer.Deserialize<StoredPreviewResult>(json, JsonOptions);
            metadata = JsonSerializer.Deserialize<StoredPreviewResult>(artifact.MetadataJson!, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }

        if (!IsValidPreviewEvidence(preview, metadata, operationId, payload))
        {
            return null;
        }

        IReadOnlyList<ArtifactMetadataDto> errors;
        try
        {
            errors = await QueryExactCandidatesAsync(
                artifacts,
                operationId,
                parentArtifactId: null,
                producer: "FoundationTableImportPreviewErrors",
                exactTagsJson: null,
                metadataContains: null,
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        if (errors.Count > 1 || preview!.HasErrorWorkbook != (errors.Count == 1))
        {
            return null;
        }

        var error = errors.SingleOrDefault();
        if (error is not null &&
            (error.JobId != operationId || error.ParentArtifactId != artifact.Id ||
             !string.Equals(error.Producer, "FoundationTableImportPreviewErrors", StringComparison.Ordinal) ||
             error.Status != ArtifactStatus.Available || error.ArtifactType != ArtifactType.Excel ||
             !string.Equals(error.Group, "Foundation.TableImportPreviewErrors", StringComparison.Ordinal) ||
             !string.Equals(error.ProducerVersion, "v1", StringComparison.Ordinal) ||
             !HasExpectedErrorMetadata(error.MetadataJson, operationId, payload, artifact.Id, preview!)))
        {
            return null;
        }
        var errorId = error?.Id;
        return new TableImportPreviewResponseDto(
            preview.TableKey,
            preview.Format,
            preview.Mode,
            preview.SourceArtifactId,
            preview.SourceDigest,
            artifact.Id,
            preview.PreviewFingerprint,
            preview.RowsRead,
            preview.Accepted,
            preview.Created,
            preview.Updated,
            preview.Unchanged,
            preview.Rejected,
            preview.ExactDuplicates,
            preview.ConflictingDuplicates,
            preview.Issues ?? [],
            preview.PreviewedUtc,
            errorId,
            errorId is null ? null : $"/api/foundation/artifacts/{errorId.Value}/download");
    }

    internal static async Task<ArtifactMetadataDto?> FindResultArtifactAsync(
        IArtifactService artifacts,
        Guid operationId,
        TableImportOperationPayload payload,
        ArtifactStatus status,
        CancellationToken cancellationToken)
    {
        var producer = GetResultProducer(payload);
        if (producer is null)
        {
            return null;
        }

        var matches = await QueryResultCandidatesAsync(
            artifacts,
            operationId,
            payload,
            producer,
            cancellationToken);
        if (matches.Count > 1)
        {
            throw new InvalidOperationException("Table import operation has conflicting result evidence.");
        }

        if (matches.Count == 0)
        {
            return null;
        }

        if (matches[0].Status != status)
        {
            if (string.Equals(payload.OperationType, TableImportOperationTypes.Apply, StringComparison.Ordinal) &&
                status == ArtifactStatus.Available && matches[0].Status == ArtifactStatus.Created)
            {
                return null;
            }

            throw new InvalidOperationException("Table import operation result evidence is invalid.");
        }

        return IsExpectedResultArtifact(matches[0], operationId, payload, status, producer)
            ? matches[0]
            : throw new InvalidOperationException("Table import operation result evidence is invalid.");
    }

    internal static async Task<bool> HasBoundResultEvidenceAsync(
        IArtifactService artifacts,
        Guid operationId,
        TableImportOperationPayload payload,
        CancellationToken cancellationToken)
    {
        var producer = GetResultProducer(payload);
        if (producer is null)
        {
            return false;
        }

        try
        {
            var matches = await QueryResultCandidatesAsync(
                artifacts,
                operationId,
                payload,
                producer,
                cancellationToken);
            if (matches.Count > 0)
            {
                return true;
            }

            if (string.Equals(payload.OperationType, TableImportOperationTypes.Preview, StringComparison.Ordinal))
            {
                var errors = await QueryExactCandidatesAsync(
                    artifacts,
                    operationId,
                    parentArtifactId: null,
                    producer: "FoundationTableImportPreviewErrors",
                    exactTagsJson: null,
                    metadataContains: null,
                    cancellationToken);
                return errors.Count > 0;
            }

            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static string? GetResultProducer(TableImportOperationPayload payload) =>
        string.Equals(payload.OperationType, TableImportOperationTypes.Preview, StringComparison.Ordinal)
            ? "FoundationTableImportPreview"
            : string.Equals(payload.OperationType, TableImportOperationTypes.Apply, StringComparison.Ordinal)
                ? "FoundationTableImportApply"
                : null;

    private static async Task<IReadOnlyList<ArtifactMetadataDto>> QueryResultCandidatesAsync(
        IArtifactService artifacts,
        Guid operationId,
        TableImportOperationPayload payload,
        string producer,
        CancellationToken cancellationToken)
    {
        if (string.Equals(payload.OperationType, TableImportOperationTypes.Apply, StringComparison.Ordinal))
        {
            return await QueryExactCandidatesAsync(
                artifacts,
                operationId,
                parentArtifactId: null,
                producer: producer,
                exactTagsJson: null,
                metadataContains: null,
                cancellationToken);
        }

        var tagMatches = await QueryExactCandidatesAsync(
            artifacts,
            operationId: null,
            parentArtifactId: null,
            producer: producer,
            TableImportArtifactAssociations.CreatePreviewOperationTags(operationId),
            metadataContains: null,
            cancellationToken);
        var metadataMatches = await QueryExactCandidatesAsync(
            artifacts,
            operationId: null,
            parentArtifactId: null,
            producer: producer,
            exactTagsJson: null,
            operationId.ToString("D"),
            cancellationToken);
        var matches = tagMatches.Concat(metadataMatches).DistinctBy(item => item.Id).ToList();
        if (matches.Count > 1)
        {
            throw new InvalidOperationException("Table import operation has conflicting result evidence.");
        }

        return matches;
    }

    private static async Task<IReadOnlyList<ArtifactMetadataDto>> QueryExactCandidatesAsync(
        IArtifactService artifacts,
        Guid? operationId,
        Guid? parentArtifactId,
        string producer,
        string? exactTagsJson,
        string? metadataContains,
        CancellationToken cancellationToken)
    {
        var page = await artifacts.QueryAsync(new ArtifactQueryRequest
        {
            JobId = operationId,
            ParentArtifactId = parentArtifactId,
            ExactProducer = producer,
            ExactTagsJson = exactTagsJson,
            MetadataContains = metadataContains,
            Status = null,
            Take = 2
        }, cancellationToken);
        if (page.TotalCount > page.Items.Count)
        {
            throw new InvalidOperationException("Table import operation has conflicting result evidence.");
        }

        return page.Items;
    }

    private static bool IsExpectedResultArtifact(
        ArtifactMetadataDto artifact,
        Guid operationId,
        TableImportOperationPayload payload,
        ArtifactStatus status,
        string producer)
    {
        if (artifact.Status != status || artifact.ArtifactType != ArtifactType.Json ||
            !string.Equals(artifact.Producer, producer, StringComparison.Ordinal) ||
            !string.Equals(artifact.ProducerVersion, "v1", StringComparison.Ordinal))
        {
            return false;
        }

        if (string.Equals(payload.OperationType, TableImportOperationTypes.Preview, StringComparison.Ordinal))
        {
            return artifact.ParentArtifactId == payload.SourceArtifactId &&
                   TableImportArtifactAssociations.TryParsePreviewOperationTags(
                       artifact.TagsJson,
                       out var producerOperationId) && producerOperationId == operationId &&
                   string.Equals(artifact.Group, "Foundation.TableImportPreviews", StringComparison.Ordinal) &&
                   string.Equals(artifact.RetentionCategory, "FoundationTableImportPreviews", StringComparison.Ordinal) &&
                   HasExpectedMetadata(artifact.MetadataJson, operationId, payload, null, null);
        }

        return artifact.JobId == operationId && artifact.ParentArtifactId == payload.PreviewArtifactId &&
               string.Equals(artifact.Group, "Foundation.TableImportResults", StringComparison.Ordinal) &&
               string.Equals(artifact.RetentionCategory, "FoundationTableImportResults", StringComparison.Ordinal) &&
               HasExpectedMetadata(
                   artifact.MetadataJson,
                   operationId,
                   payload,
                   payload.PreviewArtifactId,
                   payload.PreviewFingerprint);
    }

    private static bool HasExpectedMetadata(
        string? metadataJson,
        Guid operationId,
        TableImportOperationPayload payload,
        Guid? previewArtifactId,
        string? previewFingerprint)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            var root = document.RootElement;
            if (!root.TryGetProperty("operationId", out var operationValue) ||
                !operationValue.TryGetGuid(out var parsedOperationId) || parsedOperationId != operationId ||
                !root.TryGetProperty("tableKey", out var tableValue) ||
                !string.Equals(tableValue.GetString(), payload.TableKey, StringComparison.OrdinalIgnoreCase) ||
                !root.TryGetProperty("format", out var formatValue) ||
                !string.Equals(formatValue.GetString(), payload.Format, StringComparison.Ordinal) ||
                !root.TryGetProperty("mode", out var modeValue) ||
                !string.Equals(modeValue.GetString(), payload.Mode, StringComparison.Ordinal) ||
                !root.TryGetProperty("sourceArtifactId", out var sourceValue) ||
                !sourceValue.TryGetGuid(out var parsedSourceId) || parsedSourceId != payload.SourceArtifactId)
            {
                return false;
            }

            if (previewArtifactId is null)
            {
                return true;
            }

            return root.TryGetProperty("previewArtifactId", out var previewValue) &&
                   previewValue.TryGetGuid(out var parsedPreviewId) && parsedPreviewId == previewArtifactId &&
                   root.TryGetProperty("previewFingerprint", out var fingerprintValue) &&
                   string.Equals(fingerprintValue.GetString(), previewFingerprint, StringComparison.Ordinal);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal static async Task<TableImportResponseDto?> ReadApplyArtifactAsync(
        IArtifactService artifacts,
        ArtifactMetadataDto artifact,
        Guid expectedOperationId,
        TableImportOperationPayload expectedPayload,
        IArtifactProvisionalContentService? provisionalContent,
        CancellationToken cancellationToken)
    {
        var content = artifact.Status == ArtifactStatus.Created
            ? provisionalContent is null
                ? null
                : await provisionalContent.GetCreatedContentAsync(artifact.Id, cancellationToken)
            : await artifacts.GetContentAsync(artifact.Id, cancellationToken);
        var json = content?.ContentText ?? (content?.ContentBytes is null ? null : Encoding.UTF8.GetString(content.ContentBytes));
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        StoredApplyResult? stored;
        StoredApplyResult? metadata;
        try
        {
            stored = JsonSerializer.Deserialize<StoredApplyResult>(json, JsonOptions);
            metadata = JsonSerializer.Deserialize<StoredApplyResult>(artifact.MetadataJson!, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }

        if (!IsValidApplyEvidence(stored, metadata, expectedOperationId, expectedPayload))
        {
            return null;
        }

        return new TableImportResponseDto(
            stored!.TableKey,
            stored.Format,
            stored.Mode,
            stored.SourceArtifactId,
            artifact.Id,
            stored.RowsRead,
            stored.Created,
            stored.Updated,
            stored.Unchanged,
            stored.Rejected,
            stored.Warnings ?? [],
            [],
            stored.ImportedUtc);
    }

    private static bool IsValidPreviewEvidence(
        StoredPreviewResult? stored,
        StoredPreviewResult? metadata,
        Guid operationId,
        TableImportOperationPayload payload)
    {
        if (stored is null || metadata is null || stored.OperationId != operationId || metadata.OperationId != operationId ||
            !string.Equals(stored.Version, "1.0", StringComparison.Ordinal) ||
            !string.Equals(stored.FinalReconciliationVersion, "foundation-table-import-v1", StringComparison.Ordinal) ||
            !string.Equals(stored.TerminalCheckpoint, "reconciled", StringComparison.Ordinal) ||
            !MatchesPayloadIdentity(stored.TableKey, stored.Format, stored.Mode, stored.SourceArtifactId, payload) ||
            !MatchesPayloadIdentity(metadata.TableKey, metadata.Format, metadata.Mode, metadata.SourceArtifactId, payload) ||
            stored.RowsRead != payload.SourceRows || !IsLowerHexSha256(stored.SourceDigest) ||
            !IsLowerHexSha256(stored.PreviewFingerprint) ||
            stored.RowsRead < 0 || stored.Accepted < 0 || stored.Created < 0 || stored.Updated < 0 ||
            stored.Unchanged < 0 || stored.Rejected < 0 || stored.ExactDuplicates < 0 ||
            stored.ConflictingDuplicates < 0 ||
            (long)stored.Accepted + stored.Rejected != stored.RowsRead ||
            (long)stored.Created + stored.Updated + stored.Unchanged != stored.Accepted ||
            stored.ExactDuplicates > stored.Unchanged || stored.ConflictingDuplicates > stored.Rejected ||
            stored.Issues is null || stored.Issues.Count > 1000 || stored.Issues.Any(issue => !IsSafeIssue(issue)) ||
            stored.PreviewedUtc == default)
        {
            return false;
        }

        return string.Equals(metadata.Version, stored.Version, StringComparison.Ordinal) &&
               string.Equals(metadata.FinalReconciliationVersion, stored.FinalReconciliationVersion, StringComparison.Ordinal) &&
               string.Equals(metadata.TerminalCheckpoint, stored.TerminalCheckpoint, StringComparison.Ordinal) &&
               string.Equals(metadata.SourceDigest, stored.SourceDigest, StringComparison.Ordinal) &&
               string.Equals(metadata.PreviewFingerprint, stored.PreviewFingerprint, StringComparison.Ordinal) &&
               metadata.RowsRead == stored.RowsRead && metadata.Accepted == stored.Accepted &&
               metadata.Created == stored.Created && metadata.Updated == stored.Updated &&
               metadata.Unchanged == stored.Unchanged && metadata.Rejected == stored.Rejected &&
               metadata.ExactDuplicates == stored.ExactDuplicates &&
               metadata.ConflictingDuplicates == stored.ConflictingDuplicates &&
               metadata.HasErrorWorkbook == stored.HasErrorWorkbook &&
               metadata.PreviewedUtc == stored.PreviewedUtc && metadata.Issues is not null &&
               metadata.Issues.SequenceEqual(stored.Issues);
    }

    private static bool HasExpectedErrorMetadata(
        string? metadataJson,
        Guid operationId,
        TableImportOperationPayload payload,
        Guid previewArtifactId,
        StoredPreviewResult preview)
    {
        if (!HasExpectedMetadata(
                metadataJson,
                operationId,
                payload,
                previewArtifactId,
                preview.PreviewFingerprint))
        {
            return false;
        }

        try
        {
            var metadata = JsonSerializer.Deserialize<StoredPreviewErrorMetadata>(metadataJson!, JsonOptions);
            return metadata is not null &&
                   string.Equals(metadata.SourceDigest, preview.SourceDigest, StringComparison.Ordinal) &&
                   metadata.IssueCount == preview.Issues?.Count;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    private static bool IsValidApplyEvidence(
        StoredApplyResult? stored,
        StoredApplyResult? metadata,
        Guid operationId,
        TableImportOperationPayload payload)
    {
        if (stored is null || metadata is null || stored.OperationId != operationId || metadata.OperationId != operationId ||
            !MatchesPayloadIdentity(stored.TableKey, stored.Format, stored.Mode, stored.SourceArtifactId, payload) ||
            !MatchesPayloadIdentity(metadata.TableKey, metadata.Format, metadata.Mode, metadata.SourceArtifactId, payload) ||
            stored.PreviewArtifactId != payload.PreviewArtifactId || metadata.PreviewArtifactId != payload.PreviewArtifactId ||
            !string.Equals(stored.PreviewFingerprint, payload.PreviewFingerprint, StringComparison.Ordinal) ||
            !string.Equals(metadata.PreviewFingerprint, payload.PreviewFingerprint, StringComparison.Ordinal) ||
            !string.Equals(stored.Version, "1.0", StringComparison.Ordinal) ||
            !string.Equals(stored.FinalReconciliationVersion, "foundation-table-import-v1", StringComparison.Ordinal) ||
            !string.Equals(stored.TerminalCheckpoint, "reconciled", StringComparison.Ordinal) ||
            !IsLowerHexSha256(stored.SourceDigest) || stored.RowsRead != payload.SourceRows ||
            stored.RowsRead < 0 || stored.Created < 0 || stored.Updated < 0 || stored.Unchanged < 0 ||
            stored.Rejected != 0 || (long)stored.Created + stored.Updated + stored.Unchanged != stored.RowsRead ||
            stored.ExactDuplicates < 0 || stored.ExactDuplicates > stored.Unchanged ||
            stored.ConflictingDuplicates != 0 || stored.Warnings is null || stored.Warnings.Count > 100 ||
            stored.Warnings.Any(warning => !IsSafeCode(warning)) || stored.ImportedUtc == default)
        {
            return false;
        }

        return string.Equals(metadata.Version, stored.Version, StringComparison.Ordinal) &&
               string.Equals(metadata.FinalReconciliationVersion, stored.FinalReconciliationVersion, StringComparison.Ordinal) &&
               string.Equals(metadata.TerminalCheckpoint, stored.TerminalCheckpoint, StringComparison.Ordinal) &&
               string.Equals(metadata.SourceDigest, stored.SourceDigest, StringComparison.Ordinal) &&
               metadata.RowsRead == stored.RowsRead && metadata.Created == stored.Created &&
               metadata.Updated == stored.Updated && metadata.Unchanged == stored.Unchanged &&
               metadata.Rejected == stored.Rejected && metadata.ExactDuplicates == stored.ExactDuplicates &&
               metadata.ConflictingDuplicates == stored.ConflictingDuplicates &&
               metadata.ImportedUtc == stored.ImportedUtc && metadata.Warnings is not null &&
               metadata.Warnings.SequenceEqual(stored.Warnings, StringComparer.Ordinal);
    }

    private static bool IsSafeIssue(TableImportPreviewIssue? issue) =>
        issue is not null && issue.RowNumber >= 0 && issue.Field?.Length <= 128 &&
        (issue.Field is null || issue.Field.All(IsSafeCodeCharacter)) && IsSafeCode(issue.Code) &&
        (issue.Message is null || issue.Message.Length <= 256) &&
        (issue.Message is null || issue.Message.All(character => !char.IsControl(character))) &&
        Enum.IsDefined(issue.Severity);

    private static bool IsSafeCode(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 64 && value.All(IsSafeCodeCharacter);

    private static bool IsSafeCodeCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-';

    private static bool IsLowerHexSha256(string? value) =>
        value is { Length: 64 } && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool MatchesPayloadIdentity(
        string tableKey,
        string format,
        string mode,
        Guid sourceArtifactId,
        TableImportOperationPayload payload) =>
        string.Equals(tableKey, payload.TableKey, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(format, payload.Format, StringComparison.Ordinal) &&
        string.Equals(mode, payload.Mode, StringComparison.Ordinal) &&
        sourceArtifactId == payload.SourceArtifactId;

    private sealed class StoredApplyResult
    {
        public string Version { get; set; } = string.Empty;
        public string FinalReconciliationVersion { get; set; } = string.Empty;
        public Guid? OperationId { get; set; }
        public string? TerminalCheckpoint { get; set; }
        public string TableKey { get; set; } = string.Empty;
        public string Format { get; set; } = string.Empty;
        public string Mode { get; set; } = string.Empty;
        public Guid SourceArtifactId { get; set; }
        public string SourceDigest { get; set; } = string.Empty;
        public Guid PreviewArtifactId { get; set; }
        public string PreviewFingerprint { get; set; } = string.Empty;
        public int RowsRead { get; set; }
        public int Created { get; set; }
        public int Updated { get; set; }
        public int Unchanged { get; set; }
        public int Rejected { get; set; }
        public int ExactDuplicates { get; set; }
        public int ConflictingDuplicates { get; set; }
        public IReadOnlyList<string>? Warnings { get; set; }
        public DateTime ImportedUtc { get; set; }
    }

    private sealed class StoredPreviewResult
    {
        public string Version { get; set; } = string.Empty;
        public string FinalReconciliationVersion { get; set; } = string.Empty;
        public Guid? OperationId { get; set; }
        public string? TerminalCheckpoint { get; set; }
        public string TableKey { get; set; } = string.Empty;
        public string Format { get; set; } = string.Empty;
        public string Mode { get; set; } = string.Empty;
        public Guid SourceArtifactId { get; set; }
        public string SourceDigest { get; set; } = string.Empty;
        public string PreviewFingerprint { get; set; } = string.Empty;
        public int RowsRead { get; set; }
        public int Accepted { get; set; }
        public int Created { get; set; }
        public int Updated { get; set; }
        public int Unchanged { get; set; }
        public int Rejected { get; set; }
        public int ExactDuplicates { get; set; }
        public int ConflictingDuplicates { get; set; }
        public IReadOnlyList<TableImportPreviewIssue>? Issues { get; set; }
        public bool HasErrorWorkbook { get; set; }
        public DateTime PreviewedUtc { get; set; }
    }

    private sealed class StoredPreviewErrorMetadata
    {
        public string SourceDigest { get; set; } = string.Empty;
        public int IssueCount { get; set; }
    }
}

internal static class FoundationTableImportOperationEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/foundation/tables/import-operations/{operationId:guid}", GetStatusAsync)
            .WithName("FoundationTableImportOperationStatus")
            .WithSummary("Gets the owner-scoped durable table import operation status.")
            .RequireAuthorization()
            .DisallowFoundationImpersonation()
            .Produces<LiveOperationStatusSnapshot>()
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapGet("/api/foundation/tables/import-operations/{operationId:guid}/result", GetResultAsync)
            .WithName("FoundationTableImportOperationResult")
            .WithSummary("Gets the owner-scoped durable table import result.")
            .RequireAuthorization()
            .DisallowFoundationImpersonation()
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        endpoints.MapPost("/api/foundation/tables/import-operations/{operationId:guid}/cancel", CancelAsync)
            .WithName("FoundationTableImportOperationCancel")
            .WithSummary("Requests owner-scoped cancellation of a durable table import operation.")
            .RequireAuthorization()
            .DisallowFoundationImpersonation()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> GetStatusAsync(
        Guid operationId,
        ICurrentUserContext currentUser,
        [FromServices] IBackgroundOperationQueryService operations,
        [FromServices] IBackgroundJobQueryService jobs,
        ITableQueryProviderRegistry registry,
        IPermissionChecker permissions,
        CancellationToken cancellationToken)
    {
        var authorized = await AuthorizeAsync(
            operationId,
            currentUser,
            operations,
            jobs,
            registry,
            permissions,
            cancellationToken);
        return authorized is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(LiveOperationStatusSnapshot.From(authorized.Value.Operation));
    }

    internal static async Task<IResult> GetResultAsync(
        Guid operationId,
        ICurrentUserContext currentUser,
        [FromServices] IBackgroundOperationQueryService operations,
        [FromServices] IBackgroundJobQueryService jobs,
        ITableQueryProviderRegistry registry,
        IPermissionChecker permissions,
        IArtifactService artifacts,
        CancellationToken cancellationToken)
    {
        var authorized = await AuthorizeAsync(
            operationId,
            currentUser,
            operations,
            jobs,
            registry,
            permissions,
            cancellationToken);
        if (authorized is null || authorized.Value.Operation.Status != BackgroundJobStatus.Succeeded)
        {
            return TypedResults.NotFound();
        }

        var result = await FoundationTableImportOperationResults.ReadAsync(
            artifacts,
            operationId,
            authorized.Value.Payload,
            cancellationToken);
        return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
    }

    internal static async Task<IResult> CancelAsync(
        Guid operationId,
        ICurrentUserContext currentUser,
        [FromServices] IBackgroundOperationQueryService operations,
        [FromServices] IBackgroundJobQueryService jobs,
        ITableQueryProviderRegistry registry,
        IPermissionChecker permissions,
        IArtifactService artifacts,
        CancellationToken cancellationToken)
    {
        var authorized = await AuthorizeAsync(
            operationId,
            currentUser,
            operations,
            jobs,
            registry,
            permissions,
            cancellationToken);
        if (authorized is null)
        {
            return TypedResults.NotFound();
        }

        if (authorized.Value.Operation.Status is BackgroundJobStatus.Succeeded or BackgroundJobStatus.Cancelled or
            BackgroundJobStatus.Failed or BackgroundJobStatus.DeadLettered)
        {
            return TypedResults.NoContent();
        }

        var result = await FoundationTableImportOperationResults.ReadAsync(
                artifacts,
                operationId,
                authorized.Value.Payload,
                cancellationToken);
        if (result is not null)
        {
            return TypedResults.NoContent();
        }

        if (await FoundationTableImportOperationResults.HasBoundResultEvidenceAsync(
                artifacts,
                operationId,
                authorized.Value.Payload,
                cancellationToken))
        {
            return TypedResults.NotFound();
        }

        return await jobs.RequestCancellationAsync(operationId, null, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    internal static async Task<(BackgroundOperationStatus Operation, TableImportOperationPayload Payload)?> AuthorizeAsync(
        Guid operationId,
        ICurrentUserContext currentUser,
        IBackgroundOperationQueryService operations,
        IBackgroundJobQueryService jobs,
        ITableQueryProviderRegistry registry,
        IPermissionChecker permissions,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid ownerUserId || ownerUserId == Guid.Empty)
        {
            return null;
        }

        var ownerKey = ownerUserId.ToString();
        var operation = await operations.GetForOwnerAsync(operationId, ownerKey, cancellationToken);
        if (!string.Equals(operation?.JobType, TableImportOperationTypes.JobType, StringComparison.Ordinal))
        {
            return null;
        }

        var detail = await jobs.GetAsync(operationId, cancellationToken);
        if (detail is null || !string.Equals(detail.CreatedByUserId, ownerKey, StringComparison.Ordinal) ||
            !string.Equals(detail.JobType, TableImportOperationTypes.JobType, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(detail.PayloadJson))
        {
            return null;
        }

        TableImportOperationPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<TableImportOperationPayload>(detail.PayloadJson, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }

        if (!TableImportOperationPayloadValidator.IsValid(payload) || payload!.OwnerUserId != ownerUserId ||
            !await permissions.IsGrantedAsync(FoundationPermissionNames.TablesImport, cancellationToken))
        {
            return null;
        }

        var provider = registry.GetProvider(payload.TableKey);
        if (provider is null)
        {
            return null;
        }

        var definition = await provider.GetDefinitionAsync(cancellationToken);
        if (!definition.CanImport ||
            (!string.IsNullOrWhiteSpace(definition.RequiredPermissionName) &&
             !await permissions.IsGrantedAsync(definition.RequiredPermissionName, cancellationToken)))
        {
            return null;
        }

        return (operation!, payload);
    }
}
