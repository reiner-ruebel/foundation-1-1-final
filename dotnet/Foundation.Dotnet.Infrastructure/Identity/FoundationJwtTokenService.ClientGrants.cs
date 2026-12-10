using Foundation.Dotnet.Application.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Data;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed partial class FoundationJwtTokenService
{
    public const string TokenPurposeClaimType = "foundation_token_purpose";
    private static readonly SemaphoreSlim NonRelationalRefreshGate = new(1, 1);
    private DateTime UtcNow => (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
    public static string ClientAudience(string audience) => audience + ".client";

    public async Task<bool> IsClientEligibleAsync(Guid userId, CancellationToken cancellationToken = default) =>
        options.Value.Jwt.ClientGrantsEnabled && clientGrantPolicy is not null &&
        await clientGrantPolicy.ResolveAsync(userId, cancellationToken) is { CompanyId: var companyId } &&
        companyId != Guid.Empty;

    public Task<TokenResultDto> IssueClientAsync(FoundationUser user, string? remoteIpAddress, string? userAgent,
        CancellationToken cancellationToken = default) =>
        IssueForPurposeAsync(user, FoundationTokenPurposes.Client, remoteIpAddress, userAgent, cancellationToken);

    public Task<TokenResultDto> RefreshClientAsync(string refreshToken, string? remoteIpAddress, string? userAgent,
        CancellationToken cancellationToken = default) =>
        RefreshForPurposeAsync(refreshToken, FoundationTokenPurposes.Client, remoteIpAddress, userAgent, cancellationToken);

    /// <summary>
    /// Explicit host compatibility path. It issues a new short-lived access token
    /// against the existing client session without replacing its refresh credential.
    /// The host policy must still admit the same current user and company.
    /// </summary>
    public async Task<TokenResultDto> RefreshReusableClientAsync(string refreshToken,
        string? remoteIpAddress, string? userAgent, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken) || !options.Value.Jwt.ClientGrantsEnabled)
            throw new UnauthorizedAccessException("Invalid refresh token.");

        var now = UtcNow;
        var hash = HashToken(refreshToken);
        var token = await db.RefreshTokens.Include(item => item.User)
            .FirstOrDefaultAsync(item => item.TokenHash == hash, cancellationToken);
        if (token is null) throw new UnauthorizedAccessException("Invalid refresh token.");
        await db.Entry(token).ReloadAsync(cancellationToken);
        if (token.Purpose != FoundationTokenPurposes.Client)
            throw new UnauthorizedAccessException("Invalid refresh token.");
        if (IsReusedReplacedToken(token, now))
        {
            await RejectReuseAsync(token.UserId, remoteIpAddress, userAgent, now, cancellationToken);
            throw new UnauthorizedAccessException("Invalid refresh token.");
        }
        if (token.User is null || !token.IsActive(now) || token.User.IsDeleted || !token.User.IsActive ||
            token.User.EmailChangePendingAtUtc is not null || token.ImpersonationSessionId is not null ||
            !await IsGrantFamilyCurrentAsync(token, cancellationToken))
            throw new UnauthorizedAccessException("Invalid refresh token.");
        if (passwordChangeGate is not null &&
            await passwordChangeGate.IsPasswordChangeRequiredAsync(token.User, cancellationToken))
        {
            await RevokeAllRefreshTokensForUserAsync(token.UserId, PasswordChangeRequiredReason,
                remoteIpAddress, now, cancellationToken);
            throw new UnauthorizedAccessException("Invalid refresh token.");
        }

        var eligibility = clientGrantPolicy is null ? null :
            await clientGrantPolicy.ResolveAsync(token.UserId, cancellationToken);
        if (eligibility is null || eligibility.CompanyId == Guid.Empty ||
            token.ClientCompanyId != eligibility.CompanyId)
            throw new UnauthorizedAccessException("Invalid refresh token.");

        // The original absolute grant deadline never slides on a refresh.
        var sessionExpires = TreatStoredUtcAsUtc(token.ExpiresAtUtc);
        var accessMinutes = Math.Min(Math.Max(1, options.Value.Jwt.AccessTokenLifetimeMinutes),
            Math.Max(1, options.Value.Jwt.ClientAccessTokenLifetimeMinutes));
        var accessExpires = MinExpiry(now.AddMinutes(accessMinutes), sessionExpires);
        var access = await CreateAccessTokenAsync(token.User, token.Id, accessExpires, sessionExpires,
            cancellationToken, purpose: FoundationTokenPurposes.Client, clientCompanyId: token.ClientCompanyId);
        logger.LogInformation("Reusable client refresh accepted for user {UserId} grant {GrantId}",
            token.UserId, token.GrantRootId ?? token.Id);
        return new(access, refreshToken, accessExpires, sessionExpires, SessionExpiresAtUtc: sessionExpires);
    }

    private async Task<TokenResultDto> IssueForPurposeAsync(FoundationUser user, string purpose,
        string? remoteIpAddress, string? userAgent, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.IsRelational() && db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;
        await RequireCurrentIssuableIdentityAsync(user, cancellationToken);
        if (passwordChangeGate is not null &&
            await passwordChangeGate.IsPasswordChangeRequiredAsync(user, cancellationToken))
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");

        var now = UtcNow;
        var roles = await userManager.GetRolesAsync(user);
        Guid? clientCompanyId = null;
        var sessionExpires = now.AddMinutes(ResolveSessionLifetimeMinutes(roles));
        var accessMinutes = Math.Max(1, options.Value.Jwt.AccessTokenLifetimeMinutes);
        if (purpose == FoundationTokenPurposes.Client)
        {
            if (!options.Value.Jwt.ClientGrantsEnabled)
                throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
            var eligibility = clientGrantPolicy is null ? null :
                await clientGrantPolicy.ResolveAsync(user.Id, cancellationToken);
            if (eligibility is null || eligibility.CompanyId == Guid.Empty || user.IsDeleted || !user.IsActive)
                throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
            clientCompanyId = eligibility.CompanyId;
            sessionExpires = now.AddDays(Math.Max(1, options.Value.Jwt.RefreshTokenLifetimeDays));
            accessMinutes = Math.Min(accessMinutes, Math.Max(1, options.Value.Jwt.ClientAccessTokenLifetimeMinutes));
        }
        var accessExpires = MinExpiry(now.AddMinutes(accessMinutes), sessionExpires);
        var refresh = CreateRefreshToken();
        var session = new FoundationRefreshToken
        {
            Id = Guid.NewGuid(), UserId = user.Id, TokenHash = HashToken(refresh),
            Purpose = purpose, ClientCompanyId = clientCompanyId, CreatedAtUtc = now,
            ExpiresAtUtc = sessionExpires, CreatedByIp = remoteIpAddress, UserAgent = userAgent
        };
        var access = await CreateAccessTokenAsync(user, session.Id, accessExpires, sessionExpires,
            cancellationToken, purpose: purpose, clientCompanyId: clientCompanyId);
        session.GrantRootId = session.Id;
        db.RefreshTokens.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return new(access, refresh, accessExpires, sessionExpires, SessionExpiresAtUtc: sessionExpires);
    }

    private async Task RequireCurrentIssuableIdentityAsync(
        FoundationUser supplied, CancellationToken cancellationToken)
    {
        var current = await db.Users.AsNoTracking()
            .Where(item => item.Id == supplied.Id)
            .Select(item => new
            {
                item.IsActive, item.IsDeleted, item.EmailChangePendingAtUtc,
                item.NormalAccessTokenVersion, item.SecurityStamp
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (current is null || !current.IsActive || current.IsDeleted ||
            current.EmailChangePendingAtUtc is not null ||
            !string.Equals(current.NormalAccessTokenVersion, supplied.NormalAccessTokenVersion, StringComparison.Ordinal) ||
            !string.Equals(current.SecurityStamp, supplied.SecurityStamp, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
    }

    private async Task<TokenResultDto> RefreshForPurposeAsync(string refreshToken, string expectedPurpose,
        string? remoteIpAddress, string? userAgent, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) throw new UnauthorizedAccessException("Invalid refresh token.");
        if (expectedPurpose == FoundationTokenPurposes.Client && !options.Value.Jwt.ClientGrantsEnabled)
            throw new UnauthorizedAccessException("Invalid refresh token.");
        var relational = db.Database.IsRelational();
        if (!relational) await NonRelationalRefreshGate.WaitAsync(cancellationToken);
        try
        {
            var now = UtcNow;
            var hash = HashToken(refreshToken);
            var token = await db.RefreshTokens.Include(item => item.User)
                .FirstOrDefaultAsync(item => item.TokenHash == hash, cancellationToken);
            if (token is null) throw new UnauthorizedAccessException("Invalid refresh token.");
            // A long-lived scope may already track the row; authorization uses persisted state.
            await db.Entry(token).ReloadAsync(cancellationToken);
            if (token.Purpose != expectedPurpose) throw new UnauthorizedAccessException("Invalid refresh token.");
            if (IsReusedReplacedToken(token, now))
            {
                await RejectReuseAsync(token.UserId, remoteIpAddress, userAgent, now, cancellationToken);
                throw new UnauthorizedAccessException("Invalid refresh token.");
            }
            if (token.User is null || !token.IsActive(now) || token.User.IsDeleted || !token.User.IsActive ||
                token.User.EmailChangePendingAtUtc is not null ||
                !await IsGrantFamilyCurrentAsync(token, cancellationToken))
                throw new UnauthorizedAccessException("Invalid refresh token.");
            if (passwordChangeGate is not null &&
                await passwordChangeGate.IsPasswordChangeRequiredAsync(token.User, cancellationToken))
            {
                await RevokeAllRefreshTokensForUserAsync(token.UserId, PasswordChangeRequiredReason,
                    remoteIpAddress, now, cancellationToken);
                throw new UnauthorizedAccessException("Invalid refresh token.");
            }

            var roles = await userManager.GetRolesAsync(token.User);
            var sessionExpires = MinExpiry(TreatStoredUtcAsUtc(token.ExpiresAtUtc),
                now.AddMinutes(ResolveSessionLifetimeMinutes(roles)));
            var accessMinutes = Math.Max(1, options.Value.Jwt.AccessTokenLifetimeMinutes);
            if (expectedPurpose == FoundationTokenPurposes.Client)
            {
                var eligibility = clientGrantPolicy is null ? null :
                    await clientGrantPolicy.ResolveAsync(token.UserId, cancellationToken);
                if (eligibility is null || token.ClientCompanyId != eligibility.CompanyId ||
                    token.ClientCompanyId == Guid.Empty || token.ImpersonationSessionId is not null)
                    throw new UnauthorizedAccessException("Invalid refresh token.");
                // Never slide the original grant deadline or rebind it to another company.
                sessionExpires = MinExpiry(TreatStoredUtcAsUtc(token.ExpiresAtUtc),
                    now.AddDays(Math.Max(1, options.Value.Jwt.RefreshTokenLifetimeDays)));
                accessMinutes = Math.Min(accessMinutes, Math.Max(1, options.Value.Jwt.ClientAccessTokenLifetimeMinutes));
            }
            var impersonation = token.ImpersonationSessionId is null ? null :
                await GetValidImpersonationSessionAsync(token.ImpersonationSessionId.Value,
                    token.UserId, token.Id, cancellationToken);
            if (impersonation is not null) sessionExpires = MinExpiry(sessionExpires, impersonation.AbsoluteExpiresAtUtc);

            var replacement = CreateRefreshToken();
            var replacementHash = HashToken(replacement);
            var grantRootId = token.GrantRootId ?? token.Id;
            await using var transaction = relational ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
            FoundationRefreshToken? next = null;
            var transactionClosed = false;
            try
            {
                if (relational)
                {
                    var claimed = await db.RefreshTokens.Where(item => item.Id == token.Id &&
                            item.UserId == token.UserId && item.ClientCompanyId == token.ClientCompanyId &&
                        item.Purpose == expectedPurpose && item.RevokedAtUtc == null && item.ExpiresAtUtc > now &&
                        db.RefreshTokens.Any(root => root.Id == grantRootId && root.UserId == token.UserId &&
                            root.GrantRevokedAtUtc == null))
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(item => item.RevokedAtUtc, now)
                            .SetProperty(item => item.RevokedByIp, remoteIpAddress)
                            .SetProperty(item => item.ReasonRevoked, ReplacedReason)
                            .SetProperty(item => item.ReplacedByTokenHash, replacementHash), cancellationToken);
                    if (claimed != 1)
                    {
                        await transaction!.RollbackAsync(cancellationToken);
                        await transaction.DisposeAsync();
                        transactionClosed = true;
                        await db.Entry(token).ReloadAsync(cancellationToken);
                        if (IsReusedReplacedToken(token, now))
                            await RejectReuseAsync(token.UserId, remoteIpAddress, userAgent, now, cancellationToken);
                        throw new UnauthorizedAccessException("Invalid refresh token.");
                    }
                    // Preserve an authenticated activity extension that committed before our claim.
                    await db.Entry(token).ReloadAsync(cancellationToken);
                    sessionExpires = MinExpiry(TreatStoredUtcAsUtc(token.ExpiresAtUtc),
                        expectedPurpose == FoundationTokenPurposes.Client
                            ? now.AddDays(Math.Max(1, options.Value.Jwt.RefreshTokenLifetimeDays))
                            : now.AddMinutes(ResolveSessionLifetimeMinutes(roles)));
                    if (impersonation is not null)
                        sessionExpires = MinExpiry(sessionExpires, impersonation.AbsoluteExpiresAtUtc);
                }
                token.RevokedAtUtc = now;
                token.RevokedByIp = remoteIpAddress;
                token.ReasonRevoked = ReplacedReason;
                token.ReplacedByTokenHash = replacementHash;
                if (relational) db.Entry(token).State = EntityState.Unchanged;
                next = new FoundationRefreshToken
                {
                    Id = Guid.NewGuid(), UserId = token.UserId, TokenHash = replacementHash,
                    Purpose = token.Purpose, ClientCompanyId = token.ClientCompanyId,
                    GrantRootId = grantRootId,
                    CreatedAtUtc = now, ExpiresAtUtc = sessionExpires, CreatedByIp = remoteIpAddress,
                    UserAgent = userAgent, ImpersonationSessionId = token.ImpersonationSessionId
                };
                db.RefreshTokens.Add(next);
                if (impersonation is not null) impersonation.EffectiveSessionId = next.Id;
                var accessExpires = MinExpiry(now.AddMinutes(accessMinutes), sessionExpires);
                var access = await CreateAccessTokenAsync(token.User, next.Id, accessExpires, sessionExpires,
                    cancellationToken, impersonation, token.Purpose, token.ClientCompanyId);
                await db.SaveChangesAsync(cancellationToken);
                if (transaction is not null) await transaction.CommitAsync(cancellationToken);
                transactionClosed = true;
                return new(access, replacement, accessExpires, sessionExpires, SessionExpiresAtUtc: sessionExpires);
            }
            catch
            {
                if (transaction is not null && !transactionClosed)
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    await transaction.DisposeAsync();
                }
                if (next is not null) db.Entry(next).State = EntityState.Detached;
                await db.Entry(token).ReloadAsync(CancellationToken.None);
                if (impersonation is not null) await db.Entry(impersonation).ReloadAsync(CancellationToken.None);
                throw;
            }
        }
        finally
        {
            if (!relational) NonRelationalRefreshGate.Release();
        }
    }

    private async Task RejectReuseAsync(Guid userId, string? remoteIp, string? userAgent, DateTime now,
        CancellationToken cancellationToken)
    {
        await RevokeAllRefreshTokensForUserAsync(userId, ReuseCascadeRevokedReason, remoteIp, now, cancellationToken);
        MarkRefreshTokenReuseDetected(userId, remoteIp, userAgent);
    }
}
