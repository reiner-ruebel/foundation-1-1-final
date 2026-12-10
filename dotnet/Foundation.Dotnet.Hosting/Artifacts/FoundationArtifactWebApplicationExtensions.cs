using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Hosting.Identity;
using Foundation.Dotnet.Hosting.Audit;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Hosting.Artifacts;

public static class FoundationArtifactWebApplicationExtensions
{
    public static IEndpointRouteBuilder MapFoundationArtifactEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app
            .MapGroup("/api/foundation/artifacts")
            .WithTags("Foundation Artifacts")
            .WithDescription("Internal foundation artifact endpoints.")
            .RequirePermission(FoundationPermissionNames.ArtifactsView);

        group.MapGet(
                "/",
                async Task<Ok<PagedResult<ArtifactMetadataDto>>> (
                    [AsParameters] ArtifactQueryRequest request,
                    IArtifactService service,
                    [FromServices] IEnumerable<IFoundationArtifactEndpointAccessPolicy> accessPolicies,
                    CancellationToken cancellationToken) =>
                {
                    return TypedResults.Ok(await QueryVisibleAsync(
                        service,
                        request,
                        accessPolicies,
                        cancellationToken));
                })
            .WithName("FoundationArtifactList")
            .WithSummary("Lists internal Foundation artifact metadata.")
            .Produces<PagedResult<ArtifactMetadataDto>>();

        group.MapGet(
                "/{id:guid}",
                async Task<Results<Ok<ArtifactMetadataDto>, NotFound>> (
                    Guid id,
                    IArtifactService service,
                    [FromServices] IEnumerable<IFoundationArtifactEndpointAccessPolicy> accessPolicies,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.GetAsync(id, cancellationToken);
                    return result is null || !await CanReadAsync(accessPolicies, result, cancellationToken)
                        ? TypedResults.NotFound()
                        : TypedResults.Ok(result);
                })
            .WithName("FoundationArtifactGet")
            .WithSummary("Gets one internal Foundation artifact metadata record.")
            .Produces<ArtifactMetadataDto>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost(
                "/smoke/database",
                async Task<Created<ArtifactCreateResponse>> (
                    CreateArtifactRequest? request,
                    IArtifactService service,
                    CancellationToken cancellationToken) =>
                {
                    var createRequest = request ?? new CreateArtifactRequest();
                    createRequest.StorageKind = ArtifactStorageKind.Database;
                    createRequest.Group = "foundation-smoke";
                    createRequest.Producer = "FoundationSmoke";
                    createRequest.ProducerVersion = "v1";
                    createRequest.ParentArtifactId = null;
                    createRequest.RunId = null;
                    createRequest.JobId = null;
                    createRequest.AcquisitionKeyHash = null;
                    createRequest.RetentionCategory = "FoundationSmoke";

                    if (string.IsNullOrWhiteSpace(createRequest.Title))
                    {
                        createRequest.Title = "Foundation smoke artifact";
                    }

                    if (string.IsNullOrWhiteSpace(createRequest.ContentText) && createRequest.ContentBytes is null)
                    {
                        createRequest.ArtifactType = ArtifactType.Json;
                        createRequest.MimeType = "application/json";
                        createRequest.FileName = "foundation-smoke-artifact.json";
                        createRequest.ContentText = $$"""
                            {
                              "kind": "foundation-smoke",
                              "createdAtUtc": "{{DateTime.UtcNow:O}}"
                            }
                            """;
                    }

                    var artifactId = await service.CreateAsync(createRequest, cancellationToken);
                    var location = $"/api/foundation/artifacts/{artifactId}";

                    return TypedResults.Created(location, new ArtifactCreateResponse(artifactId, location));
                })
            .WithName("FoundationArtifactSmokeDatabaseCreate")
            .WithSummary("Creates a database-backed Foundation artifact for development smoke testing.")
            .WithDescription("Internal/development smoke diagnostic. This is not a public upload API.")
            .RequirePermission(FoundationPermissionNames.ArtifactsDownload)
            .Produces<ArtifactCreateResponse>(StatusCodes.Status201Created);

