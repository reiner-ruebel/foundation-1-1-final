using Foundation.Dotnet.Application.BackgroundJobs;

namespace Foundation.Dotnet.Application.OperationDelivery;

/// <summary>
/// Code-owned, immutable versioned content for a generic operation-delivery
/// message. The template catalog is deliberately not a user-editable store.
/// </summary>
public sealed record FoundationOperationDeliveryTemplate(
    string Key,
    int Version,
    string SubjectTemplate,
    string HtmlTemplate,
    string TextTemplate,
    IReadOnlyCollection<string> DeclaredDataKeys,
    IReadOnlyDictionary<string, FoundationOperationDeliveryTemplateDataKind>? DataKinds = null);

/// <summary>
/// Code-declared handling for dynamic template data. PlainText retains the
/// strict generic policy. DisplayText and SafeFileNameList are always HTML
/// encoded and have their own bounded shape validation.
/// </summary>
public enum FoundationOperationDeliveryTemplateDataKind
{
    PlainText = 0,
    DisplayText = 1,
    SafeFileNameList = 2
}

public sealed class FoundationOperationDeliveryIntentRequest
{
    /// <summary>Stable generic producer/event identifier, not an application route or workflow name.</summary>
    public string ProducerKey { get; set; } = string.Empty;

    /// <summary>The named terminal effect guarded by the current operation lease.</summary>
    public string EffectName { get; set; } = string.Empty;

    /// <summary>Delivery-internal recipient address. It is never returned by the evidence projection.</summary>
    public string RecipientAddress { get; set; } = string.Empty;

    /// <summary>Optional already-redacted recipient label that may be included in evidence.</summary>
    public string? RecipientReference { get; set; }

    public string TemplateKey { get; set; } = string.Empty;

    public int TemplateVersion { get; set; }

    /// <summary>Bounded declared values only; rendered content is never persisted.</summary>
    public IReadOnlyDictionary<string, string> TemplateData { get; set; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Opaque non-secret reference. This is never an action URL.</summary>
    public string? ActionReference { get; set; }

    public int MaxAttempts { get; set; } = 3;
}

public sealed record FoundationOperationDeliveryIntentResult(
    Guid OutboxItemId,
    string EffectKey,
    FoundationOperationDeliveryState State,
    bool AlreadyExisted);

public enum FoundationOperationDeliveryState
{
    Pending = 1,
    Leased = 2,
    RetryScheduled = 3,
    Succeeded = 4,
    Suppressed = 5,
    DeadLettered = 6
}

public sealed record FoundationOperationDeliveryClaim(
    Guid OutboxItemId,
    Guid OperationId,
    string WorkerId,
    Guid LeaseToken,
    string RecipientAddress,
    string ProducerKey,
    string TemplateKey,
    int TemplateVersion,
    string TemplateDataJson,
    string? ActionReference,
    int AttemptCount,
    int MaxAttempts);

public sealed record FoundationOperationDeliveryProcessResult(
    Guid OutboxItemId,
    FoundationOperationDeliveryState State,
    int AttemptCount,
    string? FailureCode = null);

/// <summary>
/// This candidate is intentionally body-free before authorization takes place.
/// An authorization policy cannot obtain delivery content from it.
/// </summary>
public sealed record FoundationOperationDeliveryEvidenceCandidate(
    Guid OutboxItemId,
    Guid OperationId,
    string ProducerKey,
    BackgroundOperationDeliveryPreference Preference,
    string Channel,
    FoundationOperationDeliveryState State,
    int AttemptCount,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? CompletedAtUtc,
    string? TemplateKey,
    int? TemplateVersion,
    string? RecipientReference);

public sealed record FoundationOperationDeliveryEvidenceDto(
    Guid OutboxItemId,
    Guid OperationId,
    string ProducerKey,
    BackgroundOperationDeliveryPreference Preference,
    string Channel,
    FoundationOperationDeliveryState State,
    int AttemptCount,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? CompletedAtUtc,
    string? TemplateKey,
    int? TemplateVersion,
    string? RecipientReference);

/// <summary>
/// An expected delivery failure that may be retried. A retry still has
/// at-least-once/ambiguous-provider semantics, never exactly-once SMTP claims.
/// </summary>
public sealed class FoundationOperationDeliveryTransientException(string message) : Exception(message);
