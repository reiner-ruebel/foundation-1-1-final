using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.DataManifests;
using Foundation.Dotnet.Application.Exports;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.TableQueries;
using Foundation.Dotnet.Hosting.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Hosting.TableQueries;

internal static class FoundationTableExportOperationPolicy
{
    public const int BackgroundThresholdRows = 10_000;
    public static readonly TimeSpan WaitBudget = TimeSpan.FromSeconds(10);
}

internal sealed class AllowAllTableExportAuthorizationPolicy : ITableExportAuthorizationPolicy
{
    public Task<bool> IsAuthorizedAsync(
        string tableKey,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    public Task<bool> IsAuthorizedAsync(
        Guid ownerUserId,
        string tableKey,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(true);
}

internal sealed class FoundationTableExportOperationCoordinator(
    IServiceProvider services,
    ITableQueryProviderRegistry registry,
    IDataManifestRegistry manifestRegistry,
    FoundationTableCompleteResultReader completeResultReader,
    IArtifactService artifactService,
    IExcelWorkbookWriter excelWorkbookWriter,
    IOptions<FoundationArtifactOptions> artifactOptions,
    IPermissionChecker permissionChecker,
    ITableExportAuthorizationPolicy exportAuthorizationPolicy,
    TimeSpan? waitBudget = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly TimeSpan _waitBudget = waitBudget ?? FoundationTableExportOperationPolicy.WaitBudget;

    public async Task<IResult> DispatchAsync(
        string tableKey,
        TableExportRequest request,
        CancellationToken cancellationToken)
    {
        if (!await exportAuthorizationPolicy.IsAuthorizedAsync(tableKey, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        var jobs = services.GetService<IBackgroundJobClient>();
        var operations = services.GetService<IBackgroundOperationQueryService>();
        var currentUser = services.GetService<ICurrentUserContext>();
        var delivery = services.GetService<ITableExportDeliveryService>();
        if (jobs is null || operations is null || delivery is null ||
            currentUser?.UserId is not Guid ownerUserId || ownerUserId == Guid.Empty)
        {
            return await FoundationTableQueryWebApplicationExtensions.ExportCoreAsync(
                tableKey,
                request,
                registry,
                manifestRegistry,
                completeResultReader,
                artifactService,
                excelWorkbookWriter,
                artifactOptions,
                permissionChecker,
                null,
                cancellationToken);
        }

        var validated = await ValidateAsync(tableKey, request, cancellationToken);
        if (validated.Result is not null)
        {
            return validated.Result;
        }

        var payload = new TableExportOperationPayload
        {
            TableKey = tableKey,
            Format = FoundationTableExportWriter.NormalizeFormat(request.Format),
            Search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim(),
            Filters = request.Filters ?? [],
            Sort = request.Sort ?? [],
            OwnerUserId = ownerUserId,
            KnownRowCount = validated.KnownRowCount,
            Email = request.Email
        };
        if (!TableExportOperationPayloadValidator.IsValid(payload))
        {
            return Invalid("The table export intent exceeds the supported durable boundary.");
        }

        var operationId = Guid.NewGuid();
        await jobs.EnqueueAsync(
            TableExportOperationTypes.JobType,
            payload,
            new BackgroundJobEnqueueOptions
            {
                JobId = operationId,
                QueueName = "table-exports",
                MaxAttempts = 3,
                IdempotencyKey = CreateIdempotencyKey(operationId, payload)
            },
            cancellationToken);

        var statusUrl = $"/api/foundation/tables/export-operations/{operationId}";
        var resultUrl = $"{statusUrl}/result";
        var cancelUrl = $"{statusUrl}/cancel";
        if (payload.KnownRowCount > FoundationTableExportOperationPolicy.BackgroundThresholdRows)
        {
            return Accepted(operationId, payload, BackgroundJobStatus.Queued, statusUrl, resultUrl, cancelUrl);
        }

        var lastStatus = BackgroundJobStatus.Queued;
        using (var waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            waitCancellation.CancelAfter(_waitBudget);
            try
            {
                while (!waitCancellation.IsCancellationRequested)
                {
                    var operation = await operations.GetForOwnerAsync(
                        operationId,
                        ownerUserId.ToString(),
                        waitCancellation.Token);
                    if (operation is not null)
                    {
                        lastStatus = operation.Status;
                    }

                    if (operation?.Status == BackgroundJobStatus.Succeeded)
                    {
                        var response = await FoundationTableExportOperationResults.ReadAsync(
                            artifactService,
                            operationId,
                            payload,
                            waitCancellation.Token);
                        if (response is not null)
                        {
                            return TypedResults.Ok(response);
                        }
                    }

                    if (operation?.Status is BackgroundJobStatus.Failed or BackgroundJobStatus.Cancelled or BackgroundJobStatus.DeadLettered)
                    {
                        return Accepted(operationId, payload, operation.Status, statusUrl, resultUrl, cancelUrl);
                    }

                    await Task.Delay(TimeSpan.FromMilliseconds(100), waitCancellation.Token);
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The hard wait budget expired; the already queued operation continues.
            }
        }

        return Accepted(
            operationId,
            payload,
            lastStatus,
            statusUrl,
            resultUrl,
            cancelUrl);
    }

    private async Task<(IResult? Result, int KnownRowCount)> ValidateAsync(
        string tableKey,
        TableExportRequest request,
        CancellationToken cancellationToken)
    {
        await manifestRegistry.ListAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(tableKey) || string.IsNullOrWhiteSpace(request.Format))
        {
            return (Invalid("The table and export format are required."), 0);
        }

        var provider = registry.GetProvider(tableKey);
        if (provider is null)
        {
            return (TypedResults.NotFound(), 0);
        }

        var definition = await provider.GetDefinitionAsync(cancellationToken);
        if (!definition.CanExport ||
            definition.DirectExportMaxRows is > 0 ||
            !await permissionChecker.IsGrantedAsync(FoundationPermissionNames.TablesQuery, cancellationToken) ||
            (!string.IsNullOrWhiteSpace(definition.RequiredPermissionName) &&
             !await permissionChecker.IsGrantedAsync(definition.RequiredPermissionName, cancellationToken)))
        {
            return (TypedResults.NotFound(), 0);
        }

        var format = FoundationTableExportWriter.NormalizeFormat(request.Format);
        if (format is not ("json" or "csv" or "xlsx"))
        {
            return (Invalid("The table export format is not supported."), 0);
        }

        try
        {
            var probe = await provider.QueryAsync(new TableQueryRequest
            {
                Search = request.Search,
                Filters = request.Filters ?? [],
                Sort = request.Sort ?? [],
                Take = 1,
                CompleteResult = true
            }, cancellationToken);
            if (probe.TotalCount < 0 || probe.Rows.Count > 1)
            {
                return (Invalid("The table export count probe was invalid."), 0);
            }

            return (null, probe.TotalCount);
        }
        catch (InvalidOperationException)
        {
            return (Invalid("The table export count could not be safely established."), 0);
        }
    }

    private static string CreateIdempotencyKey(Guid operationId, TableExportOperationPayload payload)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            operationId,
            tableKey = payload.TableKey.ToLowerInvariant(),
            payload.Format,
            payload.OwnerUserId
        }, JsonOptions);
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        return $"table-export:{digest}";
    }

    private static IResult Accepted(
        Guid operationId,
        TableExportOperationPayload payload,
        BackgroundJobStatus status,
        string statusUrl,
        string resultUrl,
        string cancelUrl) =>
        TypedResults.Accepted(statusUrl, new TableExportOperationReceiptDto(
            operationId,
            status.ToString(),
            payload.KnownRowCount,
            statusUrl,
            resultUrl,
            cancelUrl));

    private static IResult Invalid(string detail) => TypedResults.Problem(
        title: "Invalid table export operation",
        detail: detail,
        statusCode: StatusCodes.Status400BadRequest);
}

internal sealed class FoundationTableExportOperationHandler(
    ITableQueryProviderRegistry registry,
    IDataManifestRegistry manifestRegistry,
    FoundationTableCompleteResultReader completeResultReader,
    IArtifactService artifactService,
    IArtifactPublicationService artifactPublication,
    IExcelWorkbookWriter excelWorkbookWriter,
    IOptions<FoundationArtifactOptions> artifactOptions,
    IPermissionChecker permissionChecker,
    ITableExportAuthorizationPolicy exportAuthorizationPolicy,
    ITableExportDeliveryService delivery)
    : IBackgroundOperationHandler<TableExportOperationPayload>
{
    private const string ResultEffect = "table-export-result";
    private const string BindingEffect = "table-export-file-manager";
    private const string BellEffect = "table-export-bell";
    private const string EmailEffect = "table-export-email";

    public Task ExecuteAsync(
        TableExportOperationPayload payload,
        IJobReporter reporter,
        CancellationToken cancellationToken) =>
        reporter is IBackgroundOperationContext operation
            ? ExecuteAsync(payload, operation, cancellationToken)
            : throw new InvalidOperationException("Table export execution requires a durable operation context.");

    public async Task ExecuteAsync(
        TableExportOperationPayload payload,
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
        catch (Exception exception)
        {
            throw new InvalidOperationException("Table export operation failed safely.", exception);
        }
    }

    private async Task ExecuteCoreAsync(
        TableExportOperationPayload payload,
        IBackgroundOperationContext operation,
        CancellationToken cancellationToken)
    {
        if (!TableExportOperationPayloadValidator.IsValid(payload) ||
            !await HasCurrentAccessAsync(payload, cancellationToken))
        {
            throw new InvalidOperationException("Table export operation is unavailable.");
        }

        var started = await operation.CheckpointAsync(new BackgroundOperationCheckpoint
        {
            Key = "validated",
            Ordinal = 10,
            State = BackgroundOperationCheckpointState.Completed,
            Message = "Export ownership and current permission validated.",
            ProgressPercent = 10,
            Current = 0,
            Total = payload.KnownRowCount
        }, cancellationToken);
        started.ThrowIfCancellationRequested();

        var reservations = await ReserveDeliveryEffectsAsync(payload, operation, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var artifact = await EnsureResultAsync(payload, operation, reservations.Result, cancellationToken);
        if (!await HasCurrentAccessAsync(payload, CancellationToken.None))
        {
            throw new InvalidOperationException("Table export operation is unavailable.");
        }
        var authoritativeResult = await FoundationTableExportOperationResults.ReadAsync(
            artifactService,
            operation.OperationId,
            payload,
            CancellationToken.None)
            ?? throw new InvalidOperationException("Published table export result is unavailable.");
        var deliveryRequest = new TableExportArtifactDeliveryRequest(
            operation.OperationId,
            payload.OwnerUserId,
            artifact.Id,
            artifact.FileName ?? throw new InvalidOperationException("Table export result file name is unavailable."),
            artifact.MimeType ?? "application/octet-stream",
            authoritativeResult.RowCount);

        await CompleteEffectAsync(
            operation,
            BindingEffect,
            reservations.Binding,
            token => delivery.BindToPrivateExportsAsync(deliveryRequest, token),
            CancellationToken.None,
            reconcileWhenCompleted: true);

        if (!await HasCurrentAccessAsync(payload, CancellationToken.None))
        {
            throw new InvalidOperationException("Table export operation is unavailable.");
        }

        var notificationReference = await CompleteEffectAsync(
            operation,
            BellEffect,
            reservations.Bell,
            async token => (await delivery.PublishBellAsync(deliveryRequest, token)).ToString("N"),
            CancellationToken.None);
        var notificationId = Guid.TryParse(notificationReference, out var parsedNotificationId)
            ? parsedNotificationId
            : throw new InvalidOperationException("Table export notification evidence is invalid.");

        if (payload.Email)
        {
            if (!await HasCurrentAccessAsync(payload, CancellationToken.None))
            {
                throw new InvalidOperationException("Table export operation is unavailable.");
            }

            await CompleteEffectAsync(
                operation,
                EmailEffect,
                reservations.Email!,
                async token => (await delivery.PublishEmailAsync(deliveryRequest, notificationId, token))?.ToString("N") ?? "unavailable",
                CancellationToken.None);
        }

        await operation.CompleteTerminalEffectAsync(
            ResultEffect,
            artifact.Id.ToString("N"),
            CancellationToken.None);

        await operation.CheckpointAsync(new BackgroundOperationCheckpoint
        {
            Key = "completed",
            Ordinal = 30,
            State = BackgroundOperationCheckpointState.Completed,
            Message = "Export operation completed.",
            ProgressPercent = 100,
            Current = authoritativeResult.RowCount,
            Total = authoritativeResult.RowCount
        }, CancellationToken.None);
    }

    private static async Task<DeliveryReservations> ReserveDeliveryEffectsAsync(
        TableExportOperationPayload payload,
        IBackgroundOperationContext operation,
        CancellationToken cancellationToken)
    {
        var result = await operation.ReserveTerminalEffectAsync(ResultEffect, cancellationToken);
        var binding = await operation.ReserveTerminalEffectAsync(BindingEffect, cancellationToken);
        var bell = await operation.ReserveTerminalEffectAsync(BellEffect, cancellationToken);
        BackgroundOperationTerminalEffectReservation? email = null;
        if (payload.Email)
        {
            email = await operation.ReserveTerminalEffectAsync(EmailEffect, cancellationToken);
        }

        return new DeliveryReservations(result, binding, bell, email);
    }

    private sealed record DeliveryReservations(
        BackgroundOperationTerminalEffectReservation Result,
        BackgroundOperationTerminalEffectReservation Binding,
        BackgroundOperationTerminalEffectReservation Bell,
        BackgroundOperationTerminalEffectReservation? Email);

    private async Task<bool> HasCurrentAccessAsync(
        TableExportOperationPayload payload,
        CancellationToken cancellationToken)
    {
        if (!await permissionChecker.IsGrantedAsync(
                payload.OwnerUserId,
                FoundationPermissionNames.TablesQuery,
                cancellationToken))
        {
            return false;
        }

        var provider = registry.GetProvider(payload.TableKey);
        if (provider is null)
        {
            return false;
        }

        var definition = await provider.GetDefinitionAsync(cancellationToken);
        return definition.CanExport &&
               definition.DirectExportMaxRows is not > 0 &&
               await exportAuthorizationPolicy.IsAuthorizedAsync(
                   payload.OwnerUserId,
                   payload.TableKey,
                   cancellationToken) &&
               (string.IsNullOrWhiteSpace(definition.RequiredPermissionName) ||
                await permissionChecker.IsGrantedAsync(
                    payload.OwnerUserId,
                    definition.RequiredPermissionName,
                    cancellationToken));
    }

    private async Task<ArtifactMetadataDto> EnsureResultAsync(
        TableExportOperationPayload payload,
        IBackgroundOperationContext operation,
        BackgroundOperationTerminalEffectReservation reservation,
        CancellationToken cancellationToken)
    {
        var existing = await FoundationTableExportOperationResults.FindAsync(
            artifactService,
            operation.OperationId,
            status: null,
            cancellationToken);
        if (reservation.IsCompleted)
        {
            return existing is { Status: ArtifactStatus.Available }
                ? existing
                : throw new InvalidOperationException("Completed table export evidence is unavailable.");
        }

        if (existing is null)
        {
            var result = await FoundationTableQueryWebApplicationExtensions.ExportCoreAsync(
                payload.TableKey,
                new TableExportRequest
                {
                    Format = payload.Format,
                    Search = payload.Search,
                    Filters = payload.Filters,
                    Sort = payload.Sort,
                    Email = payload.Email
                },
                registry,
                manifestRegistry,
                completeResultReader,
                artifactService,
                excelWorkbookWriter,
                artifactOptions,
                permissionChecker,
                new TableExportBackgroundExecutionContext(operation.OperationId, payload.OwnerUserId),
                cancellationToken);
            if (result is not IValueHttpResult { Value: TableExportResponseDto response })
            {
                throw new InvalidOperationException("Table export operation was rejected safely.");
            }

            existing = await artifactService.GetAsync(response.ArtifactId, CancellationToken.None)
                ?? throw new InvalidOperationException("Table export result evidence is unavailable.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!await HasCurrentAccessAsync(payload, CancellationToken.None))
        {
            if (existing.Status == ArtifactStatus.Created)
            {
                await artifactPublication.FailProvisionalAsync(
                    existing.Id,
                    "permission-revoked",
                    CancellationToken.None);
            }

            throw new InvalidOperationException("Table export operation is unavailable.");
        }

        if (existing.Status == ArtifactStatus.Created &&
            !await artifactPublication.PublishAsync(existing.Id, CancellationToken.None))
        {
            throw new InvalidOperationException("Table export result could not be published.");
        }

        var available = await FoundationTableExportOperationResults.FindAsync(
            artifactService,
            operation.OperationId,
            ArtifactStatus.Available,
            CancellationToken.None)
            ?? throw new InvalidOperationException("Published table export result is unavailable.");
        return available;
    }

    private static async Task<string> CompleteEffectAsync(
        IBackgroundOperationContext operation,
        string effectName,
        BackgroundOperationTerminalEffectReservation reservation,
        Func<CancellationToken, Task<string>> execute,
        CancellationToken cancellationToken,
        bool reconcileWhenCompleted = false)
    {
        if (reservation.IsCompleted)
        {
            if (reconcileWhenCompleted)
            {
                await execute(cancellationToken);
            }

            return reservation.ResultReference
                ?? throw new InvalidOperationException("Completed table export delivery evidence is unavailable.");
        }

        var reference = await execute(cancellationToken);
        var completed = await operation.CompleteTerminalEffectAsync(effectName, reference, cancellationToken);
        return completed.ResultReference ?? reference;
    }
}

internal static class FoundationTableExportOperationResults
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static async Task<ArtifactMetadataDto?> FindAsync(
        IArtifactService artifacts,
        Guid operationId,
        ArtifactStatus? status,
        CancellationToken cancellationToken)
    {
        var result = await artifacts.QueryAsync(new ArtifactQueryRequest
        {
            JobId = operationId,
            ExactProducer = "FoundationTableExport",
            Status = status,
            Take = 2
        }, cancellationToken);
        var validated = result.Items.Where(item =>
            string.Equals(item.Group, "Foundation.TableExports", StringComparison.Ordinal) &&
            string.Equals(item.ProducerVersion, "v1", StringComparison.Ordinal) &&
            string.Equals(item.RunId, operationId.ToString("N"), StringComparison.Ordinal)).ToList();
        if (validated.Count != result.Items.Count)
        {
            throw new InvalidOperationException("Invalid table export result evidence exists.");
        }

        return validated.Count switch
        {
            0 => null,
            1 => validated[0],
            _ => throw new InvalidOperationException("Duplicate table export result evidence exists.")
        };
    }

    public static async Task<TableExportResponseDto?> ReadAsync(
        IArtifactService artifacts,
        Guid operationId,
        TableExportOperationPayload payload,
        CancellationToken cancellationToken)
    {
        var artifact = await FindAsync(artifacts, operationId, ArtifactStatus.Available, cancellationToken);
        if (artifact is null || string.IsNullOrWhiteSpace(artifact.MetadataJson) ||
            string.IsNullOrWhiteSpace(artifact.FileName) || string.IsNullOrWhiteSpace(artifact.MimeType))
        {
            return null;
        }

        ExportMetadata? metadata;
        try
        {
            metadata = JsonSerializer.Deserialize<ExportMetadata>(artifact.MetadataJson, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }

        return metadata is null ||
               !string.Equals(metadata.TableKey, payload.TableKey, StringComparison.OrdinalIgnoreCase) ||
               !string.Equals(metadata.Format, payload.Format, StringComparison.OrdinalIgnoreCase) ||
               metadata.RowCount < 0 || metadata.FilteredTotal != metadata.RowCount
            ? null
            : new TableExportResponseDto(
                metadata.TableKey,
                metadata.Format,
                metadata.RowCount,
                artifact.Id,
                artifact.FileName,
                artifact.MimeType,
                $"/api/foundation/artifacts/{artifact.Id}/download",
                metadata.ExportedUtc);
    }

    private sealed class ExportMetadata
    {
        public string TableKey { get; set; } = string.Empty;
        public string Format { get; set; } = string.Empty;
        public int RowCount { get; set; }
        public int FilteredTotal { get; set; }
        public DateTime ExportedUtc { get; set; }
    }
}

internal static class FoundationTableExportOperationEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/foundation/tables/export-operations/{operationId:guid}", GetStatusAsync)
            .WithName("FoundationTableExportOperationStatus")
            .RequireAuthorization()
            .Produces<LiveOperationStatusSnapshot>()
            .Produces(StatusCodes.Status404NotFound);
        endpoints.MapGet("/api/foundation/tables/export-operations/{operationId:guid}/result", GetResultAsync)
            .WithName("FoundationTableExportOperationResult")
            .RequireAuthorization()
            .Produces<TableExportResponseDto>()
            .Produces(StatusCodes.Status404NotFound);
        endpoints.MapPost("/api/foundation/tables/export-operations/{operationId:guid}/cancel", CancelAsync)
            .WithName("FoundationTableExportOperationCancel")
            .RequireAuthorization()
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
        ITableExportAuthorizationPolicy exportAuthorizationPolicy,
        CancellationToken cancellationToken)
    {
        var authorized = await AuthorizeAsync(operationId, currentUser, operations, jobs, registry, permissions, exportAuthorizationPolicy, cancellationToken);
        return authorized is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(LiveOperationStatusSnapshot.From(authorized.Value.Operation));
    }

    private static async Task<IResult> GetResultAsync(
        Guid operationId,
        ICurrentUserContext currentUser,
        [FromServices] IBackgroundOperationQueryService operations,
        [FromServices] IBackgroundJobQueryService jobs,
        ITableQueryProviderRegistry registry,
        IPermissionChecker permissions,
        ITableExportAuthorizationPolicy exportAuthorizationPolicy,
        IArtifactService artifacts,
        CancellationToken cancellationToken)
    {
        var authorized = await AuthorizeAsync(operationId, currentUser, operations, jobs, registry, permissions, exportAuthorizationPolicy, cancellationToken);
        if (authorized is null || authorized.Value.Operation.Status != BackgroundJobStatus.Succeeded)
        {
            return TypedResults.NotFound();
        }

        var result = await FoundationTableExportOperationResults.ReadAsync(
            artifacts,
            operationId,
            authorized.Value.Payload,
            cancellationToken);
        return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
    }

    private static async Task<IResult> CancelAsync(
        Guid operationId,
        ICurrentUserContext currentUser,
        [FromServices] IBackgroundOperationQueryService operations,
        [FromServices] IBackgroundJobQueryService jobs,
        ITableQueryProviderRegistry registry,
        IPermissionChecker permissions,
        ITableExportAuthorizationPolicy exportAuthorizationPolicy,
        IArtifactService artifacts,
        CancellationToken cancellationToken)
    {
        var authorized = await AuthorizeAsync(operationId, currentUser, operations, jobs, registry, permissions, exportAuthorizationPolicy, cancellationToken);
        if (authorized is null)
        {
            return TypedResults.NotFound();
        }

        if (authorized.Value.Operation.Status is BackgroundJobStatus.Succeeded or BackgroundJobStatus.Cancelled or
            BackgroundJobStatus.Failed or BackgroundJobStatus.DeadLettered ||
            await FoundationTableExportOperationResults.FindAsync(artifacts, operationId, ArtifactStatus.Available, cancellationToken) is not null)
        {
            return TypedResults.NoContent();
        }

        return await jobs.RequestCancellationAsync(operationId, null, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.NotFound();
    }

    internal static async Task<(BackgroundOperationStatus Operation, TableExportOperationPayload Payload)?> AuthorizeAsync(
        Guid operationId,
        ICurrentUserContext currentUser,
        IBackgroundOperationQueryService operations,
        IBackgroundJobQueryService jobs,
        ITableQueryProviderRegistry registry,
        IPermissionChecker permissions,
        ITableExportAuthorizationPolicy exportAuthorizationPolicy,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid ownerUserId || ownerUserId == Guid.Empty)
        {
            return null;
        }

        var ownerKey = ownerUserId.ToString();
        var operation = await operations.GetForOwnerAsync(operationId, ownerKey, cancellationToken);
        var detail = await jobs.GetAsync(operationId, cancellationToken);
        if (!string.Equals(operation?.JobType, TableExportOperationTypes.JobType, StringComparison.Ordinal) ||
            detail is null || !string.Equals(detail.JobType, TableExportOperationTypes.JobType, StringComparison.Ordinal) ||
            !string.Equals(detail.CreatedByUserId, ownerKey, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(detail.PayloadJson))
        {
            return null;
        }

        TableExportOperationPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<TableExportOperationPayload>(detail.PayloadJson, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }

        if (!TableExportOperationPayloadValidator.IsValid(payload) || payload!.OwnerUserId != ownerUserId ||
            !await permissions.IsGrantedAsync(FoundationPermissionNames.TablesQuery, cancellationToken))
        {
            return null;
        }

        var provider = registry.GetProvider(payload.TableKey);
        if (provider is null)
        {
            return null;
        }

        var definition = await provider.GetDefinitionAsync(cancellationToken);
        if (!definition.CanExport ||
            definition.DirectExportMaxRows is > 0 ||
            !await exportAuthorizationPolicy.IsAuthorizedAsync(ownerUserId, payload.TableKey, cancellationToken) ||
            (!string.IsNullOrWhiteSpace(definition.RequiredPermissionName) &&
             !await permissions.IsGrantedAsync(definition.RequiredPermissionName, cancellationToken)))
        {
            return null;
        }

        return (operation!, payload);
    }
}
