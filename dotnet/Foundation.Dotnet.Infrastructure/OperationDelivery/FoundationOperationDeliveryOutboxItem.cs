using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.OperationDelivery;
using Foundation.Dotnet.Infrastructure.BackgroundJobs;

namespace Foundation.Dotnet.Infrastructure.OperationDelivery;

internal sealed class FoundationOperationDeliveryOutboxItem
{
    public Guid Id { get; set; }

    public Guid BackgroundJobId { get; set; }

    public BackgroundJob? BackgroundJob { get; set; }

    public string ProducerKey { get; set; } = string.Empty;

    public string EffectName { get; set; } = string.Empty;

    public string EffectKey { get; set; } = string.Empty;

    public string Channel { get; set; } = "Email";

    public BackgroundOperationDeliveryPreference Preference { get; set; }

    public string? RecipientAddress { get; set; }

    public string? RecipientReference { get; set; }

    public string? TemplateKey { get; set; }

    public int? TemplateVersion { get; set; }

    public string? TemplateDataJson { get; set; }

    public string? ActionReference { get; set; }

    public FoundationOperationDeliveryState State { get; set; }

    public int AttemptCount { get; set; }

    public int MaxAttempts { get; set; }

    public DateTime? NextAttemptAtUtc { get; set; }

    public string? LeaseOwner { get; set; }

    public Guid? LeaseToken { get; set; }

    public DateTime? LeaseUntilUtc { get; set; }

    /// <summary>Finite safe code only; raw provider exceptions are never retained here.</summary>
    public string? LastFailureCode { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }
}
