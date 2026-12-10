using Foundation.Dotnet.Application.Identity;

namespace Foundation.Dotnet.Application.MigrationRuns;

/// <summary>
/// A complete caller-owned company hierarchy for one durable migration run.
/// All correspondence values are bounded opaque values; Foundation neither
/// derives, interprets, logs, nor returns them.
/// </summary>
public sealed class ImportCompanyHierarchyRequest
{
    public Guid RunId { get; init; }

    /// <summary>
    /// An opaque fingerprint of the caller's complete hierarchy request.
    /// It is used only for durable idempotency arbitration.
    /// </summary>
    public string RequestFingerprint { get; init; } = string.Empty;

    public IReadOnlyList<ImportCompanyHierarchyItem> Companies { get; init; } = [];
}

/// <summary>
/// One target company and its caller-owned correspondence inside a complete
/// hierarchy request. ParentCompanyKey is an opaque key to another item in the
/// same request; external parent references are deliberately unsupported.
/// </summary>
public sealed class ImportCompanyHierarchyItem
{
    public string CorrespondenceReference { get; init; } = string.Empty;

    public string CompanyKey { get; init; } = string.Empty;

    public string? ParentCompanyKey { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? DisplayName { get; init; }

    public string? ExternalCode { get; init; }

    public FoundationCompanyNodeKind Kind { get; init; } = FoundationCompanyNodeKind.Company;

    public bool IsActive { get; init; } = true;
}

/// <summary>
/// Aggregate-only outcome for an atomic company hierarchy import. It contains
/// no company identifiers, labels, correspondence values, or request data.
/// </summary>
public sealed record CompanyHierarchyImportResult(
    int CompanyCount,
    int CrosswalkCount,
    bool ReusedExisting = false);

public sealed class CompanyHierarchyImportValidationException(string message) : InvalidOperationException(message);

public sealed class CompanyHierarchyImportConflictException(string message) : InvalidOperationException(message);

public sealed class CompanyHierarchyImportStateConflictException(string message) : InvalidOperationException(message);

/// <summary>
/// Atomically persists a complete new target-company hierarchy and its durable
/// migration crosswalk entries for a caller-owned active run.
/// </summary>
public interface ICompanyHierarchyImportService
{
    Task<CompanyHierarchyImportResult> ImportAsync(
        ImportCompanyHierarchyRequest request,
        CancellationToken cancellationToken = default);
}
