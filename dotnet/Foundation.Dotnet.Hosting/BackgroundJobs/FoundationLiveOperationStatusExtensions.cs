using System.Collections.Concurrent;
using System.Security.Claims;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.BackgroundJobs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Hosting.BackgroundJobs;

/// <summary>
/// The application-owned decision that permits a correctly authenticated owner
/// to see a particular generic operation. The default implementation denies;
/// a consuming application must intentionally replace it before any operation
/// status is exposed.
/// </summary>
public interface ILiveOperationStatusAuthorization
{
    Task<bool> IsAuthorizedAsync(
        ClaimsPrincipal principal,
        LiveOperationStatusSnapshot operation,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Shared access path used by both the HTTP fallback and SignalR hub. It
/// establishes owner scope before the host authorization seam, every time a
/// snapshot is requested.
/// </summary>
public interface ILiveOperationStatusAccessService
{
    Task<LiveOperationStatusSnapshot?> GetAuthorizedSnapshotAsync(
        ClaimsPrincipal principal,
        Guid operationId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The only transport emission is a payload-free invalidation. Clients must
/// fetch the canonical persisted snapshot after a subscription, reconnect,
/// notification, gap, or callback failure.
/// </summary>
public interface ILiveOperationStatusSignalSender
{
    Task SendInvalidationAsync(Guid operationId, CancellationToken cancellationToken = default);
}

public static class FoundationLiveOperationStatusServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationLiveOperationStatus(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSignalR();
        services.TryAddSingleton<ILiveOperationStatusClock, SystemLiveOperationStatusClock>();
        services.TryAddScoped<ILiveOperationStatusSnapshotQueryService, BackgroundOperationLiveStatusSnapshotQueryService>();
        services.TryAddScoped<ILiveOperationStatusAuthorization, DenyLiveOperationStatusAuthorization>();
        services.TryAddScoped<ILiveOperationStatusAccessService, LiveOperationStatusAccessService>();
        services.TryAddSingleton<ILiveOperationStatusSignalSender, SignalRLiveOperationStatusSignalSender>();
        services.TryAddSingleton<ILiveOperationStatusPublisher, LiveOperationStatusPublisher>();

        return services;
    }
}

public static class FoundationLiveOperationStatusWebApplicationExtensions
{
    public static IEndpointRouteBuilder MapFoundationLiveOperationStatusEndpoints(this IEndpointRouteBuilder app) =>
        app.MapFoundationLiveOperationStatusEndpoints(closeOnAuthenticationExpiration: false);

    internal static IEndpointRouteBuilder MapFoundationLiveOperationStatusEndpoints(
        this IEndpointRouteBuilder app,
        bool closeOnAuthenticationExpiration)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app
            .MapGroup("/api/foundation/live-operation-status")
            .WithTags("Foundation Live Operation Status")
            .WithDescription("Generic owner-scoped operation-status snapshots.")
            .RequireAuthorization();

        group.MapGet(
                "/{operationId:guid}",
                async Task<Results<Ok<LiveOperationStatusSnapshot>, NotFound>> (
                    Guid operationId,
                    ClaimsPrincipal principal,
                    ILiveOperationStatusAccessService access,
                    CancellationToken cancellationToken) =>
                {
                    var snapshot = await access.GetAuthorizedSnapshotAsync(principal, operationId, cancellationToken);
                    return snapshot is null ? TypedResults.NotFound() : TypedResults.Ok(snapshot);
                })
            .WithName("FoundationLiveOperationStatusGet")
            .WithSummary("Gets one authorized persisted operation snapshot.")
            .Produces<LiveOperationStatusSnapshot>()
            .Produces(StatusCodes.Status404NotFound);

        app.MapHub<FoundationLiveOperationStatusHub>(
                "/hubs/foundation/live-operation-status",
                options => options.CloseOnAuthenticationExpiration = closeOnAuthenticationExpiration)
            .RequireAuthorization();

        return app;
    }
}

public sealed class FoundationLiveOperationStatusHub(
    ILiveOperationStatusAccessService access) : Hub
{
    /// <summary>
    /// Authorizes one operation, then adds this connection to a server-derived
    /// group. The returned snapshot is the durable reconciliation point.
    /// </summary>
    public async Task<LiveOperationStatusSnapshot?> SubscribeOperation(Guid operationId)
    {
        var snapshot = await access.GetAuthorizedSnapshotAsync(
            Context.User ?? new ClaimsPrincipal(),
            operationId,
            Context.ConnectionAborted);
        if (snapshot is null)
        {
            return null;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, LiveOperationStatusGroups.For(operationId), Context.ConnectionAborted);
        return snapshot;
    }

    /// <summary>
    /// Reauthorizes every retrieval. Reconnecting SignalR clients receive no
    /// implicit membership and must call <see cref="SubscribeOperation"/>.
    /// </summary>
    public Task<LiveOperationStatusSnapshot?> GetSnapshot(Guid operationId) =>
        access.GetAuthorizedSnapshotAsync(
            Context.User ?? new ClaimsPrincipal(),
            operationId,
            Context.ConnectionAborted);

    public Task UnsubscribeOperation(Guid operationId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, LiveOperationStatusGroups.For(operationId), Context.ConnectionAborted);
}

internal sealed class LiveOperationStatusAccessService(
    ILiveOperationStatusSnapshotQueryService snapshots,
    ILiveOperationStatusAuthorization authorization,
    ILogger<LiveOperationStatusAccessService> logger) : ILiveOperationStatusAccessService
{
    public async Task<LiveOperationStatusSnapshot?> GetAuthorizedSnapshotAsync(
        ClaimsPrincipal principal,
        Guid operationId,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetOwnerId(principal, out var ownerUserId))
        {
            return null;
        }

        var snapshot = await snapshots.GetForOwnerAsync(operationId, ownerUserId, cancellationToken);
        if (snapshot is null)
        {
            return null;
        }

        try
        {
            return await authorization.IsAuthorizedAsync(principal, snapshot, cancellationToken)
                ? snapshot
                : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                exception,
                "Live operation-status authorization failed closed for operation {OperationId}.",
                operationId);
            return null;
        }
    }

