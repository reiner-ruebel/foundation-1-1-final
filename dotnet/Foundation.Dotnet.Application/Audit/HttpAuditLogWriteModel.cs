namespace Foundation.Dotnet.Application.Audit;

public sealed class HttpAuditLogWriteModel
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public HttpAuditDirection Direction { get; init; } = HttpAuditDirection.Inbound;

    public string? ApplicationName { get; init; }

    public string? EnvironmentName { get; init; }

    public string? CorrelationId { get; init; }

    public string? TraceId { get; init; }

    public string? RequestId { get; init; }

    public Guid? ParentAuditLogId { get; init; }

    public DateTime StartedAtUtc { get; init; }

    public DateTime CompletedAtUtc { get; init; }

    public long DurationMs { get; init; }

    public string? HttpMethod { get; init; }

    public string? Scheme { get; init; }

    public string? Host { get; init; }

    public string? Path { get; init; }

    public string? QueryString { get; init; }

    public string? RoutePattern { get; init; }

    public string? TargetUrl { get; init; }

    public int? StatusCode { get; init; }

    public bool Succeeded { get; init; }

    public string? UserId { get; init; }

    public string? UserName { get; init; }

    public string? CompanyId { get; init; }

    public string? CompanyName { get; init; }

    public string? OriginalActorUserId { get; init; }

    public string? EffectiveSubjectUserId { get; init; }

    public Guid? ImpersonationSessionId { get; init; }

    public DateTime? ImpersonationStartedAtUtc { get; init; }

    public DateTime? ImpersonationAbsoluteExpiresAtUtc { get; init; }

    public string? ImpersonationStartReason { get; init; }

    public string? ImpersonationCorrelationId { get; init; }

    public bool IsAuthenticated { get; init; }

    public string? RemoteIpAddress { get; init; }

    public string? UserAgent { get; init; }

    public string? ProviderName { get; init; }

    public string? EndpointName { get; init; }

    public string? RequestHeadersJson { get; init; }

    public string? ResponseHeadersJson { get; init; }

    public string? RequestBody { get; init; }

    public string? ResponseBody { get; init; }

    public bool RequestBodyTruncated { get; init; }

    public bool ResponseBodyTruncated { get; init; }

    public bool RequestHeadersRedacted { get; init; }

    public bool ResponseHeadersRedacted { get; init; }

    public bool RequestBodyRedacted { get; init; }

    public bool ResponseBodyRedacted { get; init; }

    public string? ExceptionType { get; init; }

    public string? ExceptionMessage { get; init; }

    public string? ExceptionStackTrace { get; init; }

    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
}
