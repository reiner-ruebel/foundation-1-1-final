using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Cache;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.Cache;

public sealed class FoundationCacheService(
    FoundationDbContext db,
    IOptions<FoundationCacheOptions> options) : IFoundationCache, IFoundationCacheEntryQueryService
{
    private const string SourceMemory = "Memory";
    private const string SourceSql = "Sql";
    private const string SourceMiss = "Miss";
    private const string Serializer = "SystemTextJson";
    private const int MaxTake = 250;
    private static readonly ConcurrentDictionary<string, MemoryCacheEntry> Memory = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> KeyLocks = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<CacheGetResult<T>> GetAsync<T>(
        FoundationCacheKey key,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(key);
        var mode = options.Value.DefaultMode;

        if (!options.Value.Enabled)
        {
            return Miss<T>();
        }

        if (ShouldUseMemory(mode) && TryGetMemory<T>(normalized.Canonical, out var memoryValue))
        {
            return new CacheGetResult<T> { Hit = true, Value = memoryValue, Source = SourceMemory };
        }

        if (ShouldUseSql(mode))
        {
            var sqlResult = await TryGetSqlAsync<T>(normalized, cancellationToken);
            if (sqlResult.Hit)
            {
                if (mode == FoundationCacheMode.Composite &&
                    options.Value.Composite.PromoteSqlHitsToMemory &&
                    options.Value.Memory.Enabled)
                {
                    SetMemory(normalized.Canonical, sqlResult.Value, ResolveOptions(null), DateTime.UtcNow);
                }

                return sqlResult;
            }
        }

        return Miss<T>();
    }

    public async Task SetAsync<T>(
        FoundationCacheKey key,
        T value,
        FoundationCacheEntryOptions? entryOptions = null,
        CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        var resolvedOptions = ResolveOptions(entryOptions);
        if (value is null && !resolvedOptions.AllowCacheNull)
        {
            return;
        }

        var normalized = Normalize(key);
        var mode = options.Value.DefaultMode;

        if (ShouldStoreMemory(mode, resolvedOptions))
        {
            SetMemory(normalized.Canonical, value, resolvedOptions, DateTime.UtcNow);
        }

        if (ShouldStoreSql(mode, resolvedOptions))
        {
            await SetSqlAsync(normalized, value, resolvedOptions, cancellationToken);
        }
    }

    public async Task<CacheGetResult<T>> GetOrCreateAsync<T>(
        FoundationCacheKey key,
        Func<CancellationToken, Task<T>> factory,
        FoundationCacheEntryOptions? entryOptions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(factory);

        var first = await GetAsync<T>(key, cancellationToken);
        if (first.Hit)
        {
            return first;
        }

        var normalized = Normalize(key);
        var keyLock = KeyLocks.GetOrAdd(normalized.Canonical, _ => new SemaphoreSlim(1, 1));
        await keyLock.WaitAsync(cancellationToken);
        try
        {
            var second = await GetAsync<T>(key, cancellationToken);
            if (second.Hit)
            {
                return second;
            }

            var value = await factory(cancellationToken);
            await SetAsync(key, value, entryOptions, cancellationToken);

            return new CacheGetResult<T>
            {
                Hit = true,
                Value = value,
                Source = SourceMiss
            };
        }
        finally
        {
            keyLock.Release();
        }
    }

    public async Task RemoveAsync(
        FoundationCacheKey key,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(key);
        Memory.TryRemove(normalized.Canonical, out _);

        var now = DateTime.UtcNow;
        var entry = await db.CacheEntries.FirstOrDefaultAsync(
            item => item.Scope == normalized.Scope &&
                    item.Region == normalized.Region &&
                    item.KeyHash == normalized.KeyHash &&
                    item.Version == normalized.Version,
            cancellationToken);

        if (entry is null)
        {
            return;
        }

        Invalidate(entry, now, "Removed");
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveRegionAsync(
        string scope,
        string region,
        CancellationToken cancellationToken = default)
    {
        RemoveMemoryByPrefix($"{scope.Trim()}|{region.Trim()}|");
        await InvalidateSqlAsync(
            query => query.Where(entry => entry.Scope == scope && entry.Region == region),
            "Region invalidated",
            cancellationToken);
    }

    public async Task RemoveVersionAsync(
        string scope,
        string region,
        string version,
        CancellationToken cancellationToken = default)
    {
        RemoveMemoryByPrefix($"{scope.Trim()}|{region.Trim()}|", version.Trim());
        await InvalidateSqlAsync(
            query => query.Where(entry => entry.Scope == scope && entry.Region == region && entry.Version == version),
            "Version invalidated",
            cancellationToken);
    }

    public async Task ClearExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        foreach (var item in Memory.Where(item => item.Value.IsExpired(now)).Select(item => item.Key).ToList())
        {
            Memory.TryRemove(item, out _);
        }

        var entries = await db.CacheEntries
            .Where(entry => entry.Status == FoundationCacheStatus.Active &&
                            entry.ExpiresAtUtc != null &&
                            entry.ExpiresAtUtc <= now)
            .ToListAsync(cancellationToken);

        foreach (var entry in entries)
        {
            entry.Status = FoundationCacheStatus.Expired;
            entry.UpdatedAtUtc = now;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<PagedResult<CacheEntryMetadataDto>> QueryAsync(
        CacheEntryQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var skip = Math.Max(0, request.Skip);
        var take = Math.Clamp(request.Take <= 0 ? 50 : request.Take, 1, MaxTake);
        var query = ApplyFilters(db.CacheEntries.AsNoTracking(), request);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(entry => entry.UpdatedAtUtc)
            .Skip(skip)
            .Take(take)
            .Select(entry => MapMetadata(entry))
            .ToListAsync(cancellationToken);

        return new PagedResult<CacheEntryMetadataDto>(items, total, skip, take);
    }

    public Task<CacheEntryMetadataDto?> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        db.CacheEntries
            .AsNoTracking()
            .Where(entry => entry.Id == id)
            .Select(entry => MapMetadata(entry))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> InvalidateAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var entry = await db.CacheEntries.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (entry is null)
        {
            return false;
        }

        var canonical = BuildCanonical(entry.Scope, entry.Region, entry.CacheKey, entry.Version);
        Memory.TryRemove(canonical, out _);
        Invalidate(entry, DateTime.UtcNow, reason ?? "Invalidated through endpoint");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<CacheGetResult<T>> TryGetSqlAsync<T>(
        NormalizedKey normalized,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var entry = await db.CacheEntries.FirstOrDefaultAsync(
            item => item.Scope == normalized.Scope &&
                    item.Region == normalized.Region &&
                    item.KeyHash == normalized.KeyHash &&
                    item.Version == normalized.Version,
            cancellationToken);

        if (entry is null)
        {
            return Miss<T>();
        }

        if (entry.Status != FoundationCacheStatus.Active ||
            (entry.ExpiresAtUtc is not null && entry.ExpiresAtUtc <= now))
        {
            if (entry.Status == FoundationCacheStatus.Active)
            {
                entry.Status = FoundationCacheStatus.Expired;
                entry.UpdatedAtUtc = now;
                await db.SaveChangesAsync(cancellationToken);
            }

            return Miss<T>();
        }

        var value = JsonSerializer.Deserialize<T>(entry.ContentJson, JsonOptions);
        if (options.Value.Sql.UpdateAccessMetadataOnRead)
        {
            entry.LastAccessedAtUtc = now;
            entry.AccessCount++;
            entry.HitCount++;
            if (entry.SlidingExpirationSeconds is not null)
            {
                entry.ExpiresAtUtc = now.AddSeconds(entry.SlidingExpirationSeconds.Value);
            }

            entry.UpdatedAtUtc = now;
            await db.SaveChangesAsync(cancellationToken);
        }

        return new CacheGetResult<T> { Hit = true, Value = value, Source = SourceSql };
    }

    private async Task SetSqlAsync<T>(
        NormalizedKey normalized,
        T value,
        FoundationCacheEntryOptions entryOptions,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var contentJson = JsonSerializer.Serialize(value, JsonOptions);
        var contentLength = Encoding.UTF8.GetByteCount(contentJson);
        if (contentLength > options.Value.Sql.MaxJsonContentBytes)
        {
            throw new InvalidOperationException(
                $"SQL cache content exceeds Foundation:Cache:Sql:MaxJsonContentBytes ({options.Value.Sql.MaxJsonContentBytes}).");
        }

        var entry = await db.CacheEntries.FirstOrDefaultAsync(
            item => item.Scope == normalized.Scope &&
                    item.Region == normalized.Region &&
                    item.KeyHash == normalized.KeyHash &&
                    item.Version == normalized.Version,
            cancellationToken);

        if (entry is null)
        {
            entry = new CacheEntry
            {
                Id = Guid.NewGuid(),
                Scope = normalized.Scope,
                Region = normalized.Region,
                CacheKey = normalized.CacheKey,
                KeyHash = normalized.KeyHash,
                Version = normalized.Version,
                CreatedAtUtc = now
            };
            db.CacheEntries.Add(entry);
        }

        entry.Status = FoundationCacheStatus.Active;
        entry.ValueType = entryOptions.ValueType ?? typeof(T).AssemblyQualifiedName;
        entry.Serializer = Serializer;
        entry.ContentJson = contentJson;
        entry.ContentLength = contentLength;
        entry.ContentHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contentJson)));
        entry.UpdatedAtUtc = now;
        entry.ExpiresAtUtc = ResolveExpiresAtUtc(entryOptions, now);
        entry.SlidingExpirationSeconds = entryOptions.SlidingExpiration is null
            ? null
            : (int)Math.Max(1, entryOptions.SlidingExpiration.Value.TotalSeconds);
        entry.TagsJson = entryOptions.TagsJson;
        entry.MetadataJson = entryOptions.MetadataJson;
        entry.InvalidatedAtUtc = null;
        entry.InvalidationReason = null;

        await db.SaveChangesAsync(cancellationToken);
    }

    private static IQueryable<CacheEntry> ApplyFilters(
        IQueryable<CacheEntry> query,
        CacheEntryQueryRequest request)
    {
        if (request.Status is not null)
        {
            query = query.Where(entry => entry.Status == request.Status.Value);
        }

        if (request.CreatedFromUtc is not null)
        {
            query = query.Where(entry => entry.CreatedAtUtc >= request.CreatedFromUtc.Value);
        }

        if (request.CreatedToUtc is not null)
        {
            query = query.Where(entry => entry.CreatedAtUtc <= request.CreatedToUtc.Value);
        }

        if (request.ExpiresFromUtc is not null)
        {
            query = query.Where(entry => entry.ExpiresAtUtc >= request.ExpiresFromUtc.Value);
        }

        if (request.ExpiresToUtc is not null)
        {
            query = query.Where(entry => entry.ExpiresAtUtc <= request.ExpiresToUtc.Value);
        }

        if (request.LastAccessedFromUtc is not null)
        {
            query = query.Where(entry => entry.LastAccessedAtUtc >= request.LastAccessedFromUtc.Value);
        }

        if (request.LastAccessedToUtc is not null)
        {
            query = query.Where(entry => entry.LastAccessedAtUtc <= request.LastAccessedToUtc.Value);
        }

        query = ApplyContains(query, request.Scope, entry => entry.Scope);
        query = ApplyContains(query, request.Region, entry => entry.Region);
        query = ApplyContains(query, request.Version, entry => entry.Version);
        query = ApplyContains(query, request.ValueType, entry => entry.ValueType);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            query = query.Where(entry =>
                entry.CacheKey.Contains(search) ||
                entry.KeyHash.Contains(search) ||
                (entry.TagsJson != null && entry.TagsJson.Contains(search)) ||
                (entry.MetadataJson != null && entry.MetadataJson.Contains(search)));
        }

        return query;
    }

    private static IQueryable<CacheEntry> ApplyContains(
        IQueryable<CacheEntry> query,
        string? value,
        System.Linq.Expressions.Expression<Func<CacheEntry, string?>> property)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return query;
        }

        var needle = value.Trim();
        var parameter = property.Parameters[0];
        var notNull = System.Linq.Expressions.Expression.NotEqual(
            property.Body,
            System.Linq.Expressions.Expression.Constant(null, typeof(string)));
        var contains = System.Linq.Expressions.Expression.Call(
            property.Body,
            nameof(string.Contains),
            Type.EmptyTypes,
            System.Linq.Expressions.Expression.Constant(needle));
        var predicate = System.Linq.Expressions.Expression.Lambda<Func<CacheEntry, bool>>(
            System.Linq.Expressions.Expression.AndAlso(notNull, contains),
            parameter);

        return query.Where(predicate);
    }

    private async Task InvalidateSqlAsync(
        Func<IQueryable<CacheEntry>, IQueryable<CacheEntry>> filter,
        string reason,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var entries = await filter(db.CacheEntries.Where(entry => entry.Status == FoundationCacheStatus.Active))
            .ToListAsync(cancellationToken);

        foreach (var entry in entries)
        {
            Invalidate(entry, now, reason);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static void Invalidate(CacheEntry entry, DateTime now, string? reason)
    {
        entry.Status = FoundationCacheStatus.Invalidated;
        entry.InvalidatedAtUtc = now;
        entry.InvalidationReason = reason;
        entry.UpdatedAtUtc = now;
    }

    private static CacheEntryMetadataDto MapMetadata(CacheEntry entry) =>
        new(
            entry.Id,
            entry.Scope,
            entry.Region,
            entry.CacheKey,
            entry.KeyHash,
            entry.Version,
            entry.Status,
            entry.ValueType,
            entry.Serializer,
            entry.ContentLength,
            entry.ContentHash,
            entry.CreatedAtUtc,
            entry.UpdatedAtUtc,
            entry.LastAccessedAtUtc,
            entry.ExpiresAtUtc,
            entry.SlidingExpirationSeconds,
            entry.AccessCount,
            entry.HitCount,
            entry.TagsJson,
            entry.MetadataJson,
            entry.InvalidatedAtUtc,
            entry.InvalidationReason);

    private FoundationCacheEntryOptions ResolveOptions(FoundationCacheEntryOptions? entryOptions)
    {
        if (entryOptions is not null)
        {
            return entryOptions;
        }

        return new FoundationCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = options.Value.DefaultAbsoluteExpirationSeconds is null
                ? null
                : TimeSpan.FromSeconds(options.Value.DefaultAbsoluteExpirationSeconds.Value),
            SlidingExpiration = options.Value.DefaultSlidingExpirationSeconds is null
                ? null
                : TimeSpan.FromSeconds(options.Value.DefaultSlidingExpirationSeconds.Value),
            StoreInMemory = options.Value.DefaultMode is FoundationCacheMode.Memory or FoundationCacheMode.Composite,
            StoreInSql = options.Value.DefaultMode is FoundationCacheMode.Sql or FoundationCacheMode.Composite
        };
    }

    private static DateTime? ResolveExpiresAtUtc(FoundationCacheEntryOptions entryOptions, DateTime now)
    {
        if (entryOptions.AbsoluteExpirationUtc is not null)
        {
            return entryOptions.AbsoluteExpirationUtc.Value.UtcDateTime;
        }

        if (entryOptions.AbsoluteExpirationRelativeToNow is not null)
        {
            return now.Add(entryOptions.AbsoluteExpirationRelativeToNow.Value);
        }

        if (entryOptions.SlidingExpiration is not null)
        {
            return now.Add(entryOptions.SlidingExpiration.Value);
        }

        return null;
    }

    private static bool ShouldUseMemory(FoundationCacheMode mode) =>
        mode is FoundationCacheMode.Memory or FoundationCacheMode.Composite;

    private bool ShouldUseSql(FoundationCacheMode mode) =>
        options.Value.Sql.Enabled && mode is FoundationCacheMode.Sql or FoundationCacheMode.Composite;

    private bool ShouldStoreMemory(FoundationCacheMode mode, FoundationCacheEntryOptions entryOptions) =>
        options.Value.Memory.Enabled && entryOptions.StoreInMemory && ShouldUseMemory(mode);

    private bool ShouldStoreSql(FoundationCacheMode mode, FoundationCacheEntryOptions entryOptions) =>
        options.Value.Sql.Enabled && entryOptions.StoreInSql && mode is FoundationCacheMode.Sql or FoundationCacheMode.Composite;

    private static void SetMemory<T>(
        string canonical,
        T value,
        FoundationCacheEntryOptions entryOptions,
        DateTime now)
    {
        Memory[canonical] = new MemoryCacheEntry(
            value,
            ResolveExpiresAtUtc(entryOptions, now),
            entryOptions.SlidingExpiration);
    }

    private static bool TryGetMemory<T>(string canonical, out T? value)
    {
        value = default;
        if (!Memory.TryGetValue(canonical, out var entry))
        {
            return false;
        }

        var now = DateTime.UtcNow;
        if (entry.IsExpired(now))
        {
            Memory.TryRemove(canonical, out _);
            return false;
        }

        entry.Touch(now);
        value = entry.Value is null ? default : (T)entry.Value;
        return true;
    }

    private static void RemoveMemoryByPrefix(string prefix, string? version = null)
    {
        foreach (var item in Memory.Keys.Where(key =>
                     key.StartsWith(prefix, StringComparison.Ordinal) &&
                     (version is null || key.EndsWith($"|{version}", StringComparison.Ordinal))).ToList())
        {
            Memory.TryRemove(item, out _);
        }
    }

    private static CacheGetResult<T> Miss<T>() =>
        new() { Hit = false, Source = SourceMiss };

    private static NormalizedKey Normalize(FoundationCacheKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Region);
        ArgumentException.ThrowIfNullOrWhiteSpace(key.Key);

        var scope = key.Scope.Trim();
        var region = key.Region.Trim();
        var cacheKey = key.Key.Trim();
        var version = key.Version?.Trim() ?? string.Empty;
        var canonical = BuildCanonical(scope, region, cacheKey, version);
        return new NormalizedKey(scope, region, cacheKey, version, canonical, FoundationCacheKeyHelper.StableHash(canonical));
    }

    private static string BuildCanonical(string scope, string region, string cacheKey, string version) =>
        string.Join("|", scope, region, cacheKey, version);

    private sealed record NormalizedKey(
        string Scope,
        string Region,
        string CacheKey,
        string Version,
        string Canonical,
        string KeyHash);

    private sealed class MemoryCacheEntry(
        object? value,
        DateTime? expiresAtUtc,
        TimeSpan? slidingExpiration)
    {
        public object? Value { get; } = value;
        private DateTime? ExpiresAtUtc { get; set; } = expiresAtUtc;

        public bool IsExpired(DateTime now) =>
            ExpiresAtUtc is not null && ExpiresAtUtc <= now;

        public void Touch(DateTime now)
        {
            if (slidingExpiration is not null)
            {
                ExpiresAtUtc = now.Add(slidingExpiration.Value);
            }
        }
    }
}
