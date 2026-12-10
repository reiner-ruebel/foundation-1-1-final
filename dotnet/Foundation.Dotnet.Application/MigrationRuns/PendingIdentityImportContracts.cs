namespace Foundation.Dotnet.Application.MigrationRuns;

/// <summary>
/// A caller-owned, run-scoped batch of target pending identities. Correspondence
/// values are opaque and are never derived, logged, or returned by Foundation.
/// </summary>
public sealed class ImportPendingIdentitiesRequest
{
    public Guid RunId { get; init; }

    /// <summary>
    /// An opaque fingerprint of the complete caller-owned request. It is used
    /// only to bind durable per-user replay intent.
    /// </summary>
    public string RequestFingerprint { get; init; } = string.Empty;

    public IReadOnlyList<ImportPendingIdentityItem> Users { get; init; } = [];
}

/// <summary>
/// One pending target account and its caller-owned correspondence. The role
/// names refer only to existing Foundation roles. Company references refer only
/// to durable same-run company-hierarchy crosswalks; target IDs are not accepted.
/// </summary>
public sealed class ImportPendingIdentityItem
{
    public string CorrespondenceReference { get; init; } = string.Empty;

    public string UserName { get; init; } = string.Empty;

    public string Email { get; init; } = string.Empty;

    public string? DisplayName { get; init; }

    public string? FirstName { get; init; }

    public string? LastName { get; init; }

    public bool EmailConfirmed { get; init; }

    public bool FreshTwoFactorRequired { get; init; }

    /// <summary>
    /// A caller-verified eligibility bit for a separately gated, migration-only
    /// credential proof. False is the safe default and grants no normal sign-in.
    /// </summary>
    public bool CredentialProofEligible { get; init; }

    public IReadOnlyList<string> RoleNames { get; init; } = [];

    public IReadOnlyList<ImportPendingIdentityCompanyAssignment> CompanyAssignments { get; init; } = [];
}

/// <summary>
/// A company assignment identified by the opaque correspondence created by the
/// company-hierarchy primitive for the same migration run.
/// </summary>
public sealed class ImportPendingIdentityCompanyAssignment
{
    public string CompanyCorrespondenceReference { get; init; } = string.Empty;

    public bool IsDefault { get; init; }
}

/// <summary>
/// Aggregate-only outcome for an atomic pending-identity import. It exposes no
/// identity, profile, role, company, correspondence, or credential values.
/// </summary>
public sealed record PendingIdentityImportResult(
    int UserCount,
    int RoleAssignmentCount,
    int CompanyAssignmentCount,
    int DefaultCompanyCount,
    int CrosswalkCount,
    bool ReusedExisting = false);

public sealed class PendingIdentityImportValidationException(string message) : InvalidOperationException(message);

public sealed class PendingIdentityImportConflictException(string message) : InvalidOperationException(message);

public sealed class PendingIdentityImportStateConflictException(string message) : InvalidOperationException(message);

/// <summary>
/// Atomically creates conservative pending target accounts, their existing role
/// and imported-company relationships, and private durable user crosswalks.
/// </summary>
public interface IPendingIdentityImportService
{
    Task<PendingIdentityImportResult> ImportAsync(
        ImportPendingIdentitiesRequest request,
        CancellationToken cancellationToken = default);
}
