using Foundation.Dotnet.Application.Cache;

namespace Foundation.Dotnet.Infrastructure.Cache;

public sealed class CacheEntry
{
    public Guid Id { get; set; }
    public string Scope { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string CacheKey { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public FoundationCacheStatus Status { get; set; }
    public string? ValueType { get; set; }
    public string Serializer { get; set; } = "SystemTextJson";
    public string ContentJson { get; set; } = string.Empty;
    public byte[]? ContentBytes { get; set; }
    public long ContentLength { get; set; }
    public string? ContentHash { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public DateTime? LastAccessedAtUtc { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    public int? SlidingExpirationSeconds { get; set; }
    public long AccessCount { get; set; }
    public long HitCount { get; set; }
    public string? TagsJson { get; set; }
    public string? MetadataJson { get; set; }
    public DateTime? InvalidatedAtUtc { get; set; }
    public string? InvalidationReason { get; set; }
}
