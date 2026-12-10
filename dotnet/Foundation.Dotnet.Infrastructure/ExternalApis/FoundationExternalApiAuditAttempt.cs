using Foundation.Dotnet.Application.ExternalApis;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

internal sealed class FoundationExternalApiAuditAttempt
{
    public Guid Id { get; set; }
    public Guid LogicalCallId { get; set; }
    public string? BusinessCorrelationId { get; set; }
    public Guid? OriginalActorUserId { get; set; }
    public Guid? EffectiveSubjectUserId { get; set; }
    public Guid? ImpersonationSessionId { get; set; }
    public DateTime? ImpersonationStartedAtUtc { get; set; }
    public DateTime? ImpersonationAbsoluteExpiresAtUtc { get; set; }
    public string? ImpersonationStartReason { get; set; }
    public string? ImpersonationCorrelationId { get; set; }
    public int AttemptOrdinal { get; set; }
    public string ProviderName { get; set; } = string.Empty;
    public string EndpointName { get; set; } = string.Empty;
    public string AuditManifestVersion { get; set; } = string.Empty;
    public string HttpMethod { get; set; } = string.Empty;
    public string? Scheme { get; set; }
    public string? Host { get; set; }
    public string Path { get; set; } = string.Empty;
    public string QueryNamesJson { get; set; } = "[]";
    public DateTime StartedAtUtc { get; set; }
    public DateTime CompletedAtUtc { get; set; }
    public long DurationMs { get; set; }
    public ExternalApiAttemptOutcome Outcome { get; set; }
    public int? StatusCode { get; set; }
    public string? ErrorCode { get; set; }
    public string RequestHeadersJson { get; set; } = "{}";
    public string ResponseHeadersJson { get; set; } = "{}";
    public ExternalApiAuditBodyState RequestBodyState { get; set; }
    public string? RequestBody { get; set; }
    public long RequestOriginalByteCount { get; set; }
    public long RequestRedactedByteCount { get; set; }
    public string? RequestRedactedSha256 { get; set; }
    public bool RequestBodyTruncated { get; set; }
    public DateTime? RequestPayloadExpiresAtUtc { get; set; }
    public ExternalApiAuditBodyState ResponseBodyState { get; set; }
    public string? ResponseBody { get; set; }
    public long ResponseOriginalByteCount { get; set; }
    public long ResponseRedactedByteCount { get; set; }
    public string? ResponseRedactedSha256 { get; set; }
    public bool ResponseBodyTruncated { get; set; }
    public DateTime? ResponsePayloadExpiresAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
