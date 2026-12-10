using Foundation.Dotnet.Application.Notifications;

namespace Foundation.Dotnet.Infrastructure.Notifications;

/// <summary>Foundation cannot infer an application's destination, so deny by default.</summary>
public sealed class DefaultFoundationNotificationDestinationResolver : IFoundationNotificationDestinationResolver
{
    public Task<string?> ResolveAsync(
        FoundationNotificationDestinationRequest request,
        CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
}
