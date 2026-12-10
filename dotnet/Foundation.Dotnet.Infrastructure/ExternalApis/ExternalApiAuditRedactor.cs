using Foundation.Dotnet.Application.ExternalApis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

public sealed class ExternalApiAuditRedactor : IExternalApiAuditRedactor
{
    private const string RedactedValue = "****";
    private const int MaximumHeaderCount = 8;
    private const int MaximumHeaderValues = 4;
    private const int MaximumHeaderValueCharacters = 128;
    private const int MaximumHeaderJsonBytes = 32768;
    private const int MaximumQueryNameCount = 64;
    private const int MaximumQueryNameCharacters = 128;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly string[] MandatorySensitiveHeaders =
    [
        "Authorization", "Cookie", "Set-Cookie", "X-Api-Key", "Proxy-Authorization"
    ];
    private static readonly string[] MandatorySensitiveJsonFields =
    [
        "password", "apiKey", "accessToken", "refreshToken", "totpSecret", "secret",
        "clientSecret", "connectionString", "token", "authorization", "cookie"
    ];

    public ExternalApiAuditBodyEvidence RedactBody(
        string? body,
        bool capture,
        int maximumBytes,
        IReadOnlyCollection<string> allowedJsonPointers,
        IReadOnlyCollection<string> sensitiveJsonFields,
        DateTime completedAtUtc)
    {
        if (!capture)
        {
            return new(ExternalApiAuditBodyState.NotCaptured, null, 0, 0, null, false, null);
        }

        if (maximumBytes is < 1 or > ExternalApiAuditOptions.MaximumBodyBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maximumBytes),
                $"Audit body limit must be between 1 and {ExternalApiAuditOptions.MaximumBodyBytes} bytes.");
        }

        var originalByteCount = Encoding.UTF8.GetByteCount(body ?? string.Empty);
        if (string.IsNullOrWhiteSpace(body))
        {
            return BuildCaptured(string.Empty, originalByteCount, maximumBytes, completedAtUtc, ExternalApiAuditBodyState.Empty);
        }

        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return new(
                ExternalApiAuditBodyState.Unsupported,
                null,
                originalByteCount,
                0,
                null,
                false,
                null);
        }

        var allowed = allowedJsonPointers
            .Where(pointer => !string.IsNullOrWhiteSpace(pointer))
            .ToArray();
        var sensitive = sensitiveJsonFields
            .Concat(MandatorySensitiveJsonFields)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var redacted = RedactNode(parsed, string.Empty, null, allowed, sensitive);
        var serialized = redacted?.ToJsonString(JsonOptions) ?? "null";
        return BuildCaptured(
            serialized,
            originalByteCount,
            maximumBytes,
            completedAtUtc,
            ExternalApiAuditBodyState.Captured);
    }

    public string RedactHeaders(
        IReadOnlyDictionary<string, IReadOnlyList<string>> headers,
        IReadOnlyCollection<string> includedHeaders,
        IReadOnlyCollection<string> sensitiveHeaders)
    {
        var included = includedHeaders
            .Where(ExternalApiAuditOptions.SafeHeaderNames.Contains)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sensitive = sensitiveHeaders
            .Concat(MandatorySensitiveHeaders)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new SortedDictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        var candidates = headers
            .Where(item => included.Contains(item.Key))
            .OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var truncated = candidates.Length > MaximumHeaderCount;
        foreach (var (name, values) in candidates.Take(MaximumHeaderCount))
        {
            truncated |= values.Count > MaximumHeaderValues ||
                values.Any(value => value.EnumerateRunes().Count() > MaximumHeaderValueCharacters);
            result[name] = sensitive.Contains(name)
                ? [RedactedValue]
                : values
                    .Take(MaximumHeaderValues)
                    .Select(value => TruncateCharacters(value, MaximumHeaderValueCharacters))
                    .ToArray();
        }

        if (truncated)
        {
            result["_truncated"] = ["true"];
        }

        var serialized = JsonSerializer.Serialize(result, JsonOptions);
        return Encoding.UTF8.GetByteCount(serialized) <= MaximumHeaderJsonBytes
            ? serialized
            : "{\"_truncated\":[\"true\"]}";
    }

    public string CaptureQueryNames(IEnumerable<string> names)
    {
        var safe = names
            .Where(IsSafeQueryName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .Take(MaximumQueryNameCount)
            .ToArray();
        return JsonSerializer.Serialize(safe, JsonOptions);
    }

    private static ExternalApiAuditBodyEvidence BuildCaptured(
        string completeRedacted,
        long originalByteCount,
        int maximumBytes,
        DateTime completedAtUtc,
        ExternalApiAuditBodyState unboundedState)
    {
        var redactedBytes = Encoding.UTF8.GetBytes(completeRedacted);
        var truncated = redactedBytes.LongLength > maximumBytes;
        var content = truncated ? TruncateUtf8(completeRedacted, maximumBytes) : completeRedacted;
        var digest = Convert.ToHexString(SHA256.HashData(redactedBytes)).ToLowerInvariant();

        return new(
            truncated ? ExternalApiAuditBodyState.Truncated : unboundedState,
            content,
            originalByteCount,
            redactedBytes.LongLength,
            digest,
            truncated,
            completedAtUtc.AddDays(7));
    }

    private static JsonNode? RedactNode(
        JsonNode? node,
        string pointer,
        string? propertyName,
        IReadOnlyCollection<string> allowedPointers,
        ISet<string> sensitiveFields)
    {
        if (propertyName is not null && sensitiveFields.Contains(propertyName))
        {
            return JsonValue.Create(RedactedValue);
        }

        if (node is null)
        {
            return IsPointerAllowed(pointer, allowedPointers)
                ? null
                : JsonValue.Create(RedactedValue);
        }

        if (node is JsonObject obj)
        {
            var result = new JsonObject();
            foreach (var property in obj)
            {
                var childPointer = string.Concat(pointer, "/", EscapePointerSegment(property.Key));
                result[property.Key] = RedactNode(
                    property.Value,
                    childPointer,
                    property.Key,
                    allowedPointers,
                    sensitiveFields);
            }

            return result;
        }

        if (node is JsonArray array)
        {
            var result = new JsonArray();
            for (var index = 0; index < array.Count; index++)
            {
                result.Add(RedactNode(
                    array[index],
                    string.Concat(pointer, "/", index.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    propertyName: null,
                    allowedPointers,
                    sensitiveFields));
            }

            return result;
        }

        return IsPointerAllowed(pointer, allowedPointers)
            ? node.DeepClone()
            : JsonValue.Create(RedactedValue);
    }

    private static bool IsPointerAllowed(string pointer, IEnumerable<string> allowedPointers)
    {
        var actual = PointerSegments(pointer);
        foreach (var candidate in allowedPointers)
        {
            var allowed = PointerSegments(candidate);
            if (allowed.Length == actual.Length &&
                allowed.Zip(actual).All(pair => pair.First == "*" || string.Equals(pair.First, pair.Second, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    private static string[] PointerSegments(string pointer) =>
        pointer.Length == 0 ? [] : pointer[1..].Split('/', StringSplitOptions.None);

    private static string EscapePointerSegment(string value) =>
        value.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

    private static string TruncateUtf8(string value, int maximumBytes)
    {
        var builder = new StringBuilder(value.Length);
        var used = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (used + rune.Utf8SequenceLength > maximumBytes)
            {
                break;
            }

            builder.Append(rune.ToString());
            used += rune.Utf8SequenceLength;
        }

        return builder.ToString();
    }

    private static string TruncateCharacters(string value, int maximumCharacters) =>
        string.Concat(value.EnumerateRunes().Take(maximumCharacters).Select(rune => rune.ToString()));

    private static bool IsSafeQueryName(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= MaximumQueryNameCharacters &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '.');
}
