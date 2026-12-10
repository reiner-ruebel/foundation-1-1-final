namespace Foundation.Dotnet.Application.Audit;

public sealed class HttpAuditLogFilter
{
    public DateTime? FromUtc { get; set; }

    public DateTime? ToUtc { get; set; }

    public HttpAuditDirection? Direction { get; set; }

    public int? StatusCode { get; set; }

    public bool? Succeeded { get; set; }

    public string? Path { get; set; }

    public string? TargetUrl { get; set; }

    public string? UserName { get; set; }

    public string? CorrelationId { get; set; }

    public string? TraceId { get; set; }

    public string? Search { get; set; }

    public int? Skip { get; set; }

    public int? Take { get; set; }
}
