using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace Foundation.Dotnet.Hosting.Identity;

public static class FoundationImpersonationAuthorizationExtensions
{
    public static TBuilder DisallowFoundationImpersonation<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        var policy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(context => !HasImpersonationContext(context.User))
            .Build();
        return builder.RequireAuthorization(policy);
    }

    private static bool HasImpersonationContext(System.Security.Claims.ClaimsPrincipal user) =>
        user.Claims.Any(claim =>
            claim.Type == FoundationImpersonationClaimTypes.OriginalActorUserId ||
            claim.Type == FoundationImpersonationClaimTypes.EffectiveSubjectUserId ||
            claim.Type == FoundationImpersonationClaimTypes.ImpersonationSessionId ||
            claim.Type == FoundationImpersonationClaimTypes.ImpersonationStartedAt ||
            claim.Type == FoundationImpersonationClaimTypes.ImpersonationAbsoluteExpiresAt ||
            claim.Type == FoundationImpersonationClaimTypes.ImpersonationStartReason ||
            claim.Type == FoundationImpersonationClaimTypes.ImpersonationCorrelationId);
}
