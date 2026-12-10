using Foundation.Dotnet.Application.ExternalApis;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

internal sealed class FoundationExternalApiAuditEvidenceDebt
{
    public Guid Id { get; set; }

    public Guid AuditAttemptId { get; set; }

    public string? PreparedAttemptJson { get; set; }

    public string PreparedAttemptSha256 { get; set; } = string.Empty;

    public string CurrentPayloadSha256 { get; set; } = string.Empty;

    public DateTime? RequestPayloadExpiresAtUtc { get; set; }

    public DateTime? ResponsePayloadExpiresAtUtc { get; set; }

    public DateTime? RequestPayloadSuppressedAtUtc { get; set; }

    public DateTime? ResponsePayloadSuppressedAtUtc { get; set; }

    public ExternalApiAuditEvidenceDebtState State { get; set; }

    public int AttemptCount { get; set; }

    public int MaximumAttempts { get; set; }

    public long InitialRetryDelayTicks { get; set; }

    public DateTime NextAttemptAtUtc { get; set; }

    public string? LeaseOwner { get; set; }

    public Guid? LeaseToken { get; set; }

    public DateTime? LeaseExpiresAtUtc { get; set; }

    public ExternalApiAuditDebtFailureCode FailureCode { get; set; }

    public ExternalApiAuditDebtFailureCode InitialFailureCode { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }
}