    private static bool TryGetOwnerId(ClaimsPrincipal? principal, out string ownerUserId)
    {
        ownerUserId = string.Empty;
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var claim = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? principal.FindFirst("sub")?.Value
            ?? principal.FindFirst("user_id")?.Value;
        if (!Guid.TryParse(claim, out var ownerId))
        {
            return false;
        }

        ownerUserId = ownerId.ToString();
        return true;
    }
}

internal sealed class DenyLiveOperationStatusAuthorization : ILiveOperationStatusAuthorization
{
    public Task<bool> IsAuthorizedAsync(
        ClaimsPrincipal principal,
        LiveOperationStatusSnapshot operation,
        CancellationToken cancellationToken = default) => Task.FromResult(false);
}

internal sealed class SignalRLiveOperationStatusSignalSender(
    IHubContext<FoundationLiveOperationStatusHub> hub) : ILiveOperationStatusSignalSender
{
    public Task SendInvalidationAsync(Guid operationId, CancellationToken cancellationToken = default) =>
        hub.Clients
            .Group(LiveOperationStatusGroups.For(operationId))
            .SendCoreAsync("OperationInvalidated", [], cancellationToken);
}

/// <summary>
/// Coalesces only process-local progress hints. The durable operation record is
/// written before this publisher is called and remains available to polling or
/// reconnecting clients even if a hint is delayed, duplicated, reordered,
/// missed, or fails entirely.
/// </summary>
public sealed class LiveOperationStatusPublisher(
    ILiveOperationStatusSignalSender sender,
    ILiveOperationStatusClock clock,
    IOptionsMonitor<FoundationBackgroundJobOptions> options,
    ILogger<LiveOperationStatusPublisher> logger) : ILiveOperationStatusPublisher
{
    private readonly ConcurrentDictionary<Guid, DateTime> lastProgressHints = new();

    public async Task PublishAsync(
        Guid operationId,
        LiveOperationStatusChangeKind changeKind,
        CancellationToken cancellationToken = default)
    {
        if (IsCoalescedProgressHint(changeKind) && !ShouldEmitProgress(operationId))
        {
            return;
        }

        try
        {
            await sender.SendInvalidationAsync(operationId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogDebug(
                exception,
                "Best-effort live operation-status invalidation failed after operation {OperationId} was committed.",
                operationId);
        }
    }

    private bool ShouldEmitProgress(Guid operationId)
    {
        var now = clock.UtcNow;
        var interval = TimeSpan.FromSeconds(Math.Max(1, options.CurrentValue.LiveStatusProgressNotificationMinSeconds));
        while (true)
        {
            if (!lastProgressHints.TryGetValue(operationId, out var previous))
            {
                return lastProgressHints.TryAdd(operationId, now);
            }

            if (now - previous < interval)
            {
                return false;
            }

            if (lastProgressHints.TryUpdate(operationId, now, previous))
            {
                return true;
            }
        }
    }

    private static bool IsCoalescedProgressHint(LiveOperationStatusChangeKind changeKind) =>
        changeKind is LiveOperationStatusChangeKind.Progress or LiveOperationStatusChangeKind.Checkpoint;
}

internal static class LiveOperationStatusGroups
{
    public static string For(Guid operationId) => $"foundation-live-operation:{operationId:N}";
}
