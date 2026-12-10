using Foundation.Dotnet.Application.BackgroundJobs;

namespace Foundation.Dotnet.Application.Notifications;

/// <summary>
/// Explicit host-owned request to bridge an already durable notification to
/// optional email delivery. It carries no recipient address or rendered body.
/// </summary>
public sealed class FoundationNotificationEmailIntentRequest
{
    public FoundationNotificationSubjectKey RecipientSubjectKey { get; init; } = null!;

    public Guid NotificationId { get; init; }

    public FoundationNotificationDescriptor Descriptor { get; init; } = null!;

    public string TemplateKey { get; init; } = string.Empty;

    public int TemplateVersion { get; init; }

    public IReadOnlyDictionary<string, string> TemplateData { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public int MaxDeliveryAttempts { get; init; } = 3;
}

public enum FoundationNotificationEmailIntentOutcome
{
    Unavailable = 1,
    Enqueued = 2
}

/// <summary>Address-free result suitable for producer control flow.</summary>
public sealed record FoundationNotificationEmailIntentResult(
    FoundationNotificationEmailIntentOutcome Outcome,
    Guid? OperationId = null);

/// <summary>
/// Internal durable job payload. The address is resolved inside Foundation
/// after notification ownership checks and is never returned by notification
/// or operation-delivery evidence APIs.
/// </summary>
public sealed class FoundationNotificationEmailDeliveryJobPayload
{
    public const string JobType = "Foundation.Notifications.EmailDelivery.v1";

    public string ProducerKey { get; init; } = string.Empty;

    public Guid NotificationId { get; init; }

    public string TemplateKey { get; init; } = string.Empty;

    public int TemplateVersion { get; init; }

    public IReadOnlyDictionary<string, string> TemplateData { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public int MaxDeliveryAttempts { get; init; } = 3;

    public static BackgroundJobEnqueueOptions EnqueueOptions(Guid notificationId) =>
        new()
        {
            QueueName = "delivery",
            DeliveryPreference = BackgroundOperationDeliveryPreference.Email,
            IdempotencyKey = $"notification-email-{notificationId:N}",
            MaxAttempts = 3
        };
}

/// <summary>
/// Internal terminal-delivery result. It is resolved afresh by the worker and
/// is never stored in a background-job payload or returned by an endpoint.
/// </summary>
public sealed record FoundationNotificationEmailDeliveryTarget(string RecipientAddress);
