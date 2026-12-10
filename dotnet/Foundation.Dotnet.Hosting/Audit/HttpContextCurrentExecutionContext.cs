using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using System.Security.Claims;

namespace Foundation.Dotnet.Hosting.Audit;

internal sealed class HttpContextCurrentExecutionContext(
    IHttpContextAccessor httpContextAccessor,
    IHostEnvironment environment,
    IOptions<FoundationIdentityOptions> identityOptions,
    IFoundationAmbientExecutionContextAccessor? ambientAccessor = null,
    ICurrentImpersonationContext? currentImpersonationContext = null) : ICurrentExecutionContext
{
    private HttpContext? HttpContext => httpContextAccessor.HttpContext;

    private FoundationExecutionContextSnapshot? Ambient =>
        HttpContext is null ? ambientAccessor?.Current : null;

    public string? CorrelationId =>
        FirstHeader("X-Correlation-ID", "X-Correlation-Id", "Correlation-Id")
        ?? Ambient?.CorrelationId
        ?? TraceId;

    public string? TraceId =>
        Activity.Current?.TraceId.ToString()
        ?? HttpContext?.TraceIdentifier
        ?? Ambient?.TraceId;

    public string? RequestId =>
        FirstHeader("X-Request-ID", "X-Request-Id")
        ?? HttpContext?.TraceIdentifier
        ?? Ambient?.RequestId;

    public string? UserId =>
        FirstClaim(ClaimTypes.NameIdentifier, "sub", "user_id", "uid")
        ?? Ambient?.UserId;

    public string? UserName =>
        HttpContext?.User?.Identity?.Name
        ?? FirstClaim(ClaimTypes.Name, "name", "preferred_username", "username")
        ?? Ambient?.UserName;

    public string? CompanyId =>
        FirstClaim("company_id", "companyId", "tenant_id", "tenantId")
        ?? Ambient?.CompanyId;

    public string? CompanyName =>
        FirstClaim("company_name", "companyName", "tenant_name", "tenantName")
        ?? Ambient?.CompanyName;

    public bool IsAuthenticated =>
        HttpContext?.User?.Identity?.IsAuthenticated == true || Ambient?.UserId is not null;

    public string? RemoteIpAddress =>
        DevelopmentIpOverride()
        ?? HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent =>
        FirstHeader("User-Agent");

    public FoundationImpersonationContextDto? ImpersonationContext =>
        HttpContext is not null
            ? currentImpersonationContext?.Current
            : Ambient?.ImpersonationContext;

    private string? FirstHeader(params string[] names)
    {
        var httpContext = HttpContext;
        if (httpContext is null)
        {
            return null;
        }

        foreach (var name in names)
        {
            if (httpContext.Request.Headers.TryGetValue(name, out var value) &&
                !string.IsNullOrWhiteSpace(value))
            {
                return value.ToString();
            }
        }

        return null;
    }

    private string? DevelopmentIpOverride()
    {
        var header = identityOptions.Value.AuthAbuseGuard.DevelopmentIpOverrideHeader;
        if (string.IsNullOrWhiteSpace(header) ||
            !(environment.IsDevelopment() ||
              environment.IsStaging() ||
              environment.EnvironmentName.Equals("Test", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var value = FirstHeader(header);
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();
    }

    private string? FirstClaim(params string[] types)
    {
        var user = HttpContext?.User;
        if (user is null)
        {
            return null;
        }

        foreach (var type in types)
        {
            var value = user.FindFirst(type)?.Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }
}
