using Foundation.Dotnet.Application.Audit;
using System.Text;
using System.Text.Json;

namespace Foundation.Dotnet.Hosting.Audit;

internal static class FoundationSignInAuditRedactor
{
    internal static BodyRedactionResult Redact(string? body, string? contentType, FoundationSignInAuditMetadata policy)
    {
        var mediaType = contentType?.Split(';', 2)[0].Trim();
        if (body is null || mediaType is null ||
            !(mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
              mediaType.Equals("text/json", StringComparison.OrdinalIgnoreCase) ||
              mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase)))
            return new("[suppressed]", true);

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return new("[suppressed]", true);

            using var output = new MemoryStream();
            using var writer = new Utf8JsonWriter(output);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            writer.WriteStartObject();
            foreach (var field in document.RootElement.EnumerateObject())
            {
                if (!seen.Add(field.Name))
                    return new("[suppressed]", true);

                if (policy.MaskedFields.Contains(field.Name, StringComparer.OrdinalIgnoreCase))
                {
                    writer.WriteString(field.Name, "***");
                    continue;
                }

                var preserved = policy.PreservedFields.FirstOrDefault(candidate =>
                    string.Equals(candidate.Name, field.Name, StringComparison.OrdinalIgnoreCase));
                if (preserved is null || !MatchesKind(field.Value, preserved.Kind))
                    return new("[suppressed]", true);

                writer.WritePropertyName(field.Name);
                if (field.Value.ValueKind == JsonValueKind.String)
                    writer.WriteStringValue(field.Value.GetString());
                else
                    field.Value.WriteTo(writer);
            }
            writer.WriteEndObject();
            writer.Flush();
            return new(Encoding.UTF8.GetString(output.ToArray()), true);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        {
            return new("[suppressed]", true);
        }
    }

    private static bool MatchesKind(JsonElement value, FoundationSignInAuditFieldKind kind) =>
        value.ValueKind == JsonValueKind.Null || kind switch
        {
            FoundationSignInAuditFieldKind.Text => value.ValueKind == JsonValueKind.String,
            FoundationSignInAuditFieldKind.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            FoundationSignInAuditFieldKind.Integer => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _),
            _ => false
        };
}
