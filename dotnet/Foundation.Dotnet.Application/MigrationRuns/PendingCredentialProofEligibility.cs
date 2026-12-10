namespace Foundation.Dotnet.Application.MigrationRuns;

/// <summary>
/// Internal migration gate. It returns a target ID only for an unchanged,
/// eligible pending identity in the exact completed import run. It does not
/// verify a credential, activate a user, or issue an access token.
/// </summary>
public interface IPendingCredentialProofEligibilityGate
{
    Task<Guid?> FindEligibleTargetAsync(
        Guid migrationRunId,
        string opaqueSourceReference,
        CancellationToken cancellationToken = default);
}
