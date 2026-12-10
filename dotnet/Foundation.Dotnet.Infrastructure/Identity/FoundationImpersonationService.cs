using System.Data;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.IdentityModel.Tokens;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class DefaultFoundationImpersonationHostPolicy : IFoundationImpersonationHostPolicy
{
    public Task<bool> CanImpersonateAsync(
        FoundationImpersonationPrincipalSnapshot actor,
        FoundationImpersonationPrincipalSnapshot target,
        CancellationToken cancellationToken = default) => Task.FromResult(false);
}

public sealed class DefaultFoundationImpersonationLifecycleNotifier : IFoundationImpersonationLifecycleNotifier
{
    public Task StartedAsync(FoundationImpersonationContextDto context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task EndedAsync(FoundationImpersonationContextDto context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task EndedInCurrentUnitOfWorkAsync(FoundationImpersonationContextDto context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class FoundationImpersonationService(
    FoundationDbContext db,
    UserManager<FoundationUser> userManager,
    FoundationJwtTokenService tokenService,
    FoundationPasswordChangeGate passwordChangeGate,
    IFoundationImpersonationHostPolicy hostPolicy,
    IHttpContextAccessor httpContextAccessor,
    ICurrentExecutionContext executionContext,
    TimeProvider timeProvider,
    IFoundationImpersonationLifecycleNotifier? lifecycleNotifier = null) : IFoundationImpersonationService
{
    private const string StartTransitionKind = "Start";
    private const string ReturnTransitionKind = "Return";
    private static readonly SemaphoreSlim NonRelationalGate = new(1, 1);

    public async Task<FoundationImpersonationTransitionResult> CreateStartTransitionAsync(
        FoundationCreateImpersonationTransitionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = RequirePrincipal();
        if (principal.HasClaim(claim => claim.Type == FoundationImpersonationClaimTypes.ImpersonationSessionId))
        {
            throw Denied();
        }

        var (actorUserId, actorSessionId) = await RequireCurrentSessionAsync(principal, cancellationToken);
        if (request.TargetUserId == Guid.Empty || request.TargetUserId == actorUserId)
        {
            throw Denied();
        }

        var actor = await RequireUserAsync(actorUserId);
        var target = await RequireUserAsync(request.TargetUserId);
        await RequirePolicyAsync(actor, target, cancellationToken);

        if (string.IsNullOrEmpty(request.Password) ||
            !await userManager.CheckPasswordAsync(actor, request.Password))
        {
            throw Denied();
        }

        if (!actor.TwoFactorEnabled || string.IsNullOrWhiteSpace(request.AuthenticatorCode) ||
            !await userManager.VerifyTwoFactorTokenAsync(
                actor,
                TokenOptions.DefaultAuthenticatorProvider,
                request.AuthenticatorCode.Replace(" ", string.Empty, StringComparison.Ordinal)))
        {
            throw Denied();
        }

        return await CreateTransitionAsync(
            StartTransitionKind,
            actorUserId,
            target.Id,
            actorSessionId,
            null,
            cancellationToken);
    }

    public async Task<FoundationImpersonationTokenResult> RedeemStartTransitionAsync(
        FoundationRedeemImpersonationTransitionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = RequirePrincipal();
        if (principal.HasClaim(claim => claim.Type == FoundationImpersonationClaimTypes.ImpersonationSessionId))
        {
            throw Denied();
        }

        var (actorUserId, actorSessionId) = await RequireCurrentSessionAsync(principal, cancellationToken);
        try
        {
            return await WithinGateAsync(async () =>
            {
                await using var transaction = await BeginTransactionAsync(cancellationToken);
                var transition = await ConsumeTransitionAsync(
                    request.TransitionToken,
                    StartTransitionKind,
                    actorUserId,
                    actorSessionId,
                    cancellationToken);
                var actor = await RequireUserAsync(transition.ActorUserId);
                var target = await RequireUserAsync(transition.EffectiveUserId);
                await RequirePolicyAsync(actor, target, cancellationToken);
                await EndExpiredSessionsAsync(cancellationToken);
                if (await db.ImpersonationSessions.AnyAsync(
                        item => item.EndedAtUtc == null &&
                                (item.ActorUserId == actor.Id || item.EffectiveUserId == target.Id),
                        cancellationToken))
                {
                    throw Denied();
                }

                var now = UtcNow();
                var impersonation = new FoundationImpersonationSession
                {
                    Id = Guid.NewGuid(),
                    ActorUserId = actor.Id,
                    EffectiveUserId = target.Id,
                    ActorSessionId = actorSessionId,
                    StartedAtUtc = now,
                    AbsoluteExpiresAtUtc = now.AddMinutes(30),
                    StartReason = FoundationImpersonationReasons.OperatorSupport,
                    CorrelationId = BoundedCorrelation(executionContext.CorrelationId)
                };
                db.ImpersonationSessions.Add(impersonation);
                await tokenService.RevokeSessionInCurrentUnitOfWorkAsync(
                    actorSessionId,
                    FoundationJwtTokenService.ImpersonationStartedReason,
                    executionContext.RemoteIpAddress,
                    cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                var token = await tokenService.IssueImpersonatedAsync(
                    target,
                    impersonation,
                    executionContext.RemoteIpAddress,
                    executionContext.UserAgent,
                    cancellationToken);
                var context = ToContext(impersonation);
                await (lifecycleNotifier ?? new DefaultFoundationImpersonationLifecycleNotifier())
                    .StartedAsync(context, cancellationToken);
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                }

                return new FoundationImpersonationTokenResult(token, context);
            }, cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw Denied();
        }
    }

    public async Task<FoundationImpersonationTransitionResult> CreateReturnTransitionAsync(
        CancellationToken cancellationToken = default)
    {
        var principal = RequirePrincipal();
        var (_, effectiveSessionId) = await RequireCurrentSessionAsync(principal, cancellationToken);
        var context = RequireImpersonationClaims(principal);
        var session = await RequireActiveSessionAsync(context, effectiveSessionId, cancellationToken);
        var actor = await RequireUserAsync(session.ActorUserId);
        var target = await RequireUserAsync(session.EffectiveUserId);
        await RequirePolicyAsync(actor, target, cancellationToken);
        return await CreateTransitionAsync(
            ReturnTransitionKind,
            actor.Id,
            target.Id,
            effectiveSessionId,
            session.Id,
            cancellationToken);
    }

    public async Task<FoundationImpersonationTokenResult> RedeemReturnTransitionAsync(
        FoundationRedeemImpersonationTransitionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = RequirePrincipal();
        var (_, effectiveSessionId) = await RequireCurrentSessionAsync(principal, cancellationToken);
        var claimed = RequireImpersonationClaims(principal);
        return await WithinGateAsync(async () =>
        {
            await using var transaction = await BeginTransactionAsync(cancellationToken);
            var transition = await ConsumeTransitionAsync(
                request.TransitionToken,
                ReturnTransitionKind,
                claimed.OriginalActorUserId,
                effectiveSessionId,
                cancellationToken);
            if (transition.ImpersonationSessionId != claimed.ImpersonationSessionId)
            {
                throw Denied();
            }

            var session = await RequireActiveSessionAsync(claimed, effectiveSessionId, cancellationToken);
            var actor = await RequireUserAsync(session.ActorUserId);
            var target = await RequireUserAsync(session.EffectiveUserId);
            await RequirePolicyAsync(actor, target, cancellationToken);
            await tokenService.RevokeSessionInCurrentUnitOfWorkAsync(
                effectiveSessionId,
                FoundationJwtTokenService.ImpersonationReturnedReason,
                executionContext.RemoteIpAddress,
                cancellationToken);
            session.EndedAtUtc = UtcNow();
            session.EndReason = FoundationImpersonationReasons.Returned;
            await db.SaveChangesAsync(cancellationToken);
            var token = await tokenService.IssueAsync(
                actor,
                executionContext.RemoteIpAddress,
                executionContext.UserAgent,
                cancellationToken);
            var context = ToContext(session);
            await (lifecycleNotifier ?? new DefaultFoundationImpersonationLifecycleNotifier())
                .EndedAsync(context, cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new FoundationImpersonationTokenResult(token, context);
        }, cancellationToken);
    }

    private async Task<FoundationImpersonationTransitionResult> CreateTransitionAsync(
        string kind,
        Guid actorUserId,
        Guid effectiveUserId,
        Guid boundSessionId,
        Guid? impersonationSessionId,
        CancellationToken cancellationToken)
    {
        var now = UtcNow();
        var prior = await db.ImpersonationTransitions
            .Where(item => item.ActorUserId == actorUserId &&
                           item.BoundSessionId == boundSessionId &&
                           item.Kind == kind &&
                           item.ConsumedAtUtc == null &&
                           item.ExpiresAtUtc > now)
            .ToListAsync(cancellationToken);
        foreach (var item in prior)
        {
            item.ConsumedAtUtc = now;
        }

        var plaintext = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        var transition = new FoundationImpersonationTransition
        {
            Id = Guid.NewGuid(),
            TokenHash = FoundationJwtTokenService.HashToken(plaintext),
            Kind = kind,
            ActorUserId = actorUserId,
            EffectiveUserId = effectiveUserId,
            BoundSessionId = boundSessionId,
            ImpersonationSessionId = impersonationSessionId,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddSeconds(60),
            CorrelationId = BoundedCorrelation(executionContext.CorrelationId)
        };
        db.ImpersonationTransitions.Add(transition);
        await db.SaveChangesAsync(cancellationToken);
        return new FoundationImpersonationTransitionResult(plaintext, transition.ExpiresAtUtc);
    }

    private async Task<FoundationImpersonationTransition> ConsumeTransitionAsync(
        string plaintext,
        string kind,
        Guid actorUserId,
        Guid boundSessionId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(plaintext) || plaintext.Length > 256)
        {
            throw Denied();
        }

        var now = UtcNow();
        var hash = FoundationJwtTokenService.HashToken(plaintext);
        if (db.Database.IsRelational())
        {
            var consumed = await db.ImpersonationTransitions
                .Where(item => item.TokenHash == hash &&
                               item.Kind == kind &&
                               item.ActorUserId == actorUserId &&
                               item.BoundSessionId == boundSessionId &&
                               item.ConsumedAtUtc == null &&
                               item.ExpiresAtUtc > now)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(item => item.ConsumedAtUtc, now),
                    cancellationToken);
            if (consumed != 1)
            {
                throw Denied();
            }

            return await db.ImpersonationTransitions.AsNoTracking()
                .SingleAsync(item => item.TokenHash == hash, cancellationToken);
        }

        var transition = await db.ImpersonationTransitions.SingleOrDefaultAsync(
            item => item.TokenHash == hash &&
                    item.Kind == kind &&
                    item.ActorUserId == actorUserId &&
                    item.BoundSessionId == boundSessionId,
            cancellationToken);
        if (transition is null || transition.ConsumedAtUtc is not null || transition.ExpiresAtUtc <= now)
        {
            throw Denied();
        }

        transition.ConsumedAtUtc = now;
        await db.SaveChangesAsync(cancellationToken);
        return transition;
    }

    private async Task RequirePolicyAsync(
        FoundationUser actor,
        FoundationUser target,
        CancellationToken cancellationToken)
    {
        if (actor.Id == target.Id ||
            !await IsEligibleAsync(actor, cancellationToken) ||
            !await IsEligibleAsync(target, cancellationToken) ||
            !await hostPolicy.CanImpersonateAsync(
                await SnapshotAsync(actor),
                await SnapshotAsync(target),
                cancellationToken))
        {
            throw Denied();
        }
    }

    private async Task<bool> IsEligibleAsync(FoundationUser user, CancellationToken cancellationToken) =>
        user.IsActive &&
        !user.IsDeleted &&
        user.EmailConfirmed &&
        !(user.LockoutEnd is { } lockoutEnd && lockoutEnd > timeProvider.GetUtcNow()) &&
        !await passwordChangeGate.IsPasswordChangeRequiredAsync(user, cancellationToken);

    private async Task<FoundationImpersonationPrincipalSnapshot> SnapshotAsync(FoundationUser user) =>
        new(
            user.Id,
            (await userManager.GetRolesAsync(user)).ToList(),
            user.IsActive,
            user.IsDeleted,
            user.EmailConfirmed,
            user.LockoutEnd is { } lockoutEnd && lockoutEnd > timeProvider.GetUtcNow());

    private async Task<FoundationImpersonationSession> RequireActiveSessionAsync(
        FoundationImpersonationContextDto claimed,
        Guid effectiveSessionId,
        CancellationToken cancellationToken)
    {
        var session = await db.ImpersonationSessions.SingleOrDefaultAsync(
            item => item.Id == claimed.ImpersonationSessionId,
            cancellationToken);
        if (session is null ||
            session.ActorUserId != claimed.OriginalActorUserId ||
            session.EffectiveUserId != claimed.EffectiveSubjectUserId ||
            session.EffectiveSessionId != effectiveSessionId ||
            session.EndedAtUtc is not null ||
            session.AbsoluteExpiresAtUtc <= UtcNow())
        {
            throw Denied();
        }

        return session;
    }

    private async Task EndExpiredSessionsAsync(CancellationToken cancellationToken)
    {
        var now = UtcNow();
        var expired = await db.ImpersonationSessions
            .Where(item => item.EndedAtUtc == null && item.AbsoluteExpiresAtUtc <= now)
            .ToListAsync(cancellationToken);
        foreach (var item in expired)
        {
            item.EndedAtUtc = now;
            item.EndReason = FoundationImpersonationReasons.Expired;
            await (lifecycleNotifier ?? new DefaultFoundationImpersonationLifecycleNotifier())
                .EndedAsync(ToContext(item), cancellationToken);
        }

        if (expired.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private ClaimsPrincipal RequirePrincipal()
    {
        var principal = httpContextAccessor.HttpContext?.User;
        return principal?.Identity?.IsAuthenticated == true ? principal : throw Denied();
    }

    private async Task<(Guid UserId, Guid SessionId)> RequireCurrentSessionAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(
                principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub"),
                out var userId) ||
            !Guid.TryParse(
                principal.FindFirstValue(FoundationJwtTokenService.SessionIdClaimType),
                out var sessionId) ||
            !DateTime.TryParse(
                principal.FindFirstValue(FoundationJwtTokenService.SessionExpiresAtClaimType),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var sessionExpiresAtUtc) ||
            !await tokenService.IsSessionCurrentAsync(
                userId,
                sessionId,
                sessionExpiresAtUtc,
                cancellationToken) ||
            !await tokenService.AreImpersonationClaimsCurrentAsync(
                principal,
                userId,
                sessionId,
                cancellationToken))
        {
            throw Denied();
        }

        return (userId, sessionId);
    }

    private static FoundationImpersonationContextDto RequireImpersonationClaims(ClaimsPrincipal principal)
    {
        if (!Guid.TryParse(principal.FindFirstValue(FoundationImpersonationClaimTypes.OriginalActorUserId), out var actor) ||
            !Guid.TryParse(principal.FindFirstValue(FoundationImpersonationClaimTypes.EffectiveSubjectUserId), out var effective) ||
            !Guid.TryParse(principal.FindFirstValue(FoundationImpersonationClaimTypes.ImpersonationSessionId), out var session))
        {
            throw Denied();
        }

        return new FoundationImpersonationContextDto(
            actor,
            effective,
            session,
            DateTime.MinValue,
            DateTime.MinValue,
            FoundationImpersonationReasons.OperatorSupport,
            null,
            null);
    }

    private async Task<FoundationUser> RequireUserAsync(Guid userId) =>
        await userManager.FindByIdAsync(userId.ToString("D")) ?? throw Denied();

    private async Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken cancellationToken) =>
        db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;

    private async Task<T> WithinGateAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        if (db.Database.IsRelational())
        {
            return await action();
        }

        await NonRelationalGate.WaitAsync(cancellationToken);
        try
        {
            return await action();
        }
        finally
        {
            NonRelationalGate.Release();
        }
    }

    private DateTime UtcNow() => timeProvider.GetUtcNow().UtcDateTime;

    private static string? BoundedCorrelation(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(128, value.Trim().Length)];

    private static UnauthorizedAccessException Denied() =>
        new("Impersonation is not currently available.");

    internal static FoundationImpersonationContextDto ToContext(FoundationImpersonationSession session) =>
        new(
            session.ActorUserId,
            session.EffectiveUserId,
            session.Id,
            session.StartedAtUtc,
            session.AbsoluteExpiresAtUtc,
            session.StartReason,
            session.EndReason,
            session.CorrelationId);
}
