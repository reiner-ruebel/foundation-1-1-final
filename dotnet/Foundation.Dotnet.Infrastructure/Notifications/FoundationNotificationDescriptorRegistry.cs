using Foundation.Dotnet.Application.Notifications;

namespace Foundation.Dotnet.Infrastructure.Notifications;

/// <summary>
/// Process-local admission registry for the finite set of descriptors that
/// may reach Foundation notification persistence.
/// </summary>
public sealed class FoundationNotificationDescriptorRegistry(
    IEnumerable<FoundationNotificationDescriptor> descriptors) :
    IFoundationNotificationDescriptorRegistry
{
    private readonly HashSet<Guid> registeredDescriptorIds =
        descriptors?.Select(descriptor => descriptor?.StableId ?? Guid.Empty)
            .Where(stableId => stableId != Guid.Empty)
            .ToHashSet()
        ?? throw new ArgumentNullException(nameof(descriptors));

    public bool IsRegistered(FoundationNotificationDescriptor descriptor) =>
        descriptor is not null && registeredDescriptorIds.Contains(descriptor.StableId);
}
