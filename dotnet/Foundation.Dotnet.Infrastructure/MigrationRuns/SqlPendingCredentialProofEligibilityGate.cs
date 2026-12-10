using Foundation.Dotnet.Application.MigrationRuns;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

public sealed class SqlPendingCredentialProofEligibilityGate(FoundationDbContext db)
    : IPendingCredentialProofEligibilityGate
{
    public async Task<Guid?> FindEligibleTargetAsync(
        Guid migrationRunId,
        string opaqueSourceReference,
        CancellationToken cancellationToken = default)
    {
        if (migrationRunId == Guid.Empty || string.IsNullOrWhiteSpace(opaqueSourceReference))
            return null;

        var crosswalks = await db.MigrationCrosswalks.AsNoTracking()
            .Where(item => item.MigrationRunId == migrationRunId &&
                item.EntityKind == SqlPendingIdentityImportService.PendingIdentityUserEntityKind &&
                item.OpaqueReference == opaqueSourceReference &&
                item.MigrationRun.State == MigrationRunState.Completed)
            .Select(item => item.CounterpartReference)
            .Take(2)
            .ToArrayAsync(cancellationToken);
        if (crosswalks.Length != 1 ||
            !Guid.TryParseExact(crosswalks[0], "N", out var targetId))
            return null;

        var targetReference = targetId.ToString("N");
        var targetCrosswalkCount = await db.MigrationCrosswalks.AsNoTracking()
            .CountAsync(item => item.MigrationRunId == migrationRunId &&
                item.EntityKind == SqlPendingIdentityImportService.PendingIdentityUserEntityKind &&
                item.CounterpartReference == targetReference, cancellationToken);
        if (targetCrosswalkCount != 1) return null;

        var user = await db.Users.AsNoTracking()
            .Where(item => item.Id == targetId)
            .Select(item => new
            {
                item.PendingCredentialProofEligible,
                item.IsActive,
                item.IsDeleted,
                item.DeletedAtUtc,
                item.DeletedByUserId,
                item.PendingImportProfileEditedAtUtc,
                item.EmailChangePendingAtUtc,
                item.EmailConfirmed,
                item.PasswordHash,
                item.PhoneNumber,
                item.PhoneNumberConfirmed,
                item.SecurityStamp,
                item.ConcurrencyStamp,
                item.PendingCredentialAttemptCount,
                item.PendingCredentialAttemptRunId,
                item.TwoFactorRequired,
                item.TwoFactorRequiredAtUtc,
                item.TwoFactorEnabled,
                item.TwoFactorEnrollmentCompletedAtUtc,
                item.LockoutEnabled,
                item.LockoutEnd,
                item.AccessFailedCount,
                item.InvitationSentAtUtc,
                item.InvitationAcceptedAtUtc,
                item.ActivationExpiresAtUtc,
                item.ActivationRevokedAtUtc,
                item.InvitationDeliveryMessageId,
                item.PasswordChangeRequired,
                item.PasswordPolicyConfirmedAtUtc,
                item.NormalAccessTokenVersion
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null || !user.PendingCredentialProofEligible || user.IsActive || user.IsDeleted ||
            user.DeletedAtUtc is not null || user.DeletedByUserId is not null ||
            user.PendingImportProfileEditedAtUtc is not null || user.EmailChangePendingAtUtc is not null ||
            !user.EmailConfirmed || !string.IsNullOrEmpty(user.PasswordHash) ||
            !string.IsNullOrEmpty(user.PhoneNumber) || user.PhoneNumberConfirmed ||
            !string.IsNullOrEmpty(user.SecurityStamp) ||
            user.PendingCredentialAttemptCount < 0 ||
            (user.PendingCredentialAttemptCount == 0 &&
                (user.ConcurrencyStamp is not null || user.PendingCredentialAttemptRunId is not null)) ||
            (user.PendingCredentialAttemptCount > 0 &&
                (user.ConcurrencyStamp is null ||
                    user.PendingCredentialAttemptRunId != migrationRunId)) ||
            !user.TwoFactorRequired || user.TwoFactorRequiredAtUtc is null || user.TwoFactorEnabled ||
            user.TwoFactorEnrollmentCompletedAtUtc is not null || user.LockoutEnabled ||
            user.LockoutEnd is not null || user.AccessFailedCount != 0 ||
            user.InvitationSentAtUtc is not null || user.InvitationAcceptedAtUtc is not null ||
            user.ActivationExpiresAtUtc is not null || user.ActivationRevokedAtUtc is not null ||
            user.InvitationDeliveryMessageId is not null || user.PasswordChangeRequired ||
            user.PasswordPolicyConfirmedAtUtc is not null || user.NormalAccessTokenVersion is not null)
            return null;

        return targetId;
    }
}
