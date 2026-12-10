namespace Foundation.Dotnet.Application.Settings;

public sealed class FoundationSettingsOptions
{
    public const string SectionName = "Foundation:Settings";

    public List<FoundationSettingDefinition> Definitions { get; } = [];
}

public sealed class FoundationSettingDefinition
{
    public string AppId { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string? Namespace { get; set; }

    public string? Category { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public FoundationSettingValueType ValueType { get; set; } = FoundationSettingValueType.String;

    public string DefaultValueJson { get; set; } = "\"\"";

    public List<string> AllowedValues { get; } = [];

    public bool AllowUserOverride { get; set; } = true;

    public bool AllowGlobalDefault { get; set; } = true;

    public bool IsSensitive { get; set; }

    public int SortOrder { get; set; }
}

public sealed record FoundationSettingValue(
    Guid Id,
    string AppId,
    string Key,
    FoundationSettingScope Scope,
    Guid? UserId,
    string ValueJson,
    FoundationSettingValueType ValueType,
    Guid? UpdatedByUserId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record FoundationResolvedSetting(
    FoundationSettingDefinition Definition,
    string EffectiveValueJson,
    FoundationSettingSource Source,
    string? UserOverrideValueJson,
    string? GlobalDefaultValueJson);

public sealed class FoundationSettingValueUpdateRequest
{
    public string? ValueJson { get; set; }

    public FoundationSettingValueType? ExpectedValueType { get; set; }
}

public sealed record FoundationSettingDefinitionDto(
    string AppId,
    string Key,
    string? Namespace,
    string? Category,
    string DisplayName,
    string? Description,
    FoundationSettingValueType ValueType,
    string? DefaultValueJson,
    IReadOnlyList<string> AllowedValues,
    bool AllowUserOverride,
    bool AllowGlobalDefault,
    bool IsSensitive,
    int SortOrder,
    bool CanUpdateOwn,
    bool CanUpdateGlobal);

public sealed record FoundationSettingValueDto(
    Guid Id,
    string AppId,
    string Key,
    FoundationSettingScope Scope,
    Guid? UserId,
    string? ValueJson,
    FoundationSettingValueType ValueType,
    Guid? UpdatedByUserId,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record FoundationResolvedSettingDto(
    FoundationSettingDefinitionDto Definition,
    string? EffectiveValueJson,
    FoundationSettingSource Source,
    string? UserOverrideValueJson,
    string? GlobalDefaultValueJson);

public interface IFoundationSettingDefinitionProvider
{
    IReadOnlyCollection<FoundationSettingDefinition> GetDefinitions();
}

public interface IFoundationSettingDefinitionRegistry
{
    IReadOnlyList<FoundationSettingDefinition> GetDefinitions(string appId);

    FoundationSettingDefinition? Find(string appId, string key);
}

public interface IFoundationSettingsService
{
    Task<IReadOnlyList<FoundationSettingDefinition>> GetDefinitionsAsync(
        string appId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FoundationSettingValue>> GetOwnValuesAsync(
        string appId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FoundationSettingValue>> GetGlobalValuesAsync(
        string appId,
        CancellationToken cancellationToken = default);

    Task<FoundationSettingValue> SetOwnValueAsync(
        string appId,
        string key,
        Guid userId,
        FoundationSettingValueUpdateRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> ClearOwnValueAsync(
        string appId,
        string key,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<FoundationSettingValue> SetGlobalValueAsync(
        string appId,
        string key,
        Guid? updatedByUserId,
        FoundationSettingValueUpdateRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> ClearGlobalValueAsync(
        string appId,
        string key,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FoundationResolvedSetting>> ResolveSettingsAsync(
        string appId,
        Guid userId,
        IReadOnlyCollection<string>? keys = null,
        CancellationToken cancellationToken = default);
}
