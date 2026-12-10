using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Foundation.Dotnet.Application.Cache;

public sealed class FoundationCacheKey
{
    public required string Scope { get; init; }

    public required string Region { get; init; }

    public required string Key { get; init; }

    public string? Version { get; init; }
}

public static class FoundationCacheKeyHelper
{
    public static string Canonicalize(FoundationCacheKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        return string.Join(
            "|",
            Normalize(key.Scope),
            Normalize(key.Region),
            Normalize(key.Key),
            Normalize(key.Version));
    }

    public static string Hash(FoundationCacheKey key) =>
        StableHash(Canonicalize(key));

    public static string StableHash(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(bytes);
    }

    public static string StableJsonHash<T>(T payload)
    {
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        return StableHash(json);
    }

    private static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
}
