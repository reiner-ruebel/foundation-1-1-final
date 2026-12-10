using Foundation.Dotnet.Application.Audit;

namespace Foundation.Dotnet.Infrastructure.Audit;

public sealed class HttpAuditLog
{
    public Guid Id { get; set; }

    public HttpAuditDirection Direction { get; set; }

    public string? ApplicationName { get; set; }

    public string? EnvironmentName { get; set; }

    public string? CorrelationId { get; set; }

    public string? TraceId { get; set; }

    public string? RequestId { get; set; }

    public Guid? ParentAuditLogId { get; set; }

    public DateTime StartedAtUtc { get; set; }

    public DateTime CompletedAtUtc { get; set; }

    public long DurationMs { get; set; }

    public string? HttpMethod { get; set; }

    public string? Scheme { get; set; }

    public string? Host { get; set; }

    public string? Path { get; set; }

    public string? QueryString { get; set; }

    public string? RoutePattern { get; set; }

    public string? TargetUrl { get; set; }

    public int? StatusCode { get; set; }

    public bool Succeeded { get; set; }

    public string? UserId { get; set; }

    public string? UserName { get; set; }

    public string? CompanyId { get; set; }

    public string? CompanyName { get; set; }

    public string? OriginalActorUserId { get; set; }

    public string? EffectiveSubjectUserId { get; set; }

    public Guid? ImpersonationSessionId { get; set; }

    public DateTime? ImpersonationStartedAtUtc { get; set; }

    public DateTime? ImpersonationAbsoluteExpiresAtUtc { get; set; }

    public string? ImpersonationStartReason { get; set; }

    public string? ImpersonationCorrelationId { get; set; }

    public bool IsAuthenticated { get; set; }

    public string? RemoteIpAddress { get; set; }

    public string? UserAgent { get; set; }

    public string? ProviderName { get; set; }

    public string? EndpointName { get; set; }

    public string? RequestHeadersJson { get; set; }

    public string? ResponseHeadersJson { get; set; }

    public string? RequestBody { get; set; }

    public string? ResponseBody { get; set; }

    public bool RequestBodyTruncated { get; set; }

    public bool ResponseBodyTruncated { get; set; }

    public bool RequestHeadersRedacted { get; set; }

    public bool ResponseHeadersRedacted { get; set; }

    public bool RequestBodyRedacted { get; set; }

    public bool ResponseBodyRedacted { get; set; }

    public string? ExceptionType { get; set; }

    public string? ExceptionMessage { get; set; }

    public string? ExceptionStackTrace { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
