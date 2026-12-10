using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Hosting.Identity;

public static class FoundationPermissionEndpointConventionBuilderExtensions
{
    public static TBuilder RequirePermission<TBuilder>(
        this TBuilder builder,
        string permissionName)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionName);

        builder.RequireAuthorization($"{FoundationPermissionPolicyProvider.PolicyPrefix}{permissionName}");
        return builder;
    }

    public static TBuilder RequireAnyPermission<TBuilder>(
        this TBuilder builder,
        params string[] permissionNames)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(permissionNames);
        var normalizedPermissionNames = permissionNames
            .Where(permissionName => !string.IsNullOrWhiteSpace(permissionName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (normalizedPermissionNames.Length == 0)
        {
            throw new ArgumentException("At least one permission name is required.", nameof(permissionNames));
        }

        var policy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new FoundationAnyPermissionRequirement(normalizedPermissionNames))
            .Build();

        builder.RequireAuthorization(policy);
        return builder;
    }
}

internal sealed class FoundationPermissionRequirement(string permissionName) : IAuthorizationRequirement
{
    public string PermissionName { get; } = permissionName;
}

internal sealed class FoundationPermissionAuthorizationHandler(
    IPermissionChecker permissionChecker) : AuthorizationHandler<FoundationPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        FoundationPermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        if (await permissionChecker.IsGrantedAsync(requirement.PermissionName))
        {
            context.Succeed(requirement);
        }
    }
}

internal sealed class FoundationAnyPermissionRequirement(IReadOnlyList<string> permissionNames) : IAuthorizationRequirement
{
    public IReadOnlyList<string> PermissionNames { get; } = permissionNames;
}

internal sealed class FoundationAnyPermissionAuthorizationHandler(
    IPermissionChecker permissionChecker) : AuthorizationHandler<FoundationAnyPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        FoundationAnyPermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        foreach (var permissionName in requirement.PermissionNames)
        {
            if (await permissionChecker.IsGrantedAsync(permissionName))
            {
                context.Succeed(requirement);
                return;
            }
        }
    }
}

internal sealed class FoundationPermissionPolicyProvider(
    IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public const string PolicyPrefix = "FoundationPermission:";

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(PolicyPrefix, StringComparison.Ordinal))
        {
            var permission = policyName[PolicyPrefix.Length..];
            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new FoundationPermissionRequirement(permission))
                .Build();
        }

        return await base.GetPolicyAsync(policyName);
    }
}
