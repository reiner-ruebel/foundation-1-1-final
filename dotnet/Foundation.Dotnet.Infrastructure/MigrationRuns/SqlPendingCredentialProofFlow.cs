using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// Unwired server-side migration sequence. Admission charges an attempt before
/// the caller's legacy factor verifier runs. A successful verifier can return
/// only a password-setup claim, never an application session. The source
/// lookup, unknown-login ingress bound and live policy remain outside this
/// component. Do not register it for an HTTP caller before those controls and
/// the actual verifier have been reviewed under D-REL-232.
/// </summary>
public sealed class SqlPendingCredentialProofFlow(
    FoundationDbContext db, TimeProvider? timeProvider = null)
{
    public async Task<string?> TryProveAsync(
        Guid migrationRunId,
        string opaqueSourceReference,
        int maximumAttempts,
        TimeSpan leaseLifetime,
        TimeSpan claimLifetime,
        Func<CancellationToken, Task<long?>> verifyLegacyFactors,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(verifyLegacyFactors);
        var admission = new SqlPendingCredentialProofAttemptAdmission(db, timeProvider);
        var lease = await admission.TryBeginAsync(migrationRunId,
            opaqueSourceReference, maximumAttempts, leaseLifetime, cancellationToken);
        if (lease is null) return null;

        long? matchedOtpStep;
        try
        {
            matchedOtpStep = await verifyLegacyFactors(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The charged attempt and expiring lease remain; never retry here.
            throw;
        }
        catch
        {
            // A factor-verifier exception cannot become a setup claim or expose
            // credential material through this internal result.
            await TryReleaseFailureAsync(admission, lease.Value, cancellationToken);
            return null;
        }

        if (matchedOtpStep is null)
        {
            await TryReleaseFailureAsync(admission, lease.Value, cancellationToken);
            return null;
        }

        var token = await new SqlPendingCredentialClaimReservation(db, timeProvider)
            .TryReserveAsync(migrationRunId, opaqueSourceReference, lease.Value,
                matchedOtpStep.Value, claimLifetime, cancellationToken);
        if (token is null)
            await TryReleaseFailureAsync(admission, lease.Value, cancellationToken);
        return token;
    }

    private static async Task TryReleaseFailureAsync(
        SqlPendingCredentialProofAttemptAdmission admission,
        PendingCredentialProofAttemptLease lease,
        CancellationToken cancellationToken)
    {
        try { await admission.EndFailureAsync(lease, cancellationToken); }
        catch
        {
            // The attempt is still charged; the lease expiry is the fallback.
        }
    }
}
