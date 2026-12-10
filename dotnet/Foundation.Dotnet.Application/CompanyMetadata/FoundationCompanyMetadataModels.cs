namespace Foundation.Dotnet.Application.CompanyMetadata;

public sealed class FoundationCompanyMetadataOptions
{
    public const string SectionName = "Foundation:CompanyMetadata";

    public List<FoundationCompanyMetadataDefinition> Definitions { get; } = [];
}

public sealed class FoundationCompanyMetadataDefinition
{
    public string AppId { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string? Namespace { get; set; }

    public string? Category { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public FoundationCompanyMetadataValueType ValueType { get; set; } = FoundationCompanyMetadataValueType.String;

    public string? DefaultValueJson { get; set; }

    public List<string> AllowedValues { get; } = [];

    public long? MinimumInteger { get; set; }

    public long? MaximumInteger { get; set; }

    public decimal? MinimumDecimal { get; set; }

    public decimal? MaximumDecimal { get; set; }

    public int? DecimalScale { get; set; }

    public bool IsRequired { get; set; }

    public bool IsSensitive { get; set; }

    public bool IsVisibleInAdmin { get; set; } = true;

    public bool IsEditableInAdmin { get; set; } = true;

    public int SortOrder { get; set; }

    public int SchemaVersion { get; set; } = 1;
}

public enum FoundationCompanyMetadataValueType
{
    String = 0,
    Boolean = 1,
    Integer = 2,
    Decimal = 3,
    Enum = 4,
    Json = 5
}

public enum FoundationCompanyMetadataValueSource
{
    ExplicitCompanyValue = 0,
    DefinitionDefault = 1,
    Unavailable = 2
}

public sealed record FoundationCompanyMetadataValue(
    Guid Id,
    Guid CompanyId,
    string AppId,
    string Key,
    string ValueJson,
    FoundationCompanyMetadataValueType ValueType,
    Guid? UpdatedByUserId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    string ConcurrencyStamp);

public sealed record FoundationResolvedCompanyMetadata(
    FoundationCompanyMetadataDefinition Definition,
    Guid CompanyId,
    string? EffectiveValueJson,
    FoundationCompanyMetadataValueSource Source,
    string? ExplicitValueJson,
    Guid? ExplicitValueId,
    Guid? UpdatedByUserId,
    DateTime? CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string? ConcurrencyStamp)
{
    public bool HasExplicitValue => ExplicitValueId is not null;

    public bool IsAvailable => Source != FoundationCompanyMetadataValueSource.Unavailable;
}

public sealed class FoundationCompanyMetadataValueUpdateRequest
{
    public Guid CompanyId { get; set; }

    public string AppId { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string? ValueJson { get; set; }

    public FoundationCompanyMetadataValueType? ExpectedValueType { get; set; }

    public string? ConcurrencyStamp { get; set; }
}

public sealed record FoundationCompanyMetadataDefinitionDto(
    string AppId,
    string Key,
    string? Namespace,
    string? Category,
    string DisplayName,
    string? Description,
    FoundationCompanyMetadataValueType ValueType,
    string? DefaultValueJson,
    IReadOnlyList<string> AllowedValues,
    long? MinimumInteger,
    long? MaximumInteger,
    decimal? MinimumDecimal,
    decimal? MaximumDecimal,
    int? DecimalScale,
    bool IsRequired,
    bool IsSensitive,
    bool IsVisibleInAdmin,
    bool IsEditableInAdmin,
    int SortOrder,
    int SchemaVersion);

public sealed record FoundationResolvedCompanyMetadataDto(
    FoundationCompanyMetadataDefinitionDto Definition,
    Guid CompanyId,
    string? EffectiveValueJson,
    FoundationCompanyMetadataValueSource Source,
    bool HasExplicitValue,
    string? ExplicitValueJson,
    Guid? ExplicitValueId,
    Guid? UpdatedByUserId,
    DateTime? CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string? ConcurrencyStamp,
    bool IsAvailable);

public interface IFoundationCompanyMetadataDefinitionProvider
{
    IReadOnlyCollection<FoundationCompanyMetadataDefinition> GetDefinitions();
}

public interface IFoundationCompanyMetadataDefinitionRegistry
{
    IReadOnlyList<FoundationCompanyMetadataDefinition> GetAllDefinitions();

    IReadOnlyList<FoundationCompanyMetadataDefinition> GetDefinitions(string appId);

    FoundationCompanyMetadataDefinition? Find(string appId, string key);
}

public interface IFoundationCompanyMetadataService
{
    Task<IReadOnlyList<FoundationCompanyMetadataDefinition>> GetDefinitionsAsync(
        string appId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FoundationResolvedCompanyMetadata>?> ResolveCompanyMetadataAsync(
        Guid companyId,
        string appId,
        CancellationToken cancellationToken = default);

    Task<FoundationResolvedCompanyMetadata?> ResolveCompanyMetadataValueAsync(
        Guid companyId,
        string appId,
        string key,
        CancellationToken cancellationToken = default);

    Task<FoundationResolvedCompanyMetadata?> SetCompanyMetadataValueAsync(
        FoundationCompanyMetadataValueUpdateRequest request,
        CancellationToken cancellationToken = default);

    Task<FoundationResolvedCompanyMetadata?> ClearCompanyMetadataValueAsync(
        Guid companyId,
        string appId,
        string key,
        string? concurrencyStamp,
        CancellationToken cancellationToken = default);
}
