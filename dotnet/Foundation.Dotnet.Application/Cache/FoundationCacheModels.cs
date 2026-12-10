using Foundation.Dotnet.Application.Audit;

namespace Foundation.Dotnet.Application.Cache;

public sealed class FoundationCacheEntryOptions
{
    public TimeSpan? AbsoluteExpirationRelativeToNow { get; init; }

    public DateTimeOffset? AbsoluteExpirationUtc { get; init; }

    public TimeSpan? SlidingExpiration { get; init; }

    public bool AllowCacheNull { get; init; }

    public bool StoreInMemory { get; init; } = true;

    public bool StoreInSql { get; init; }

    public string? ValueType { get; init; }

    public string? TagsJson { get; init; }

    public string? MetadataJson { get; init; }
}

public sealed class CacheGetResult<T>
{
    public bool Hit { get; init; }

    public T? Value { get; init; }

    public string? Source { get; init; }
}

public sealed class CacheEntryQueryRequest
{
    public string? Scope { get; set; }

    public string? Region { get; set; }

    public string? Version { get; set; }

    public FoundationCacheStatus? Status { get; set; }

    public string? ValueType { get; set; }

    public DateTime? CreatedFromUtc { get; set; }

    public DateTime? CreatedToUtc { get; set; }

    public DateTime? ExpiresFromUtc { get; set; }

    public DateTime? ExpiresToUtc { get; set; }

    public DateTime? LastAccessedFromUtc { get; set; }

    public DateTime? LastAccessedToUtc { get; set; }

    public string? Search { get; set; }

    public int Skip { get; set; }

    public int Take { get; set; } = 50;
}

public sealed record CacheEntryMetadataDto(
    Guid Id,
    string Scope,
    string Region,
    string CacheKey,
    string KeyHash,
    string Version,
    FoundationCacheStatus Status,
    string? ValueType,
    string Serializer,
    long ContentLength,
    string? ContentHash,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? LastAccessedAtUtc,
    DateTime? ExpiresAtUtc,
    int? SlidingExpirationSeconds,
    long AccessCount,
    long HitCount,
    string? TagsJson,
    string? MetadataJson,
    DateTime? InvalidatedAtUtc,
    string? InvalidationReason);

public sealed class CacheInvalidationRequest
{
    public string? Reason { get; set; }
}

public interface IFoundationCache
{
    Task<CacheGetResult<T>> GetAsync<T>(
        FoundationCacheKey key,
        CancellationToken cancellationToken = default);

    Task SetAsync<T>(
        FoundationCacheKey key,
        T value,
        FoundationCacheEntryOptions? options = null,
        CancellationToken cancellationToken = default);

    Task<CacheGetResult<T>> GetOrCreateAsync<T>(
        FoundationCacheKey key,
        Func<CancellationToken, Task<T>> factory,
        FoundationCacheEntryOptions? options = null,
        CancellationToken cancellationToken = default);

    Task RemoveAsync(
        FoundationCacheKey key,
        CancellationToken cancellationToken = default);

    Task RemoveRegionAsync(
        string scope,
        string region,
        CancellationToken cancellationToken = default);

    Task RemoveVersionAsync(
        string scope,
        string region,
        string version,
        CancellationToken cancellationToken = default);

    Task ClearExpiredAsync(
        CancellationToken cancellationToken = default);
}

public interface IFoundationCacheEntryQueryService
{
    Task<PagedResult<CacheEntryMetadataDto>> QueryAsync(
        CacheEntryQueryRequest request,
        CancellationToken cancellationToken = default);

    Task<CacheEntryMetadataDto?> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> InvalidateAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken = default);
}
