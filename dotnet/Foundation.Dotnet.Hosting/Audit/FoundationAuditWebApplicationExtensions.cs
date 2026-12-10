using Foundation.Dotnet.Application.Audit;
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

namespace Foundation.Dotnet.Hosting.Audit;

public static class FoundationAuditWebApplicationExtensions
{
    public static IApplicationBuilder UseFoundationAuditLogging(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseMiddleware<FoundationHttpAuditMiddleware>();

        return app;
    }

    public static IEndpointRouteBuilder MapFoundationAuditEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app
            .MapGroup("/api/foundation/audit-logs")
            .WithTags("Foundation Audit")
            .WithDescription("Internal foundation HTTP audit log endpoints.")
            .RequirePermission(FoundationPermissionNames.AuditView);

        group.MapGet(
                "/",
                async Task<Ok<PagedResult<HttpAuditLogListItem>>> (
                    [AsParameters] HttpAuditLogFilter filter,
                    IHttpAuditLogQueryService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ListAsync(filter, cancellationToken);
                    return TypedResults.Ok(result);
                })
            .WithName("FoundationAuditLogList")
            .WithSummary("Lists internal Foundation HTTP audit logs.")
            .Produces<PagedResult<HttpAuditLogListItem>>();

        group.MapGet(
                "/{id:guid}",
                async Task<Results<Ok<HttpAuditLogDetail>, NotFound>> (
                    Guid id,
                    IHttpAuditLogQueryService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.GetAsync(id, cancellationToken);
                    return result is null
                        ? TypedResults.NotFound()
                        : TypedResults.Ok(result);
                })
            .WithName("FoundationAuditLogGet")
            .WithSummary("Gets one internal Foundation HTTP audit log.")
            .Produces<HttpAuditLogDetail>()
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    public static async Task MigrateFoundationSqlAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();

        await dbContext.Database.MigrateAsync(cancellationToken);
    }
}
