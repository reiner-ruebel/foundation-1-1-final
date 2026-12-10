using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Foundation.Dotnet.Infrastructure.OperationDelivery;

/// <summary>
/// The single durable-input boundary for generic operation-delivery data.
/// Template source is code-owned, but caller-provided values and the small set
/// of labels that can enter evidence must remain plain, bounded text.
/// </summary>
internal static partial class FoundationOperationDeliverySafetyPolicy
{
    internal const int MaxTemplateDataValueLength = 256;
    internal const int MaxFileNameListLength = 8192;
    internal const int MaxFileNameListItemCount = 100;
    internal const int MaxFileNameLength = 240;
    internal const int MaxTemplateDataKeyCount = 16;
    internal const int MaxSerializedTemplateDataLength = 16384;

    public static void ValidateSafeIdentifier(string? value, string parameterName, int maxLength)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        var normalized = value.Trim();
        if (normalized.Length > maxLength || !IdentifierPattern().IsMatch(normalized))
        {
            throw new ArgumentOutOfRangeException(parameterName, "Delivery identifiers must be bounded generic identifier values.");
        }

        ValidateSafeContent(normalized, parameterName, "Delivery identifiers must not contain URL, markup, credential, or security material.");
    }

    public static void ValidateTemplateDataValue(string? value, string parameterName)
    {
        if (value is null || value.Length > MaxTemplateDataValueLength)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Template data values must be bounded non-null plain text.");
        }

        ValidateSafeContent(value, parameterName, "Template data values must be plain text without URLs, markup, credential, or security material.", rejectBareDirectUrl: true);
    }

    public static void ValidateDisplayText(string? value, string parameterName)
    {
        if (value is null || value.Length > MaxTemplateDataValueLength || value.Any(char.IsControl))
        {
            throw new ArgumentOutOfRangeException(parameterName, "Display values must be bounded printable text.");
        }
    }

    public static void ValidateSafeFileNameList(string? value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxFileNameListLength || value.Contains('\r'))
        {
            throw new ArgumentOutOfRangeException(parameterName, "File-name lists must be non-empty bounded text.");
        }

        var items = value.Split('\n');
        if (items.Length is < 1 or > MaxFileNameListItemCount ||
            items.Any(item => string.IsNullOrWhiteSpace(item) ||
                              item.Length > MaxFileNameLength ||
                              item is "." or ".." ||
                              item.StartsWith('/') ||
                              item.StartsWith('\\') ||
                              item.Contains('/') ||
                              item.Contains('\\') ||
                              item.Contains(':') ||
                              item.Any(char.IsControl)))
        {
            throw new ArgumentOutOfRangeException(parameterName, "Every file-name-list item must be a bounded safe leaf name.");
        }
    }

    public static void ValidateTemplateDataAggregate(IReadOnlyDictionary<string, string> values, string parameterName)
    {
        if (values.Count > MaxTemplateDataKeyCount)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Template data must contain a small bounded number of values.");
        }

        var serialized = JsonSerializer.Serialize(values);
        ValidateSerializedTemplateData(serialized, parameterName);
    }

    public static void ValidateSerializedTemplateData(string serialized, string parameterName)
    {
        if (serialized.Length > MaxSerializedTemplateDataLength ||
            Encoding.UTF8.GetByteCount(serialized) > MaxSerializedTemplateDataLength)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Serialized template data must remain within the durable aggregate bound.");
        }
    }

    public static void ValidateEvidenceLabel(string? value, string parameterName, int maxLength)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        var normalized = value.Trim();
        if (normalized.Length > maxLength || normalized.Contains('@'))
        {
            throw new ArgumentOutOfRangeException(parameterName, "Evidence labels must be bounded redacted text.");
        }

        ValidateSafeContent(normalized, parameterName, "Evidence labels must be plain text without URLs, markup, credential, or security material.", rejectBareDirectUrl: true);
        // Evidence labels are redacted descriptors, never exception, status, or
        // provider-failure prose. Failure details belong only in protected logs.
        if (ProviderFailurePattern().IsMatch(normalized))
        {
            throw new ArgumentOutOfRangeException(parameterName, "Evidence labels must not contain provider failure content.");
        }
    }

    public static void ValidateOpaqueActionReference(string? value, string parameterName, int maxLength)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        var normalized = value.Trim();
        if (normalized.Length > maxLength || !OpaqueReferencePattern().IsMatch(normalized))
        {
            throw new ArgumentOutOfRangeException(parameterName, "Action references must be bounded opaque non-URL identifiers.");
        }

        ValidateSafeContent(normalized, parameterName, "Action references must not contain URL, markup, credential, or security material.", rejectBareDirectUrl: true);
    }

    private static void ValidateSafeContent(string value, string parameterName, string message, bool rejectBareDirectUrl = false)
    {
        if (value.Any(char.IsControl) || UrlPattern().IsMatch(value) || MarkupPattern().IsMatch(value) ||
            MessageHeaderPattern().IsMatch(value) || SensitiveTermPattern().IsMatch(value) ||
            (rejectBareDirectUrl && BareDirectUrlPattern().IsMatch(value)))
        {
            throw new ArgumentOutOfRangeException(parameterName, message);
        }
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_.-]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierPattern();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_.:-]{0,255}$", RegexOptions.CultureInvariant)]
    private static partial Regex OpaqueReferencePattern();

    [GeneratedRegex(@"(?:\b(?:https?|ftp|file|mailto|javascript|data):(?:/{0,2})|\bwww\.|//[A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlPattern();

    // A direct value that is only a host/domain and optional path is not
    // ordinary display text. Namespace-like generic identifiers are checked
    // separately and intentionally do not use this URL-only value rule.
    [GeneratedRegex(@"^\s*(?:(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,63}|localhost|(?:\d{1,3}\.){3}\d{1,3})(?::\d{1,5})?(?:[/?#][^\s]*)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BareDirectUrlPattern();

    [GeneratedRegex(@"<\s*/?\s*[A-Za-z!][^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex MarkupPattern();

    [GeneratedRegex(@"^\s*(?:from|to|cc|bcc|subject|content-type|mime-version|body|message(?:[-\s]?body)?|html|text)\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MessageHeaderPattern();

    [GeneratedRegex(@"password|passcode|secret|credential|token|reset|security|authorization|bearer|api[\s_.-]?key|access[\s_.-]?key|csrf|otp", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveTermPattern();

    [GeneratedRegex(@"(?:\b[A-Za-z0-9._-]*(?:exception|error|failure)\b|\b(?:failed|rejected|denied|timeout|unavailable|refused)\b|\b(?:smtp|provider|transport|network|socket|http)\b(?:\s*[:=-]|\s+.*\b(?:status|response|failure|error)\b)|\b[45]\d{2}\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ProviderFailurePattern();
}
