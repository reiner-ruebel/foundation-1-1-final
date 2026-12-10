using Foundation.Dotnet.Application.Audit;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Foundation.Dotnet.Hosting.Audit;

public sealed class DefaultHttpAuditRedactor : IHttpAuditRedactor
{
    private const string RedactedValue = "****";
    private const string SuppressedValue = "[suppressed]";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public HeaderRedactionResult RedactHeaders(
        IReadOnlyDictionary<string, IReadOnlyList<string>> headers,
        FoundationAuditOptions options)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(options);

        var redactedHeaders = ToSet(options.RedactedHeaders);
        var suppressedHeaders = ToSet(options.SuppressedHeaders);
        var changed = false;
        var output = new SortedDictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, values) in headers)
        {
            if (suppressedHeaders.Contains(name))
            {
                output[name] = [SuppressedValue];
                changed = true;
                continue;
            }

            if (redactedHeaders.Contains(name))
            {
                output[name] = [RedactedValue];
                changed = true;
                continue;
            }

            output[name] = values;
        }

        return new HeaderRedactionResult(JsonSerializer.Serialize(output, JsonOptions), changed);
    }

    public BodyRedactionResult RedactBody(
        string? body,
        string? contentType,
        FoundationAuditOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(body) || !IsJsonContent(contentType))
        {
            return new BodyRedactionResult(body, false);
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return new BodyRedactionResult(body, false);
        }

        if (root is null)
        {
            return new BodyRedactionResult(body, false);
        }

        var redactedFields = ToSet(options.RedactedJsonFields);
        var suppressedFields = ToSet(options.SuppressedJsonFields);
        var changed = RedactNode(root, redactedFields, suppressedFields);

        return changed
            ? new BodyRedactionResult(root.ToJsonString(JsonOptions), true)
            : new BodyRedactionResult(body, false);
    }

    private static bool RedactNode(
        JsonNode node,
        ISet<string> redactedFields,
        ISet<string> suppressedFields)
    {
        var changed = false;

        if (node is JsonObject jsonObject)
        {
            foreach (var property in jsonObject.ToList())
            {
                if (suppressedFields.Contains(property.Key))
                {
                    jsonObject[property.Key] = SuppressedValue;
                    changed = true;
                    continue;
                }

                if (redactedFields.Contains(property.Key))
                {
                    jsonObject[property.Key] = RedactedValue;
                    changed = true;
                    continue;
                }

                if (property.Value is not null)
                {
                    changed |= RedactNode(property.Value, redactedFields, suppressedFields);
                }
            }
        }

        if (node is JsonArray jsonArray)
        {
            foreach (var item in jsonArray)
            {
                if (item is not null)
                {
                    changed |= RedactNode(item, redactedFields, suppressedFields);
                }
            }
        }

        return changed;
    }

    private static bool IsJsonContent(string? contentType) =>
        contentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true;

    private static HashSet<string> ToSet(IEnumerable<string> values) =>
        values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
