using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Hosting.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Hosting.BackgroundJobs;

public static class FoundationBackgroundJobWebApplicationExtensions
{
    public static IEndpointRouteBuilder MapFoundationBackgroundJobEndpoints(this IEndpointRouteBuilder app) =>
        app.MapFoundationBackgroundJobEndpoints(closeOnAuthenticationExpiration: false);

    public static IEndpointRouteBuilder MapFoundationBackgroundJobEndpoints(
        this IEndpointRouteBuilder app,
        bool closeOnAuthenticationExpiration)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app
            .MapGroup("/api/foundation/background-jobs")
            .WithTags("Foundation Background Jobs")
            .WithDescription("Internal foundation background job endpoints.")
            .RequirePermission(FoundationPermissionNames.JobsView)
            .DisallowFoundationImpersonation();

        group.MapGet(
                "/",
                async Task<Ok<PagedResult<BackgroundJobListItem>>> (
                    [AsParameters] BackgroundJobFilter filter,
                    IBackgroundJobQueryService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ListAsync(filter, cancellationToken);
                    return TypedResults.Ok(result);
                })
            .WithName("FoundationBackgroundJobList")
            .WithSummary("Lists internal Foundation background jobs.")
            .Produces<PagedResult<BackgroundJobListItem>>();

        group.MapGet(
                "/{id:guid}",
                async Task<Results<Ok<BackgroundJobDetail>, NotFound>> (
                    Guid id,
                    IBackgroundJobQueryService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.GetAsync(id, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .WithName("FoundationBackgroundJobGet")
            .WithSummary("Gets one internal Foundation background job.")
            .Produces<BackgroundJobDetail>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet(
                "/{id:guid}/events",
                async Task<Ok<IReadOnlyList<BackgroundJobEventItem>>> (
                    Guid id,
                    IBackgroundJobQueryService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.GetEventsAsync(id, cancellationToken);
                    return TypedResults.Ok(result);
                })
            .WithName("FoundationBackgroundJobEvents")
            .WithSummary("Lists events for one internal Foundation background job.")
            .Produces<IReadOnlyList<BackgroundJobEventItem>>();

        group.MapPost(
                "/sample-delay",
                async Task<Created<BackgroundJobEnqueueResponse>> (
                    SampleDelayJobSmokeRequest? request,
                    IBackgroundJobClient client,
                    CancellationToken cancellationToken) =>
                {
                    var payload = request?.Payload ?? new SampleDelayJobPayload();
                    var jobId = await client.EnqueueAsync(
                        SampleDelayJobHandler.JobType,
                        payload,
                        request?.Options,
                        cancellationToken);
                    var location = $"/api/foundation/background-jobs/{jobId}";

                    return TypedResults.Created(
                        location,
                        new BackgroundJobEnqueueResponse(jobId, SampleDelayJobHandler.JobType, location));
                })
            .WithName("FoundationBackgroundJobSampleDelayEnqueue")
            .WithSummary("Enqueues the internal Foundation sample delay job for development smoke testing.")
            .WithDescription("Internal/development smoke diagnostic. This does not create Portal business jobs.")
            .RequirePermission(FoundationPermissionNames.JobsCancel)
            .Produces<BackgroundJobEnqueueResponse>(StatusCodes.Status201Created);

        group.MapPost(
                "/{id:guid}/cancel",
                async Task<Results<NoContent, NotFound>> (
                    Guid id,
                    [FromBody] BackgroundJobCancelRequest? request,
                    IBackgroundJobQueryService service,
                    CancellationToken cancellationToken) =>
                {
                    var cancelled = await service.RequestCancellationAsync(
                        id,
                        request?.Reason,
                        cancellationToken);

                    return cancelled ? TypedResults.NoContent() : TypedResults.NotFound();
                })
            .WithName("FoundationBackgroundJobCancel")
            .WithSummary("Requests cooperative cancellation for one internal Foundation background job.")
            .RequirePermission(FoundationPermissionNames.JobsCancel)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        return app.MapFoundationLiveOperationStatusEndpoints(closeOnAuthenticationExpiration);
    }

    public static async Task MigrateFoundationBackgroundJobsSqlAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();

        await dbContext.Database.MigrateAsync(cancellationToken);
    }
}

public sealed class SampleDelayJobSmokeRequest
{
    public SampleDelayJobPayload? Payload { get; set; }

    public BackgroundJobEnqueueOptions? Options { get; set; }
}

public sealed record BackgroundJobEnqueueResponse(Guid Id, string JobType, string Location);
