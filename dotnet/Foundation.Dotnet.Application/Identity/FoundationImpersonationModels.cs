namespace Foundation.Dotnet.Application.Identity;

public static class FoundationImpersonationClaimTypes
{
    public const string OriginalActorUserId = "foundation_original_actor_id";
    public const string EffectiveSubjectUserId = "foundation_effective_subject_id";
    public const string ImpersonationSessionId = "foundation_impersonation_id";
    public const string ImpersonationStartedAt = "foundation_impersonation_started_at";
    public const string ImpersonationAbsoluteExpiresAt = "foundation_impersonation_absolute_expires_at";
    public const string ImpersonationStartReason = "foundation_impersonation_start_reason";
    public const string ImpersonationCorrelationId = "foundation_impersonation_correlation_id";
}

public static class FoundationImpersonationReasons
{
    public const string OperatorSupport = "OperatorSupport";
    public const string Returned = "Returned";
    public const string LoggedOut = "LoggedOut";
    public const string Expired = "Expired";
    public const string PolicyRevoked = "PolicyRevoked";
    public const string SessionRevoked = "SessionRevoked";
}

public sealed class FoundationCreateImpersonationTransitionRequest
{
    public Guid TargetUserId { get; set; }

    public string Password { get; set; } = string.Empty;

    public string? AuthenticatorCode { get; set; }
}

public sealed class FoundationRedeemImpersonationTransitionRequest
{
    public string TransitionToken { get; set; } = string.Empty;
}

public sealed record FoundationImpersonationTransitionResult(
    string TransitionToken,
    DateTime ExpiresAtUtc);

public sealed record FoundationImpersonationContextDto(
    Guid OriginalActorUserId,
    Guid EffectiveSubjectUserId,
    Guid ImpersonationSessionId,
    DateTime StartedAtUtc,
    DateTime AbsoluteExpiresAtUtc,
    string StartReason,
    string? EndReason,
    string? CorrelationId);

public static class FoundationImpersonationContextRules
{
    public static bool IsValid(
        FoundationImpersonationContextDto? context,
        Guid? expectedEffectiveSubjectUserId = null)
    {
        if (context is null ||
            context.OriginalActorUserId == Guid.Empty ||
            context.EffectiveSubjectUserId == Guid.Empty ||
            context.ImpersonationSessionId == Guid.Empty ||
            context.OriginalActorUserId == context.EffectiveSubjectUserId ||
            context.StartedAtUtc.Kind != DateTimeKind.Utc ||
            context.AbsoluteExpiresAtUtc.Kind != DateTimeKind.Utc ||
            context.AbsoluteExpiresAtUtc <= context.StartedAtUtc ||
            !string.Equals(
                context.StartReason,
                FoundationImpersonationReasons.OperatorSupport,
                StringComparison.Ordinal) ||
            (expectedEffectiveSubjectUserId is { } expected &&
             context.EffectiveSubjectUserId != expected))
        {
            return false;
        }

        return context.CorrelationId is null || context.CorrelationId.Length <= 128;
    }
}

public sealed record FoundationImpersonationTokenResult(
    TokenResultDto Token,
    FoundationImpersonationContextDto Context);

public sealed record FoundationImpersonationPrincipalSnapshot(
    Guid UserId,
    IReadOnlyList<string> Roles,
    bool IsActive,
    bool IsDeleted,
    bool EmailConfirmed,
    bool IsLockedOut);

/// <summary>
/// Host-owned authorization and target-eligibility policy. The Foundation
/// default denies every request; consuming applications must opt in explicitly.
/// </summary>
public interface IFoundationImpersonationHostPolicy
{
    Task<bool> CanImpersonateAsync(
        FoundationImpersonationPrincipalSnapshot actor,
        FoundationImpersonationPrincipalSnapshot target,
        CancellationToken cancellationToken = default);
}

/// <summary>Host-owned private lifecycle delivery. Foundation's default is a
/// no-op; hosts may publish bounded in-app notices without coupling identity
/// to notification or email implementations.</summary>
public interface IFoundationImpersonationLifecycleNotifier
{
    Task StartedAsync(FoundationImpersonationContextDto context, CancellationToken cancellationToken = default);

    Task EndedAsync(FoundationImpersonationContextDto context, CancellationToken cancellationToken = default);

    Task EndedInCurrentUnitOfWorkAsync(FoundationImpersonationContextDto context, CancellationToken cancellationToken = default);
}

public interface IFoundationImpersonationService
{
    Task<FoundationImpersonationTransitionResult> CreateStartTransitionAsync(
        FoundationCreateImpersonationTransitionRequest request,
        CancellationToken cancellationToken = default);

    Task<FoundationImpersonationTokenResult> RedeemStartTransitionAsync(
        FoundationRedeemImpersonationTransitionRequest request,
        CancellationToken cancellationToken = default);

    Task<FoundationImpersonationTransitionResult> CreateReturnTransitionAsync(
        CancellationToken cancellationToken = default);

    Task<FoundationImpersonationTokenResult> RedeemReturnTransitionAsync(
        FoundationRedeemImpersonationTransitionRequest request,
        CancellationToken cancellationToken = default);
}

public interface ICurrentImpersonationContext
{
    bool IsImpersonating { get; }

    FoundationImpersonationContextDto? Current { get; }
}
