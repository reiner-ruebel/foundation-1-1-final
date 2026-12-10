namespace Foundation.Dotnet.Application.Notifications;

public interface IFoundationNotificationPublisher
{
    Task<FoundationNotificationPublishResult> PublishAsync(
        FoundationNotificationPublishRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Best-effort, content-free hint emitted only after recipient notification
/// state is durably committed. Consumers must reload the authorized canonical
/// list; this transport never carries notification data.
/// </summary>
public interface IFoundationNotificationInvalidationPublisher
{
    Task PublishAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        CancellationToken cancellationToken = default);
}

/// <summary>Adds a validated notification to the caller's tracked unit of work
/// without saving it. This preserves atomic identity mutation and audit flows.</summary>
public interface IFoundationNotificationUnitOfWorkPublisher
{
    Task<FoundationNotificationPublishResult> EnqueueAsync(
        FoundationNotificationPublishRequest request,
        CancellationToken cancellationToken = default);
}

public interface IFoundationNotificationEmailIntentPublisher
{
    Task<FoundationNotificationEmailIntentResult> PublishAsync(
        FoundationNotificationEmailIntentRequest request,
        CancellationToken cancellationToken = default);
}

public interface IFoundationNotificationEmailDeliveryResolver
{
    Task<FoundationNotificationEmailDeliveryTarget?> ResolveAsync(
        Guid notificationId,
        string producerKey,
        CancellationToken cancellationToken = default);
}

public interface IFoundationNotificationRecipientService
{
    Task<IReadOnlyList<FoundationNotificationListItem>> ListAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        CancellationToken cancellationToken = default);

    /// <summary>Returns false for any unavailable item without exposing why.</summary>
    Task<bool> MarkReadAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        Guid notificationId,
        CancellationToken cancellationToken = default);

    /// <summary>Returns false for any unavailable item without exposing why.</summary>
    Task<bool> DismissAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        Guid notificationId,
        CancellationToken cancellationToken = default);

    /// <summary>Host-only lookup for a recipient-owned active item. The
    /// caller still owns any presentation and authorization projection.</summary>
    Task<FoundationNotificationOwnedItem?> FindOwnedAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        Guid notificationId,
        CancellationToken cancellationToken = default);
}

public interface IFoundationNotificationDestinationService
{
    /// <summary>
    /// Resolves a destination only after recipient ownership and active-state
    /// checks. A null result is the one bounded unavailable/denied outcome.
    /// </summary>
    Task<string?> ResolveDestinationAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        Guid notificationId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The active process owns a finite set of code-defined descriptors. A
/// publisher may use only a registered descriptor; arbitrary producer/type/
/// destination combinations are not admitted to durable state.
/// </summary>
public interface IFoundationNotificationDescriptorRegistry
{
    bool IsRegistered(FoundationNotificationDescriptor descriptor);
}

/// <summary>
/// Host seam for a future re-authorized destination. It receives only opaque
/// values and returns null unless it can safely enable local navigation.
/// </summary>
public interface IFoundationNotificationDestinationResolver
{
    Task<string?> ResolveAsync(
        FoundationNotificationDestinationRequest request,
        CancellationToken cancellationToken = default);
}
