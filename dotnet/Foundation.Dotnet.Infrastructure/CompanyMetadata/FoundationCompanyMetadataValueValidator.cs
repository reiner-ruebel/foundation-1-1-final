using Foundation.Dotnet.Application.CompanyMetadata;
using Foundation.Dotnet.Application.Exceptions;
using Microsoft.AspNetCore.Http;
using System.Globalization;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.CompanyMetadata;

internal static class FoundationCompanyMetadataValueValidator
{
    public static string ValidateForRegistration(
        FoundationCompanyMetadataDefinition definition,
        string valueJson)
    {
        try
        {
            return Validate(definition, valueJson);
        }
        catch (FoundationProblemException exception)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }
    }

    public static string ValidateForRequest(
        FoundationCompanyMetadataDefinition definition,
        string valueJson) =>
        Validate(definition, valueJson);

    private static string Validate(
        FoundationCompanyMetadataDefinition definition,
        string valueJson)
    {
        if (string.IsNullOrWhiteSpace(valueJson))
        {
            throw ValidationProblem(definition, "value must not be empty.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(valueJson);
        }
        catch (JsonException)
        {
            throw ValidationProblem(definition, "value must be valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            switch (definition.ValueType)
            {
                case FoundationCompanyMetadataValueType.Boolean:
                    RequireKind(definition, root, JsonValueKind.True, JsonValueKind.False);
                    break;
                case FoundationCompanyMetadataValueType.String:
                    RequireKind(definition, root, JsonValueKind.String);
                    ValidateAllowedValue(definition, root.GetString());
                    break;
                case FoundationCompanyMetadataValueType.Integer:
                    RequireKind(definition, root, JsonValueKind.Number);
                    if (!root.TryGetInt64(out var integerValue))
                    {
                        throw ValidationProblem(definition, "value must be an integer.");
                    }

                    ValidateInteger(definition, integerValue);

                    break;
                case FoundationCompanyMetadataValueType.Decimal:
                    RequireKind(definition, root, JsonValueKind.Number);
                    ValidateDecimal(definition, root);
                    break;
                case FoundationCompanyMetadataValueType.Enum:
                    RequireKind(definition, root, JsonValueKind.String);
                    ValidateAllowedValue(definition, root.GetString());
                    break;
                case FoundationCompanyMetadataValueType.Json:
                    break;
                default:
                    throw ValidationProblem(definition, $"value type '{definition.ValueType}' is not supported.");
            }
        }

        return valueJson.Trim();
    }

    private static void ValidateInteger(
        FoundationCompanyMetadataDefinition definition,
        long value)
    {
        if (definition.MinimumInteger is not null && value < definition.MinimumInteger.Value)
        {
            throw ValidationProblem(
                definition,
                $"value must be greater than or equal to {definition.MinimumInteger.Value.ToString(CultureInfo.InvariantCulture)}.");
        }

        if (definition.MaximumInteger is not null && value > definition.MaximumInteger.Value)
        {
            throw ValidationProblem(
                definition,
                $"value must be less than or equal to {definition.MaximumInteger.Value.ToString(CultureInfo.InvariantCulture)}.");
        }
    }

    private static void RequireKind(
        FoundationCompanyMetadataDefinition definition,
        JsonElement element,
        params JsonValueKind[] allowedKinds)
    {
        if (allowedKinds.Contains(element.ValueKind))
        {
            return;
        }

        var expected = string.Join(", ", allowedKinds);
        throw ValidationProblem(
            definition,
            $"expects JSON kind '{expected}' but received '{element.ValueKind}'.");
    }

    private static void ValidateAllowedValue(
        FoundationCompanyMetadataDefinition definition,
        string? value)
    {
        if (definition.AllowedValues.Count == 0)
        {
            return;
        }

        if (value is null || !definition.AllowedValues.Contains(value, StringComparer.Ordinal))
        {
            throw ValidationProblem(definition, $"value '{value}' is not allowed.");
        }
    }

    private static void ValidateDecimal(
        FoundationCompanyMetadataDefinition definition,
        JsonElement element)
    {
        var raw = element.GetRawText();
        if (!decimal.TryParse(
                raw,
                NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign | NumberStyles.AllowExponent,
                CultureInfo.InvariantCulture,
                out var value))
        {
            throw ValidationProblem(definition, "value must be a decimal number.");
        }

        if (definition.MinimumDecimal is not null && value < definition.MinimumDecimal.Value)
        {
            throw ValidationProblem(
                definition,
                $"value must be greater than or equal to {definition.MinimumDecimal.Value.ToString(CultureInfo.InvariantCulture)}.");
        }

        if (definition.MaximumDecimal is not null && value > definition.MaximumDecimal.Value)
        {
            throw ValidationProblem(
                definition,
                $"value must be less than or equal to {definition.MaximumDecimal.Value.ToString(CultureInfo.InvariantCulture)}.");
        }

        if (definition.DecimalScale is not null && GetDecimalScale(value) > definition.DecimalScale.Value)
        {
            throw ValidationProblem(
                definition,
                $"value must not have more than {definition.DecimalScale.Value.ToString(CultureInfo.InvariantCulture)} decimal places.");
        }
    }

    private static int GetDecimalScale(decimal value)
    {
        var bits = decimal.GetBits(value);
        return (bits[3] >> 16) & 0x7F;
    }

    private static FoundationProblemException ValidationProblem(
        FoundationCompanyMetadataDefinition definition,
        string detail) =>
        new(
            StatusCodes.Status422UnprocessableEntity,
            "Invalid company metadata value",
            $"Foundation company metadata '{definition.AppId}.{definition.Key}' {detail}",
            "https://foundation.dotnet/problems/company-metadata-validation");
}
