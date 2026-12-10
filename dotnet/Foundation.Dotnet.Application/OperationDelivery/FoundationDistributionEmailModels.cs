using Foundation.Dotnet.Application.BackgroundJobs;

namespace Foundation.Dotnet.Application.OperationDelivery;

/// <summary>
/// Address-free request for one protected distribution route. The alias is
/// resolved only by Foundation's terminal background-delivery handler.
/// </summary>
public sealed class FoundationDistributionEmailIntentRequest
{
    public string ProducerKey { get; init; } = string.Empty;

    public Guid LogicalEventId { get; init; }

    public string RecipientAlias { get; init; } = string.Empty;

    public string TemplateKey { get; init; } = string.Empty;

    public int TemplateVersion { get; init; }

    public IReadOnlyDictionary<string, string> TemplateData { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public int MaxDeliveryAttempts { get; init; } = 3;
}

public sealed record FoundationDistributionEmailIntentResult(Guid OperationId);

/// <summary>Address-free durable job payload.</summary>
public sealed class FoundationDistributionEmailDeliveryJobPayload
{
    public const string JobType = "Foundation.OperationDelivery.DistributionEmail.v1";

    public string ProducerKey { get; init; } = string.Empty;

    public Guid LogicalEventId { get; init; }

    public string RecipientAlias { get; init; } = string.Empty;

    public string TemplateKey { get; init; } = string.Empty;

    public int TemplateVersion { get; init; }

    public IReadOnlyDictionary<string, string> TemplateData { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public int MaxDeliveryAttempts { get; init; } = 3;

    public static BackgroundJobEnqueueOptions EnqueueOptions(
        Guid logicalEventId,
        string recipientAlias,
        int maxAttempts) =>
        new()
        {
            QueueName = "delivery",
            DeliveryPreference = BackgroundOperationDeliveryPreference.Email,
            IdempotencyKey = $"distribution-email-{logicalEventId:N}-{recipientAlias}",
            MaxAttempts = maxAttempts
        };
}

/// <summary>Terminal-only target; never returned to the producer.</summary>
public sealed record FoundationDistributionEmailDeliveryTarget(string RecipientAddress);
