using System.Globalization;
using System.Security.Claims;
using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Http;

namespace Foundation.Dotnet.Hosting.Identity;

internal sealed class HttpContextCurrentImpersonationContext(IHttpContextAccessor accessor)
    : ICurrentImpersonationContext
{
    public bool IsImpersonating => Current is not null;

    public FoundationImpersonationContextDto? Current
    {
        get
        {
            var user = accessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true ||
                !TryGuid(user, FoundationImpersonationClaimTypes.OriginalActorUserId, out var actorUserId) ||
                !TryGuid(user, FoundationImpersonationClaimTypes.EffectiveSubjectUserId, out var effectiveUserId) ||
                !TryGuid(user, FoundationImpersonationClaimTypes.ImpersonationSessionId, out var impersonationSessionId) ||
                !TryDate(user, FoundationImpersonationClaimTypes.ImpersonationStartedAt, out var startedAtUtc) ||
                !TryDate(user, FoundationImpersonationClaimTypes.ImpersonationAbsoluteExpiresAt, out var absoluteExpiresAtUtc))
            {
                return null;
            }

            var reason = user.FindFirstValue(FoundationImpersonationClaimTypes.ImpersonationStartReason);
            if (!string.Equals(reason, FoundationImpersonationReasons.OperatorSupport, StringComparison.Ordinal))
            {
                return null;
            }

            return new FoundationImpersonationContextDto(
                actorUserId,
                effectiveUserId,
                impersonationSessionId,
                startedAtUtc,
                absoluteExpiresAtUtc,
                FoundationImpersonationReasons.OperatorSupport,
                null,
                user.FindFirstValue(FoundationImpersonationClaimTypes.ImpersonationCorrelationId));
        }
    }

    private static bool TryGuid(ClaimsPrincipal principal, string type, out Guid value) =>
        Guid.TryParse(principal.FindFirstValue(type), out value);

    private static bool TryDate(ClaimsPrincipal principal, string type, out DateTime value) =>
        DateTime.TryParse(
            principal.FindFirstValue(type),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out value);
}
