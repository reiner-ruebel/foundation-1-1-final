using Foundation.Dotnet.Application.CompanyMetadata;

namespace Foundation.Dotnet.Application.MigrationRuns;

/// <summary>
/// A complete caller-owned metadata batch for companies already imported by
/// the same durable migration run. All correspondence values are bounded and
/// opaque to Foundation.
/// </summary>
public sealed class ImportCompanyMetadataRequest
{
    public Guid RunId { get; init; }

    public string RequestFingerprint { get; init; } = string.Empty;

    public IReadOnlyList<ImportCompanyMetadataItem> Values { get; init; } = [];
}

public sealed class ImportCompanyMetadataItem
{
    /// <summary>
    /// Opaque durable identity for this metadata value.
    /// </summary>
    public string CorrespondenceReference { get; init; } = string.Empty;

    /// <summary>
    /// Opaque company correspondence previously imported by the same run.
    /// </summary>
    public string CompanyCorrespondenceReference { get; init; } = string.Empty;

    public string AppId { get; init; } = string.Empty;

    public string Key { get; init; } = string.Empty;

    public string ValueJson { get; init; } = string.Empty;

    public FoundationCompanyMetadataValueType? ExpectedValueType { get; init; }
}

/// <summary>
/// Aggregate-only outcome containing no correspondence, target, definition,
/// or value data.
/// </summary>
public sealed record CompanyMetadataImportResult(
    int ValueCount,
    int CrosswalkCount,
    bool ReusedExisting = false);

public sealed class CompanyMetadataImportValidationException(string message) : InvalidOperationException(message);

public sealed class CompanyMetadataImportConflictException(string message) : InvalidOperationException(message);

public sealed class CompanyMetadataImportStateConflictException(string message) : InvalidOperationException(message);

/// <summary>
/// Atomically persists a complete metadata batch and private durable replay
/// crosswalks for companies created by the same active migration run.
/// </summary>
public interface ICompanyMetadataImportService
{
    Task<CompanyMetadataImportResult> ImportAsync(
        ImportCompanyMetadataRequest request,
        CancellationToken cancellationToken = default);
}
