using Foundation.Dotnet.Application.Identity;

namespace Foundation.Dotnet.Application.Notifications;

/// <summary>
/// A bounded, code-produced notification request. This intentionally contains
/// no address, display text, content, source, route, or resolved destination.
/// </summary>
public sealed class FoundationNotificationPublishRequest
{
    public FoundationNotificationSubjectKey RecipientSubjectKey { get; init; } = null!;

    /// <summary>
    /// A code-defined descriptor supplies the persisted producer, type, and
    /// destination keys. Publisher input cannot provide free-form text for
    /// those durable columns.
    /// </summary>
    public FoundationNotificationDescriptor Descriptor { get; init; } = null!;

    public FoundationNotificationIdempotencyKey IdempotencyKey { get; init; } = null!;

    public DateTime ExpiresAtUtc { get; init; }

    public FoundationNotificationDestinationReference DestinationReference { get; init; } = null!;

    /// <summary>Optional immutable lifecycle attribution supplied by a trusted
    /// code producer when the ambient principal has not transitioned yet.</summary>
    public FoundationImpersonationContextDto? ImpersonationContext { get; init; }
}

public sealed record FoundationNotificationPublishResult(Guid NotificationId, bool AlreadyExisted);

/// <summary>
/// The recipient-facing projection deliberately excludes producer identity,
/// recipient identity, destination data, display body, and resolved route.
/// </summary>
public sealed record FoundationNotificationListItem(
    Guid NotificationId,
    string TypeKey,
    bool IsRead,
    DateTime CreatedAtUtc,
    DateTime ExpiresAtUtc);

/// <summary>Internal host projection for an active notification owned by the
/// authenticated recipient. It carries no text or resolved route.</summary>
public sealed record FoundationNotificationOwnedItem(
    Guid NotificationId,
    string TypeKey,
    string DestinationKey,
    string DestinationReference);

public sealed record FoundationNotificationDestinationRequest(
    FoundationNotificationSubjectKey RecipientSubjectKey,
    Guid NotificationId,
    string DestinationKey,
    string DestinationReference);

public sealed record FoundationNotificationDestinationDto(string Path);

/// <summary>
/// Provides the canonical opaque recipient key used by Foundation's current
/// authenticated host boundary. Producers never receive an address from this
/// helper, and recipients are not exposed by notification projections.
/// </summary>
public static class FoundationNotificationSubjectKeys
{
    public static FoundationNotificationSubjectKey FromAuthenticatedUserId(Guid userId) =>
        FoundationNotificationSubjectKey.FromAuthenticatedUserId(userId);
}

/// <summary>
/// An opaque recipient key derived only from an authenticated user identity.
/// It has no public string constructor or mutable storage value.
/// </summary>
public sealed class FoundationNotificationSubjectKey
{
    private const string StoragePrefix = "subject-";

    private FoundationNotificationSubjectKey(Guid userId) => UserId = userId;

    public Guid UserId { get; }

    public static FoundationNotificationSubjectKey FromAuthenticatedUserId(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(userId));
        }

        return new FoundationNotificationSubjectKey(userId);
    }

    public string ToStorageKey() => $"{StoragePrefix}{UserId:N}";

    /// <summary>
    /// Recovers only a subject key produced by <see cref="ToStorageKey"/>.
    /// This is a bounded persistence helper, not a general recipient-input
    /// path.
    /// </summary>
    public static bool TryParseStorageKey(
        string? value,
        out FoundationNotificationSubjectKey? subjectKey)
    {
        subjectKey = null;
        if (value is null ||
            value.Length != StoragePrefix.Length + 32 ||
            !value.StartsWith(StoragePrefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(value.AsSpan(StoragePrefix.Length), "N", out var userId) ||
            userId == Guid.Empty)
        {
            return false;
        }

        subjectKey = new FoundationNotificationSubjectKey(userId);
        return true;
    }
}

/// <summary>
/// A finite, code-composed notification descriptor. Its stable identifier is
/// converted to opaque storage keys only after the active registry admits it.
/// </summary>
public sealed class FoundationNotificationDescriptor
{
    private FoundationNotificationDescriptor(Guid stableId) => StableId = stableId;

    public Guid StableId { get; }

    public static FoundationNotificationDescriptor Define(Guid stableId)
    {
        if (stableId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(stableId));
        }

        return new FoundationNotificationDescriptor(stableId);
    }

    public string ProducerKey => $"notification-producer-{StableId:N}";

    public string TypeKey => $"notification-type-{StableId:N}";

    public string DestinationKey => $"notification-destination-{StableId:N}";
}

/// <summary>
/// Foundation's built-in descriptors are registered by default. Later hosts
/// may add their own stable, code-defined descriptors during composition.
/// </summary>
public static class FoundationNotificationDescriptors
{
    public static FoundationNotificationDescriptor Generic { get; } =
        FoundationNotificationDescriptor.Define(Guid.Parse("2eab49e7-cc79-4a4a-bc34-83a6066a9a80"));

    public static FoundationNotificationDescriptor TableImportCompleted { get; } =
        FoundationNotificationDescriptor.Define(Guid.Parse("4ec1d5e1-6857-43cb-ad9f-d69ff132f19a"));
}

/// <summary>
/// A non-content-bearing logical event identity. It is not a publisher text
/// field and cannot carry a route, host, token, message, or source value.
/// </summary>
public sealed class FoundationNotificationIdempotencyKey
{
    private FoundationNotificationIdempotencyKey(Guid eventId) => EventId = eventId;

    public Guid EventId { get; }

    public static FoundationNotificationIdempotencyKey FromLogicalEventId(Guid eventId)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(eventId));
        }

        return new FoundationNotificationIdempotencyKey(eventId);
    }

    public string ToStorageKey() => $"notification-event-{EventId:N}";
}

/// <summary>
/// A non-content-bearing opaque destination identity. Destination navigation
/// remains resolver-owned and is never supplied or stored as a path.
/// </summary>
public sealed class FoundationNotificationDestinationReference
{
    private const string StoragePrefix = "notification-reference-";

    private FoundationNotificationDestinationReference(Guid value) => Value = value;

    public Guid Value { get; }

    public static FoundationNotificationDestinationReference FromOpaqueId(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        return new FoundationNotificationDestinationReference(value);
    }

    public string ToStorageKey() => $"{StoragePrefix}{Value:N}";

    /// <summary>
    /// Recovers only a GUID that was produced by <see cref="ToStorageKey"/>.
    /// This is a storage-boundary helper, not a general text admission path.
    /// </summary>
    public static bool TryParseStorageKey(string? value, out Guid opaqueId)
    {
        opaqueId = Guid.Empty;
        return value is not null && value.Length == StoragePrefix.Length + 32 &&
               value.StartsWith(StoragePrefix, StringComparison.Ordinal) &&
               Guid.TryParseExact(value.AsSpan(StoragePrefix.Length), "N", out opaqueId) && opaqueId != Guid.Empty;
    }
}
