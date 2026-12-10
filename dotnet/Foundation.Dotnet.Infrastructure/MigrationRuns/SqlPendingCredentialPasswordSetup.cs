using System.Data;
using System.Security.Cryptography;
using Foundation.Dotnet.Application.MigrationRuns;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// Unwired server-side migration password setup. A valid claim enters the
/// existing required-MFA enrollment path; it never returns an application
/// token. Do not register an HTTP caller before the restricted proof source,
/// public error behavior and D-REL-232 policy have been reviewed.
/// </summary>
public sealed class SqlPendingCredentialPasswordSetup(
    FoundationDbContext db,
    UserManager<FoundationUser> userManager,
    IOptions<FoundationIdentityOptions> identityOptions,
    TimeProvider? timeProvider = null)
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;

    public async Task<IdentityResult?> TryCompleteAsync(
        string? claimToken,
        string? newPassword,
        CancellationToken cancellationToken = default)
    {
        if (claimToken is null || claimToken.Length != 43 ||
            claimToken.Any(character => !char.IsAsciiLetterOrDigit(character) &&
                character is not ('-' or '_')) ||
            string.IsNullOrEmpty(newPassword) || newPassword.Length > 1024)
            return null;

        byte[] tokenBytes;
        try
        {
            tokenBytes = Convert.FromBase64String(
                claimToken.Replace('-', '+').Replace('_', '/') + "=");
        }
        catch (FormatException) { return null; }
        if (tokenBytes.Length != 32)
        {
            CryptographicOperations.ZeroMemory(tokenBytes);
            return null;
        }

        try
        {
            var candidateHashBytes = SHA256.HashData(tokenBytes);
            try
            {
                var candidateHash = Convert.ToHexString(candidateHashBytes);
                var now = clock.GetUtcNow().UtcDateTime;
                await using var transaction = await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, cancellationToken);
                var candidates = await db.Users
                    .Where(user => user.PendingCredentialClaimTokenHash == candidateHash)
                    .Take(2)
                    .ToArrayAsync(cancellationToken);
                if (candidates.Length != 1) return null;
                var user = candidates[0];
                if (user.PendingCredentialClaimTokenHash is not { Length: 64 } storedHash)
                    return null;
                byte[] storedHashBytes;
                try { storedHashBytes = Convert.FromHexString(storedHash); }
                catch (FormatException) { return null; }
                try
                {
                    if (!CryptographicOperations.FixedTimeEquals(candidateHashBytes, storedHashBytes))
                        return null;
                }
                finally { CryptographicOperations.ZeroMemory(storedHashBytes); }

                if (!await IsEligibleAsync(user, now, cancellationToken)) return null;
                var roleNames = await db.UserRoles.AsNoTracking()
                    .Where(item => item.UserId == user.Id)
                    .Join(db.Roles.AsNoTracking(), assignment => assignment.RoleId,
                        role => role.Id, (_, role) => role.Name ?? role.NormalizedName ?? string.Empty)
                    .ToArrayAsync(cancellationToken);
                var policyErrors = FoundationPasswordPolicy.Validate(newPassword,
                    FoundationPasswordPolicy.RequiresStrongerPolicy(roleNames, identityOptions.Value.Password),
                    identityOptions.Value.Password);
                if (policyErrors.Count != 0)
                    return IdentityResult.Failed(policyErrors.Select(error => new IdentityError
                    {
                        Code = "FoundationPasswordPolicy", Description = error
                    }).ToArray());
                var passwordResult = await userManager.AddPasswordAsync(user, newPassword);
                if (!passwordResult.Succeeded)
                {
                    db.ChangeTracker.Clear();
                    return passwordResult;
                }

                user.IsActive = true;
                user.TwoFactorRequired = true;
                user.TwoFactorRequiredAtUtc ??= now;
                user.TwoFactorEnabled = false;
                user.PasswordChangeRequired = false;
                user.PasswordPolicyConfirmedAtUtc = now;
                user.NormalAccessTokenVersion = Guid.NewGuid().ToString("N");
                user.LockoutEnabled = userManager.Options.Lockout.AllowedForNewUsers;
                user.UpdatedAtUtc = now;
                user.ClearPendingCredentialProof();
                var completed = await userManager.UpdateAsync(user);
                if (!completed.Succeeded)
                {
                    db.ChangeTracker.Clear();
                    return completed;
                }
                await transaction.CommitAsync(cancellationToken);
                return IdentityResult.Success;
            }
            finally { CryptographicOperations.ZeroMemory(candidateHashBytes); }
        }
        finally { CryptographicOperations.ZeroMemory(tokenBytes); }
    }

    private async Task<bool> IsEligibleAsync(
        FoundationUser user, DateTime now, CancellationToken cancellationToken)
    {
        if (!user.PendingCredentialProofEligible || user.IsActive || user.IsDeleted ||
            !string.Equals(identityOptions.Value.TwoFactor.TotpHashMode, "Sha512",
                StringComparison.OrdinalIgnoreCase) ||
            user.DeletedAtUtc is not null || user.DeletedByUserId is not null ||
            user.PendingImportProfileEditedAtUtc is not null || user.EmailChangePendingAtUtc is not null ||
            !user.EmailConfirmed || user.PasswordHash is not null ||
            !user.TwoFactorRequired || user.TwoFactorRequiredAtUtc is null || user.TwoFactorEnabled ||
            user.TwoFactorEnrollmentCompletedAtUtc is not null ||
            user.PendingCredentialClaimRunId is null ||
            user.PendingCredentialClaimOtpStep is null ||
            user.PendingCredentialClaimExpiresAtUtc is null ||
            user.PendingCredentialClaimExpiresAtUtc <= now ||
            user.PendingCredentialClaimExpiresAtUtc > now.AddMinutes(10) ||
            user.InvitationSentAtUtc is not null || user.InvitationAcceptedAtUtc is not null ||
            user.ActivationExpiresAtUtc is not null || user.ActivationRevokedAtUtc is not null ||
            user.InvitationDeliveryMessageId is not null ||
            user.PasswordChangeRequired || user.PasswordPolicyConfirmedAtUtc is not null ||
            user.NormalAccessTokenVersion is not null ||
            user.SecurityStamp is not null || user.PhoneNumber is not null ||
            user.PhoneNumberConfirmed || user.LockoutEnabled ||
            user.LockoutEnd is not null || user.AccessFailedCount != 0 ||
            (identityOptions.Value.TwoFactor.BypassForSeedAdmin &&
             string.Equals(user.UserName, identityOptions.Value.Seed.AdminUserName,
                 StringComparison.OrdinalIgnoreCase)))
            return false;

        if (await db.UserTokens.AsNoTracking().AnyAsync(item => item.UserId == user.Id, cancellationToken) ||
            await db.UserLogins.AsNoTracking().AnyAsync(item => item.UserId == user.Id, cancellationToken) ||
            await db.UserClaims.AsNoTracking().AnyAsync(item => item.UserId == user.Id, cancellationToken) ||
            await db.UserPermissions.AsNoTracking().AnyAsync(item => item.UserId == user.Id, cancellationToken) ||
            await db.RefreshTokens.AsNoTracking().AnyAsync(item => item.UserId == user.Id, cancellationToken))
            return false;

        var reference = user.Id.ToString("N");
        var hasRun = await db.MigrationCrosswalks.AsNoTracking().AnyAsync(item =>
            item.MigrationRunId == user.PendingCredentialClaimRunId &&
            item.EntityKind == SqlPendingIdentityImportService.PendingIdentityUserEntityKind &&
            item.CounterpartReference == reference &&
            item.MigrationRun.State == MigrationRunState.Completed,
            cancellationToken);
        if (!hasRun) return false;

        var roleAssignments = await db.UserRoles.AsNoTracking()
            .CountAsync(item => item.UserId == user.Id, cancellationToken);
        var roles = await db.UserRoles.AsNoTracking().Where(item => item.UserId == user.Id)
            .Join(db.Roles.AsNoTracking(), assignment => assignment.RoleId,
                role => role.Id, (_, role) => role)
            .ToArrayAsync(cancellationToken);
        if (roles.Length == 0 || roles.Length != roleAssignments ||
            roles.Any(role => !role.IsActive || role.IsDeleted ||
                string.IsNullOrWhiteSpace(role.Name))) return false;

        var companyAssignments = await db.UserCompanies.AsNoTracking()
            .CountAsync(item => item.UserId == user.Id, cancellationToken);
        var companies = await db.UserCompanies.AsNoTracking()
            .Where(item => item.UserId == user.Id)
            .Join(db.Companies.AsNoTracking(), assignment => assignment.CompanyId,
                company => company.Id, (assignment, company) => new
                { assignment.IsDefault, company.Id, company.IsActive, company.IsDeleted, company.Kind })
            .ToArrayAsync(cancellationToken);
        return companies.Length > 0 && companies.Length == companyAssignments &&
            companies.Count(item => item.IsDefault) == 1 &&
            companies.Count(item => item.IsDefault && item.Id == user.DefaultCompanyId) == 1 &&
            companies.All(item => item.IsActive && !item.IsDeleted &&
                item.Kind == FoundationCompanyNodeKind.Company);
    }
}
