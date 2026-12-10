using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Cache;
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

namespace Foundation.Dotnet.Hosting.Cache;

public static class FoundationCacheWebApplicationExtensions
{
    public static IEndpointRouteBuilder MapFoundationCacheEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app
            .MapGroup("/api/foundation/cache")
            .WithTags("Foundation Cache")
            .WithDescription("Internal foundation cache endpoints. Cached content is not exposed.")
            .RequirePermission(FoundationPermissionNames.CacheView);

        group.MapGet(
                "/entries",
                async Task<Ok<PagedResult<CacheEntryMetadataDto>>> (
                    [AsParameters] CacheEntryQueryRequest request,
                    IFoundationCacheEntryQueryService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.QueryAsync(request, cancellationToken);
                    return TypedResults.Ok(result);
                })
            .WithName("FoundationCacheEntryList")
            .WithSummary("Lists internal Foundation cache entry metadata.")
            .Produces<PagedResult<CacheEntryMetadataDto>>();

        group.MapGet(
                "/entries/{id:guid}",
                async Task<Results<Ok<CacheEntryMetadataDto>, NotFound>> (
                    Guid id,
                    IFoundationCacheEntryQueryService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.GetAsync(id, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .WithName("FoundationCacheEntryGet")
            .WithSummary("Gets one internal Foundation cache entry metadata record.")
            .Produces<CacheEntryMetadataDto>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapDelete(
                "/entries/{id:guid}",
                async Task<Results<NoContent, NotFound>> (
                    Guid id,
                    [FromBody] CacheInvalidationRequest? request,
                    IFoundationCacheEntryQueryService service,
                    CancellationToken cancellationToken) =>
                {
                    var invalidated = await service.InvalidateAsync(id, request?.Reason, cancellationToken);
                    return invalidated ? TypedResults.NoContent() : TypedResults.NotFound();
                })
            .WithName("FoundationCacheEntryInvalidate")
            .WithSummary("Invalidates one internal Foundation cache entry.")
            .RequirePermission(FoundationPermissionNames.CacheManage)
            .DisallowFoundationImpersonation()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost(
                "/regions/{scope}/{region}/invalidate",
                async Task<NoContent> (
                    string scope,
                    string region,
                    IFoundationCache cache,
                    CancellationToken cancellationToken) =>
                {
                    await cache.RemoveRegionAsync(scope, region, cancellationToken);
                    return TypedResults.NoContent();
                })
            .WithName("FoundationCacheRegionInvalidate")
            .WithSummary("Invalidates all cache entries in one scope and region.")
            .RequirePermission(FoundationPermissionNames.CacheManage)
            .DisallowFoundationImpersonation()
            .Produces(StatusCodes.Status204NoContent);

        group.MapPost(
                "/regions/{scope}/{region}/versions/{version}/invalidate",
                async Task<NoContent> (
                    string scope,
                    string region,
                    string version,
                    IFoundationCache cache,
                    CancellationToken cancellationToken) =>
                {
                    await cache.RemoveVersionAsync(scope, region, version, cancellationToken);
                    return TypedResults.NoContent();
                })
            .WithName("FoundationCacheVersionInvalidate")
            .WithSummary("Invalidates all cache entries in one scope, region, and version.")
            .RequirePermission(FoundationPermissionNames.CacheManage)
            .DisallowFoundationImpersonation()
            .Produces(StatusCodes.Status204NoContent);

        group.MapPost(
                "/clear-expired",
                async Task<NoContent> (
                    IFoundationCache cache,
                    CancellationToken cancellationToken) =>
                {
                    await cache.ClearExpiredAsync(cancellationToken);
                    return TypedResults.NoContent();
                })
            .WithName("FoundationCacheClearExpired")
            .WithSummary("Marks expired SQL cache entries expired and clears expired memory entries.")
            .RequirePermission(FoundationPermissionNames.CacheManage)
            .DisallowFoundationImpersonation()
            .Produces(StatusCodes.Status204NoContent);

        group.MapGet(
                "/sample/{key}",
                async Task<IResult> (
                    string key,
                    IFoundationCache cache,
                    CancellationToken cancellationToken) =>
                {
                    var cacheKey = new FoundationCacheKey
                    {
                        Scope = "Foundation",
                        Region = "Sample",
                        Key = key,
                        Version = "v1"
                    };
                    var result = await cache.GetOrCreateAsync(
                        cacheKey,
                        _ => Task.FromResult(new SampleCacheValue(DateTime.UtcNow, Guid.NewGuid().ToString("N"))),
                        new FoundationCacheEntryOptions
                        {
                            StoreInMemory = true,
                            StoreInSql = true,
                            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
                            ValueType = typeof(SampleCacheValue).FullName
                        },
                        cancellationToken);

                    return TypedResults.Ok((object)new
                    {
                        result.Hit,
                        result.Source,
                        result.Value
                    });
                })
            .WithName("FoundationCacheSample")
            .WithSummary("Demonstrates Foundation cache hit/miss behavior for internal testing.");

        return app;
    }

    public static async Task MigrateFoundationCacheSqlAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        await dbContext.Database.MigrateAsync(cancellationToken);
    }

    private sealed record SampleCacheValue(DateTime CreatedAtUtc, string Value);
}
