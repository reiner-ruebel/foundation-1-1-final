using System.Text.Json;

namespace Foundation.Dotnet.Application.UiPreferences;

public sealed class FoundationUiPreferenceOptions
{
    public const string SectionName = "Foundation:UiPreferences";

    public int MaxScopeLength { get; set; } = 128;

    public int MaxKeyLength { get; set; } = 256;

    public int MaxVersionLength { get; set; } = 64;

    public int MaxValueJsonLength { get; set; } = 16 * 1024;
}

public sealed record FoundationUiPreference(
    Guid Id,
    Guid UserId,
    string Scope,
    string Key,
    string Version,
    string ValueJson,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed class FoundationUiPreferenceUpdateRequest
{
    public string? Version { get; set; }

    public JsonElement Value { get; set; }
}

public sealed record FoundationUiPreferenceDto(
    Guid Id,
    string Scope,
    string Key,
    string Version,
    JsonElement Value,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public interface IFoundationUiPreferenceService
{
    Task<FoundationUiPreference?> GetOwnPreferenceAsync(
        Guid userId,
        string scope,
        string key,
        CancellationToken cancellationToken = default);

    Task<FoundationUiPreference> SetOwnPreferenceAsync(
        Guid userId,
        string scope,
        string key,
        FoundationUiPreferenceUpdateRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically merges a trusted server-owned presentation preference with
    /// the current user's existing value. The merge callback is not exposed
    /// through the generic browser preference endpoint.
    /// </summary>
    Task<FoundationUiPreference> MergeOwnPreferenceAsync(
        Guid userId,
        string scope,
        string key,
        Func<FoundationUiPreference?, FoundationUiPreferenceUpdateRequest> merge,
        CancellationToken cancellationToken = default);

    Task<bool> ClearOwnPreferenceAsync(
        Guid userId,
        string scope,
        string key,
        CancellationToken cancellationToken = default);
}
