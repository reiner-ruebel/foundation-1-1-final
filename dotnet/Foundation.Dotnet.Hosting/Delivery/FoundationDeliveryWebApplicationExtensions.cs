using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Hosting.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Foundation.Dotnet.Hosting.Delivery;

public static class FoundationDeliveryWebApplicationExtensions
{
    public static IEndpointRouteBuilder MapFoundationDeliveryEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/foundation/delivery")
            .WithTags("Foundation Delivery")
            .WithDescription("Foundation local non-production delivery outbox endpoints.")
            .RequireAuthorization();

        group.MapGet(
                "/outbox",
                async Task<IResult> (
                    IFoundationDeliveryOutboxService service,
                    CancellationToken cancellationToken) =>
                {
                    try
                    {
                        return Results.Ok(await service.ListAsync(cancellationToken));
                    }
                    catch (InvalidOperationException exception)
                    {
                        return DeliveryUnavailable(exception);
                    }
                })
            .WithName("FoundationDeliveryOutboxList")
            .RequirePermission(FoundationPermissionNames.DeliveryOutboxManage)
            .WithSummary("Lists recent local Foundation delivery outbox messages without reset URLs.")
            .Produces<IReadOnlyList<FoundationDeliveryOutboxMessageDto>>();

        group.MapGet(
                "/outbox/{messageId}",
                async Task<IResult> (
                    string messageId,
                    HttpContext httpContext,
                    IFoundationDeliveryOutboxService service,
                    CancellationToken cancellationToken) =>
                {
                    try
                    {
                        var result = await service.GetAsync(messageId, cancellationToken);
                        if (result is null)
                        {
                            return Results.NotFound();
                        }

                        SuppressAuditResponseBody(httpContext);
                        return Results.Ok(result);
                    }
                    catch (InvalidOperationException exception)
                    {
                        return DeliveryUnavailable(exception);
                    }
                })
            .WithName("FoundationDeliveryOutboxGet")
            .RequirePermission(FoundationPermissionNames.DeliveryOutboxManage)
            .WithSummary("Gets one local Foundation delivery outbox message for an authorized operator.")
            .Produces<FoundationDeliveryOutboxMessageDetailDto>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet(
                "/outbox/{messageId}/download",
                async Task<IResult> (
                    string messageId,
                    HttpContext httpContext,
                    IFoundationDeliveryOutboxService service,
                    CancellationToken cancellationToken) =>
                {
                    try
                    {
                        var result = await service.DownloadAsync(messageId, cancellationToken);
                        if (result is null)
                        {
                            return Results.NotFound();
                        }

                        SuppressAuditResponseBody(httpContext);
                        return Results.File(result.Content, result.ContentType, result.FileName);
                    }
                    catch (InvalidOperationException exception)
                    {
                        return DeliveryUnavailable(exception);
                    }
                })
            .WithName("FoundationDeliveryOutboxDownload")
            .RequirePermission(FoundationPermissionNames.DeliveryOutboxManage)
            .WithSummary("Downloads one local Foundation delivery outbox JSON message for an authorized operator.")
            .Produces(StatusCodes.Status200OK, contentType: "application/json")
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static void SuppressAuditResponseBody(HttpContext httpContext) =>
        httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;

    private static IResult DeliveryUnavailable(InvalidOperationException exception) =>
        Results.Problem(
            detail: exception.Message,
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "Foundation delivery outbox unavailable",
            type: "https://foundation.dotnet/problems/delivery-outbox-unavailable");
}
