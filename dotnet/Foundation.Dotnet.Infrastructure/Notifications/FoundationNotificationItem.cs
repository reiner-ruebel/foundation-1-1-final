namespace Foundation.Dotnet.Infrastructure.Notifications;

internal sealed class FoundationNotificationItem
{
    public Guid Id { get; set; }

    public string RecipientSubjectKey { get; set; } = string.Empty;

    public string ProducerKey { get; set; } = string.Empty;

    public string TypeKey { get; set; } = string.Empty;

    public string IdempotencyKey { get; set; } = string.Empty;

    public string DestinationKey { get; set; } = string.Empty;

    public string DestinationReference { get; set; } = string.Empty;

    public Guid? OriginalActorUserId { get; set; }

    public Guid? EffectiveSubjectUserId { get; set; }

    public Guid? ImpersonationSessionId { get; set; }

    public DateTime? ImpersonationStartedAtUtc { get; set; }

    public string? ImpersonationStartReason { get; set; }

    public string? ImpersonationCorrelationId { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? ReadAtUtc { get; set; }

    public DateTime? DismissedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
