using System.Data;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// Unwired migration-only admission before expensive v10 hash verification.
/// A charged attempt survives process failure; an expired lease permits only
/// another charged attempt. Unknown-login ingress control remains separate.
/// </summary>
internal sealed class SqlPendingCredentialProofAttemptAdmission(
    FoundationDbContext db, TimeProvider? timeProvider = null)
{
    private static readonly TimeSpan MaximumLeaseLifetime = TimeSpan.FromMinutes(10);
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;

    internal async Task<PendingCredentialProofAttemptLease?> TryBeginAsync(
        Guid migrationRunId,
        string opaqueSourceReference,
        int maximumAttempts,
        TimeSpan leaseLifetime,
        CancellationToken cancellationToken = default)
    {
        if (migrationRunId == Guid.Empty || string.IsNullOrWhiteSpace(opaqueSourceReference) ||
            maximumAttempts is < 1 or > 10 || leaseLifetime <= TimeSpan.Zero ||
            leaseLifetime > MaximumLeaseLifetime)
            return null;

        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.Add(leaseLifetime);
        var token = Guid.NewGuid();
        var concurrencyStamp = Guid.NewGuid().ToString("N");
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            var targetId = await new SqlPendingCredentialProofEligibilityGate(db)
                .FindEligibleTargetAsync(migrationRunId, opaqueSourceReference, cancellationToken);
            if (targetId is null) return null;

            var updated = await db.Users
                .Where(user => user.Id == targetId && user.PendingCredentialProofEligible &&
                    !user.IsActive && !user.IsDeleted && user.DeletedAtUtc == null &&
                    user.DeletedByUserId == null && user.PendingImportProfileEditedAtUtc == null &&
                    user.EmailChangePendingAtUtc == null && user.EmailConfirmed &&
                    user.PasswordHash == null && user.SecurityStamp == null &&
                    user.PhoneNumber == null && !user.PhoneNumberConfirmed &&
                    ((user.PendingCredentialAttemptCount == 0 && user.ConcurrencyStamp == null &&
                        user.PendingCredentialAttemptRunId == null) ||
                     (user.PendingCredentialAttemptCount > 0 && user.ConcurrencyStamp != null &&
                        user.PendingCredentialAttemptRunId == migrationRunId)) &&
                    user.TwoFactorRequired &&
                    user.TwoFactorRequiredAtUtc != null && !user.TwoFactorEnabled &&
                    user.TwoFactorEnrollmentCompletedAtUtc == null && !user.LockoutEnabled &&
                    user.LockoutEnd == null && user.AccessFailedCount == 0 &&
                    user.InvitationSentAtUtc == null && user.InvitationAcceptedAtUtc == null &&
                    user.ActivationExpiresAtUtc == null && user.ActivationRevokedAtUtc == null &&
                    user.InvitationDeliveryMessageId == null && !user.PasswordChangeRequired &&
                    user.PasswordPolicyConfirmedAtUtc == null && user.NormalAccessTokenVersion == null &&
                    user.PendingCredentialAttemptCount >= 0 &&
                    user.PendingCredentialAttemptCount < maximumAttempts &&
                    ((user.PendingCredentialAttemptLeaseToken == null &&
                        user.PendingCredentialAttemptLeaseExpiresAtUtc == null) ||
                     (user.PendingCredentialAttemptLeaseToken != null &&
                        user.PendingCredentialAttemptLeaseExpiresAtUtc <= now)))
                // Retain the run and last accepted OTP step when retiring an expired claim.
                .Where(user =>
                    ((user.PendingCredentialClaimRunId == null && user.PendingCredentialClaimOtpStep == null) ||
                     (user.PendingCredentialClaimRunId == migrationRunId &&
                        user.PendingCredentialClaimOtpStep >= 0 && user.PendingCredentialAttemptCount > 0)) &&
                    ((user.PendingCredentialClaimTokenHash == null && user.PendingCredentialClaimExpiresAtUtc == null) ||
                     (user.PendingCredentialClaimRunId == migrationRunId &&
                        user.PendingCredentialClaimTokenHash != null && user.PendingCredentialClaimTokenHash.Length == 64 &&
                        user.PendingCredentialClaimExpiresAtUtc <= now &&
                        user.PendingCredentialAttemptLeaseToken == null && user.PendingCredentialAttemptLeaseExpiresAtUtc == null)))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(user => user.PendingCredentialAttemptCount,
                        user => user.PendingCredentialAttemptCount + 1)
                    .SetProperty(user => user.PendingCredentialAttemptRunId, migrationRunId)
                    .SetProperty(user => user.PendingCredentialAttemptLeaseToken, token)
                    .SetProperty(user => user.PendingCredentialAttemptLeaseExpiresAtUtc, expires)
                    .SetProperty(user => user.PendingCredentialClaimTokenHash, (string?)null)
                    .SetProperty(user => user.PendingCredentialClaimExpiresAtUtc, (DateTime?)null)
                    .SetProperty(user => user.ConcurrencyStamp, concurrencyStamp),
                    cancellationToken);
            if (updated != 1) return null;

            await transaction.CommitAsync(cancellationToken);
            return new PendingCredentialProofAttemptLease(
                migrationRunId, opaqueSourceReference, targetId.Value, token);
        }
        catch (Exception exception) when (IsSqlContention(exception))
        {
            // The transaction is rolled back; no lease is returned and no hash may run.
            return null;
        }
    }

    internal async Task<bool> EndFailureAsync(
        PendingCredentialProofAttemptLease lease,
        CancellationToken cancellationToken = default)
    {
        if (lease.MigrationRunId == Guid.Empty ||
            string.IsNullOrWhiteSpace(lease.OpaqueSourceReference) ||
            lease.TargetUserId == Guid.Empty ||
            lease.Token == Guid.Empty)
            return false;

        var concurrencyStamp = Guid.NewGuid().ToString("N");
        try
        {
            var updated = await db.Users
                .Where(user => user.Id == lease.TargetUserId &&
                    user.PendingCredentialAttemptRunId == lease.MigrationRunId &&
                    user.PendingCredentialAttemptLeaseToken == lease.Token &&
                    user.PendingCredentialProofEligible && !user.IsActive && !user.IsDeleted)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(user => user.PendingCredentialAttemptLeaseToken, (Guid?)null)
                    .SetProperty(user => user.PendingCredentialAttemptLeaseExpiresAtUtc, (DateTime?)null)
                    .SetProperty(user => user.ConcurrencyStamp, concurrencyStamp),
                    cancellationToken);
            return updated == 1;
        }
        catch (Exception exception) when (IsSqlContention(exception))
        {
            // The charge remains; an expired lease is the only later retry path.
            return false;
        }
    }

    private static bool IsSqlContention(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException sql && sql.Number is 1205 or 1222)
                return true;
        }
        return false;
    }
}

/// <summary>Internal per-attempt handle. Never serialize or return to a browser.</summary>
internal readonly record struct PendingCredentialProofAttemptLease(
    Guid MigrationRunId, string OpaqueSourceReference, Guid TargetUserId, Guid Token)
{
    public override string ToString() => "[redacted migration proof attempt lease]";
}
