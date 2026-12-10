using Foundation.Dotnet.Application.Notifications;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using System.Security.Claims;

namespace Foundation.Dotnet.Hosting.Notifications;

public static class FoundationNotificationWebApplicationExtensions
{
    public static IEndpointRouteBuilder MapFoundationNotificationEndpoints(this IEndpointRouteBuilder app) =>
        app.MapFoundationNotificationEndpoints(closeOnAuthenticationExpiration: false);

    public static IEndpointRouteBuilder MapFoundationNotificationEndpoints(
        this IEndpointRouteBuilder app,
        bool closeOnAuthenticationExpiration)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/foundation/notifications")
            .WithTags("Foundation Notifications")
            .WithDescription("Authenticated recipient-owned generic notification state.")
            .RequireAuthorization();

        group.MapGet(
                "",
                async Task<IResult> (
                    HttpContext httpContext,
                    IFoundationNotificationRecipientService notifications,
                    CancellationToken cancellationToken) =>
                {
                    var subject = TryGetSubjectKey(httpContext.User);
                    if (subject is null)
                    {
                        return Results.NotFound();
                    }

                    return Results.Ok(await notifications.ListAsync(subject, cancellationToken));
                })
            .WithName("FoundationNotificationList")
            .WithSummary("Lists the current authenticated recipient's active notification state.")
            .Produces<IReadOnlyList<FoundationNotificationListItem>>();

        group.MapPost(
                "/{notificationId:guid}/read",
                async Task<IResult> (
                    Guid notificationId,
                    HttpContext httpContext,
                    IFoundationNotificationRecipientService notifications,
                    CancellationToken cancellationToken) =>
                {
                    var subject = TryGetSubjectKey(httpContext.User);
                    if (subject is null ||
                        !await notifications.MarkReadAsync(subject, notificationId, cancellationToken))
                    {
                        return Results.NotFound();
                    }

                    return Results.NoContent();
                })
            .WithName("FoundationNotificationRead")
            .WithSummary("Marks one current-recipient notification as read.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost(
                "/{notificationId:guid}/dismiss",
                async Task<IResult> (
                    Guid notificationId,
                    HttpContext httpContext,
                    IFoundationNotificationRecipientService notifications,
                    CancellationToken cancellationToken) =>
                {
                    var subject = TryGetSubjectKey(httpContext.User);
                    if (subject is null ||
                        !await notifications.DismissAsync(subject, notificationId, cancellationToken))
                    {
                        return Results.NotFound();
                    }

                    return Results.NoContent();
                })
            .WithName("FoundationNotificationDismiss")
            .WithSummary("Dismisses one current-recipient notification without changing a source workflow.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet(
                "/{notificationId:guid}/destination",
                async Task<IResult> (
                    Guid notificationId,
                    HttpContext httpContext,
                    IFoundationNotificationDestinationService notifications,
                    CancellationToken cancellationToken) =>
                {
                    var subject = TryGetSubjectKey(httpContext.User);
                    if (subject is null)
                    {
                        return Results.NotFound();
                    }

                    var path = await notifications.ResolveDestinationAsync(subject, notificationId, cancellationToken);
                    return path is null
                        ? Results.NotFound()
                        : Results.Ok(new FoundationNotificationDestinationDto(path));
                })
            .WithName("FoundationNotificationDestination")
            .WithSummary("Requests one re-authorized local destination for the current recipient.")
            .Produces<FoundationNotificationDestinationDto>()
            .Produces(StatusCodes.Status404NotFound);

        app.MapHub<FoundationNotificationHub>(
                "/hubs/foundation/notifications",
                options => options.CloseOnAuthenticationExpiration = closeOnAuthenticationExpiration)
            .RequireAuthorization();

        return app;
    }

    internal static FoundationNotificationSubjectKey? TryGetSubjectKey(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(value, out var userId) && userId != Guid.Empty
            ? FoundationNotificationSubjectKeys.FromAuthenticatedUserId(userId)
            : null;
    }
}

public sealed class FoundationNotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var subjectKey = FoundationNotificationWebApplicationExtensions.TryGetSubjectKey(
            Context.User ?? new ClaimsPrincipal());
        if (subjectKey is not null)
        {
            await Groups.AddToGroupAsync(
                Context.ConnectionId,
                FoundationNotificationGroups.For(subjectKey.UserId),
                Context.ConnectionAborted);
        }

        await base.OnConnectedAsync();
    }
}

internal sealed class SignalRFoundationNotificationInvalidationPublisher(
    IHubContext<FoundationNotificationHub> hub,
    ILogger<SignalRFoundationNotificationInvalidationPublisher> logger) :
    IFoundationNotificationInvalidationPublisher
{
    public async Task PublishAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await hub.Clients
                .Group(FoundationNotificationGroups.For(recipientSubjectKey.UserId))
                .SendCoreAsync("NotificationsInvalidated", [], cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogDebug(
                exception,
                "Best-effort notification invalidation failed after recipient state was committed.");
        }
    }
}

internal static class FoundationNotificationGroups
{
    public static string For(Guid userId) => $"foundation-notifications:{userId:N}";
}
