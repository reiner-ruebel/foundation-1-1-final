using System.Data;
using System.Security.Cryptography;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// Unwired migration-only reservation after a separate v10 password/OTP proof.
/// It cannot activate an account or issue an application session. Failure and
/// replay limits must be durable before a caller or public route is added.
/// </summary>
internal sealed class SqlPendingCredentialClaimReservation(FoundationDbContext db, TimeProvider? timeProvider = null)
{
    private static readonly TimeSpan MaximumLifetime = TimeSpan.FromMinutes(10);
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;

    internal async Task<string?> TryReserveAsync(
        Guid migrationRunId,
        string opaqueSourceReference,
        PendingCredentialProofAttemptLease attemptLease,
        long matchedOtpStep,
        TimeSpan lifetime,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var currentOtpStep = now.ToUnixTimeSeconds() / 30;
        if (migrationRunId == Guid.Empty || string.IsNullOrWhiteSpace(opaqueSourceReference) ||
            attemptLease.MigrationRunId != migrationRunId ||
            !string.Equals(attemptLease.OpaqueSourceReference, opaqueSourceReference,
                StringComparison.Ordinal) ||
            attemptLease.TargetUserId == Guid.Empty || attemptLease.Token == Guid.Empty ||
            matchedOtpStep < currentOtpStep - 1 || matchedOtpStep > currentOtpStep + 1 ||
            lifetime <= TimeSpan.Zero || lifetime > MaximumLifetime)
            return null;

        var rawToken = RandomNumberGenerator.GetBytes(32);
        try
        {
            var token = Convert.ToBase64String(rawToken).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            var tokenHash = Convert.ToHexString(SHA256.HashData(rawToken));
            var concurrencyStamp = Guid.NewGuid().ToString("N");
            var expires = now.UtcDateTime.Add(lifetime);

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            var targetId = await new SqlPendingCredentialProofEligibilityGate(db)
                .FindEligibleTargetAsync(migrationRunId, opaqueSourceReference, cancellationToken);
            if (targetId is null || targetId != attemptLease.TargetUserId)
                return null;

            var updated = await db.Users
                .Where(user => user.Id == targetId && user.PendingCredentialProofEligible &&
                    !user.IsActive && !user.IsDeleted && user.DeletedAtUtc == null &&
                    user.DeletedByUserId == null && user.PendingImportProfileEditedAtUtc == null &&
                    user.EmailChangePendingAtUtc == null && user.EmailConfirmed &&
                    user.PasswordHash == null && user.SecurityStamp == null &&
                    user.PhoneNumber == null && !user.PhoneNumberConfirmed &&
                    user.ConcurrencyStamp != null && user.TwoFactorRequired &&
                    user.TwoFactorRequiredAtUtc != null && !user.TwoFactorEnabled &&
                    user.TwoFactorEnrollmentCompletedAtUtc == null && !user.LockoutEnabled &&
                    user.LockoutEnd == null && user.AccessFailedCount == 0 &&
                    user.InvitationSentAtUtc == null && user.InvitationAcceptedAtUtc == null &&
                    user.ActivationExpiresAtUtc == null && user.ActivationRevokedAtUtc == null &&
                    user.InvitationDeliveryMessageId == null && !user.PasswordChangeRequired &&
                    user.PasswordPolicyConfirmedAtUtc == null && user.NormalAccessTokenVersion == null &&
                    user.PendingCredentialClaimTokenHash == null &&
                    user.PendingCredentialClaimExpiresAtUtc == null &&
                    ((user.PendingCredentialClaimRunId == null && user.PendingCredentialClaimOtpStep == null) ||
                     (user.PendingCredentialClaimRunId == migrationRunId &&
                        user.PendingCredentialClaimOtpStep >= 0 && user.PendingCredentialClaimOtpStep < matchedOtpStep)))
                .Where(user => user.PendingCredentialAttemptCount > 0 &&
                    user.PendingCredentialAttemptRunId == migrationRunId &&
                    user.PendingCredentialAttemptLeaseToken == attemptLease.Token &&
                    user.PendingCredentialAttemptLeaseExpiresAtUtc > now.UtcDateTime)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(user => user.PendingCredentialClaimRunId, migrationRunId)
                    .SetProperty(user => user.PendingCredentialClaimOtpStep, matchedOtpStep)
                    .SetProperty(user => user.PendingCredentialClaimTokenHash, tokenHash)
                    .SetProperty(user => user.PendingCredentialClaimExpiresAtUtc, expires)
                    .SetProperty(user => user.PendingCredentialAttemptLeaseToken, (Guid?)null)
                    .SetProperty(user => user.PendingCredentialAttemptLeaseExpiresAtUtc, (DateTime?)null)
                    .SetProperty(user => user.ConcurrencyStamp, concurrencyStamp), cancellationToken);
            if (updated != 1)
                return null;

            await transaction.CommitAsync(cancellationToken);
            return token;
        }
        catch (Exception exception) when (IsSqlContention(exception))
        {
            // A deadlock or lock timeout returns no claim and does not retry here.
            // The attempt stays charged; an existing lease may remain valid.
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rawToken);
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
