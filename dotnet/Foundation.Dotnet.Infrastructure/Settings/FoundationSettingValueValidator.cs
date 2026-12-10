using Foundation.Dotnet.Application.Settings;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.Settings;

internal static class FoundationSettingValueValidator
{
    public static string Validate(
        FoundationSettingDefinition definition,
        string valueJson)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(valueJson);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"Foundation setting '{definition.AppId}.{definition.Key}' value must be valid JSON.",
                ex);
        }

        using (document)
        {
            var root = document.RootElement;
            switch (definition.ValueType)
            {
                case FoundationSettingValueType.Boolean:
                    RequireKind(definition, root, JsonValueKind.True, JsonValueKind.False);
                    break;
                case FoundationSettingValueType.String:
                    RequireKind(definition, root, JsonValueKind.String);
                    ValidateAllowedValue(definition, root.GetString());
                    break;
                case FoundationSettingValueType.Enum:
                    RequireKind(definition, root, JsonValueKind.String);
                    ValidateAllowedValue(definition, root.GetString());
                    break;
                case FoundationSettingValueType.Number:
                    RequireKind(definition, root, JsonValueKind.Number);
                    break;
                case FoundationSettingValueType.Json:
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Foundation setting '{definition.AppId}.{definition.Key}' value type '{definition.ValueType}' is not supported.");
            }
        }

        return valueJson.Trim();
    }

    private static void RequireKind(
        FoundationSettingDefinition definition,
        JsonElement element,
        params JsonValueKind[] allowedKinds)
    {
        if (!allowedKinds.Contains(element.ValueKind))
        {
            var expected = string.Join(", ", allowedKinds);
            throw new InvalidOperationException(
                $"Foundation setting '{definition.AppId}.{definition.Key}' expects JSON kind '{expected}' but received '{element.ValueKind}'.");
        }
    }

    private static void ValidateAllowedValue(
        FoundationSettingDefinition definition,
        string? value)
    {
        if (definition.AllowedValues.Count == 0)
        {
            return;
        }

        if (value is null || !definition.AllowedValues.Contains(value, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Foundation setting '{definition.AppId}.{definition.Key}' value '{value}' is not allowed.");
        }
    }
}
