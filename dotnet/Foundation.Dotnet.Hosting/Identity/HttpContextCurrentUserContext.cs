using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;

namespace Foundation.Dotnet.Hosting.Identity;

internal sealed class HttpContextCurrentUserContext(IHttpContextAccessor accessor) : ICurrentUserContext, ICurrentCompanyContext
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User;

    public Guid? UserId => TryGuid(FirstClaim(ClaimTypes.NameIdentifier, "sub", "user_id"));

    public string? UserName => User?.Identity?.Name ?? FirstClaim(ClaimTypes.Name, "name", "preferred_username", "username");

    public string? Email => FirstClaim(ClaimTypes.Email, "email");

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;

    public Guid? CurrentCompanyId => TryGuid(FirstClaim("company_id", "companyId"));

    public string? CurrentCompanyName => FirstClaim("company_name", "companyName");

    public IReadOnlyCollection<string> Roles =>
        User?.FindAll(ClaimTypes.Role).Select(claim => claim.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        ?? [];

    Guid? ICurrentCompanyContext.CompanyId => CurrentCompanyId;

    string? ICurrentCompanyContext.CompanyName => CurrentCompanyName;

    private string? FirstClaim(params string[] types)
    {
        if (User is null)
        {
            return null;
        }

        foreach (var type in types)
        {
            var value = User.FindFirst(type)?.Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static Guid? TryGuid(string? value) =>
        Guid.TryParse(value, out var guid) ? guid : null;
}