        group.MapGet(
                "/{id:guid}/content",
                async Task<IResult> (
                    Guid id,
                    IArtifactService service,
                    HttpContext httpContext,
                    [FromServices] IEnumerable<IFoundationArtifactEndpointAccessPolicy> accessPolicies,
                    CancellationToken cancellationToken) =>
                {
                    var metadata = await service.GetAsync(id, cancellationToken);
                    if (metadata is null || !await CanReadAsync(accessPolicies, metadata, cancellationToken))
                    {
                        return TypedResults.NotFound();
                    }

                    if (ArtifactStreamDelivery.RequiresVerifiedFile(metadata))
                    {
                        var streams = httpContext.RequestServices.GetRequiredService<IArtifactStreamService>();
                        var file = await streams.OpenReadAsync(id, cancellationToken);
                        if (file is null) return TypedResults.NotFound();
                        FoundationDownloadAudit.StreamVerifiedFile(httpContext, file);
                        return TypedResults.File(file.Content, file.MimeType, fileDownloadName: null, enableRangeProcessing: true);
                    }

                    var result = await service.GetContentAsync(id, cancellationToken);
                    if (result is null)
                    {
                        return TypedResults.NotFound();
                    }

                    if (result.ExternalUrl is not null)
                    {
                        return TypedResults.Redirect(result.ExternalUrl);
                    }

                    return result.ContentText is not null
                        ? TypedResults.Text(result.ContentText, result.MimeType ?? "text/plain")
                        : TypedResults.File(result.GetBytes(), result.MimeType ?? "application/octet-stream", enableRangeProcessing: true);
                })
            .WithName("FoundationArtifactContent")
            .WithSummary("Gets inline content for one internal Foundation artifact.")
            .RequirePermission(FoundationPermissionNames.ArtifactsDownload)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet(
                "/{id:guid}/download",
                async Task<IResult> (
                    Guid id,
                    IArtifactService service,
                    HttpContext httpContext,
                    [FromServices] IEnumerable<IFoundationArtifactEndpointAccessPolicy> accessPolicies,
                    CancellationToken cancellationToken) =>
                {
                    var metadata = await service.GetAsync(id, cancellationToken);
                    if (metadata is null || !await CanReadAsync(accessPolicies, metadata, cancellationToken))
                    {
                        return TypedResults.NotFound();
                    }

                    if (ArtifactStreamDelivery.RequiresVerifiedFile(metadata))
                    {
                        var streams = httpContext.RequestServices.GetRequiredService<IArtifactStreamService>();
                        var file = await streams.OpenReadAsync(id, cancellationToken);
                        if (file is null) return TypedResults.NotFound();
                        FoundationDownloadAudit.StreamVerifiedFile(httpContext, file);
                        return TypedResults.File(file.Content, file.MimeType, file.FileName, enableRangeProcessing: true);
                    }

                    var result = await service.GetContentAsync(id, cancellationToken);
                    if (result is null)
                    {
                        return TypedResults.NotFound();
                    }

                    if (result.ExternalUrl is not null)
                    {
                        return TypedResults.Redirect(result.ExternalUrl);
                    }

                    var fileName = string.IsNullOrWhiteSpace(result.FileName)
                        ? $"{id}.bin"
                        : result.FileName;

                    return TypedResults.File(
                        result.GetBytes(),
                        result.MimeType ?? "application/octet-stream",
                        fileName,
                        enableRangeProcessing: true);
                })
            .WithName("FoundationArtifactDownload")
            .WithSummary("Downloads one internal Foundation artifact.")
            .RequirePermission(FoundationPermissionNames.ArtifactsDownload)
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    internal static async Task<bool> CanReadAsync(
        IEnumerable<IFoundationArtifactEndpointAccessPolicy> accessPolicies,
        ArtifactMetadataDto artifact,
        CancellationToken cancellationToken)
    {
        foreach (var policy in accessPolicies)
        {
            if (!await policy.CanReadAsync(artifact, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    internal static async Task<PagedResult<ArtifactMetadataDto>> QueryVisibleAsync(
        IArtifactService service,
        ArtifactQueryRequest request,
        IEnumerable<IFoundationArtifactEndpointAccessPolicy> accessPolicies,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(request);

        const int scanPageSize = 250;
        var requestedSkip = Math.Max(0, request.Skip);
        var requestedTake = Math.Clamp(request.Take <= 0 ? 50 : request.Take, 1, scanPageSize);
        var requestedEnd = (long)requestedSkip + requestedTake;
        var visibleItems = new List<ArtifactMetadataDto>(requestedTake);
        var visibleCount = 0;
        var rawSkip = 0;
        var rawTotal = int.MaxValue;

        while (rawSkip < rawTotal)
        {
            var batch = await service.QueryAsync(
                CloneQuery(request, rawSkip, scanPageSize),
                cancellationToken);
            rawTotal = batch.TotalCount;
            if (batch.Items.Count == 0)
            {
                break;
            }

            foreach (var artifact in batch.Items)
            {
                if (!await CanReadAsync(accessPolicies, artifact, cancellationToken))
                {
                    continue;
                }

                if (visibleCount >= requestedSkip && visibleCount < requestedEnd)
                {
                    visibleItems.Add(artifact);
                }
                visibleCount++;
            }

            rawSkip += batch.Items.Count;
        }

        // The total and page position describe only authorized artifacts; a
        // rejected record never changes the caller-visible pagination model.
        return new PagedResult<ArtifactMetadataDto>(
            visibleItems,
            visibleCount,
            requestedSkip,
            requestedTake);
    }

    private static ArtifactQueryRequest CloneQuery(
        ArtifactQueryRequest source,
        int skip,
        int take) => new()
    {
        ArtifactType = source.ArtifactType,
        StorageKind = source.StorageKind,
        Status = source.Status,
        Group = source.Group,
        RunId = source.RunId,
        JobId = source.JobId,
        ParentArtifactId = source.ParentArtifactId,
        Producer = source.Producer,
        ExactProducer = source.ExactProducer,
        ExactTagsJson = source.ExactTagsJson,
        MetadataContains = source.MetadataContains,
        CreatedFromUtc = source.CreatedFromUtc,
        CreatedToUtc = source.CreatedToUtc,
        CreatedByUserName = source.CreatedByUserName,
        CorrelationId = source.CorrelationId,
        TraceId = source.TraceId,
        Search = source.Search,
        Skip = skip,
        Take = take,
        CompleteResult = false
    };

    public static async Task MigrateFoundationArtifactsSqlAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        await dbContext.Database.MigrateAsync(cancellationToken);
    }
}

public sealed record ArtifactCreateResponse(Guid Id, string Location);
