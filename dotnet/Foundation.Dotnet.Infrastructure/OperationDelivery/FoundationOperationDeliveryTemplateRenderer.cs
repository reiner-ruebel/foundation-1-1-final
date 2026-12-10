using Foundation.Dotnet.Application.OperationDelivery;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace Foundation.Dotnet.Infrastructure.OperationDelivery;

internal static partial class FoundationOperationDeliveryTemplateRenderer
{
    private const int MaxTemplateLength = 16 * 1024;
    public static void ValidateTemplate(FoundationOperationDeliveryTemplate template)
    {
        FoundationOperationDeliverySafetyPolicy.ValidateSafeIdentifier(template.Key, nameof(template.Key), 128);

        if (template.Version <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(template), "Template versions must be greater than zero.");
        }

        ValidateTemplateText(template.SubjectTemplate, nameof(template.SubjectTemplate));
        ValidateTemplateText(template.HtmlTemplate, nameof(template.HtmlTemplate));
        ValidateTemplateText(template.TextTemplate, nameof(template.TextTemplate));
        var declared = template.DeclaredDataKeys ?? throw new ArgumentException("Template data keys are required.", nameof(template));
        if (declared.Count > FoundationOperationDeliverySafetyPolicy.MaxTemplateDataKeyCount ||
            declared.Distinct(StringComparer.Ordinal).Count() != declared.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(template), "Template data keys must be a small distinct set.");
        }

        foreach (var key in declared)
        {
            ValidateDataKey(key);
        }

        var kinds = template.DataKinds ?? new Dictionary<string, FoundationOperationDeliveryTemplateDataKind>();
        if (kinds.Keys.Any(key => !declared.Contains(key, StringComparer.Ordinal)) ||
            kinds.Values.Any(kind => !Enum.IsDefined(kind)))
        {
            throw new InvalidOperationException("Operation delivery template data kinds must target declared keys and use known values.");
        }

        ValidateTokens(template, declared);
    }

    public static IReadOnlyDictionary<string, string> ValidateTemplateData(
        FoundationOperationDeliveryTemplate template,
        IReadOnlyDictionary<string, string> supplied)
    {
        ArgumentNullException.ThrowIfNull(supplied);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in supplied)
        {
            ValidateDataKey(pair.Key);
            var kind = template.DataKinds?.GetValueOrDefault(pair.Key) ??
                       FoundationOperationDeliveryTemplateDataKind.PlainText;
            switch (kind)
            {
                case FoundationOperationDeliveryTemplateDataKind.PlainText:
                    FoundationOperationDeliverySafetyPolicy.ValidateTemplateDataValue(pair.Value, nameof(supplied));
                    break;
                case FoundationOperationDeliveryTemplateDataKind.DisplayText:
                    FoundationOperationDeliverySafetyPolicy.ValidateDisplayText(pair.Value, nameof(supplied));
                    break;
                case FoundationOperationDeliveryTemplateDataKind.SafeFileNameList:
                    FoundationOperationDeliverySafetyPolicy.ValidateSafeFileNameList(pair.Value, nameof(supplied));
                    break;
                default:
                    throw new InvalidOperationException("Operation delivery template data kind is not supported.");
            }

            values.Add(pair.Key, pair.Value);
        }

        FoundationOperationDeliverySafetyPolicy.ValidateTemplateDataAggregate(values, nameof(supplied));

        var expected = template.DeclaredDataKeys.ToHashSet(StringComparer.Ordinal);
        if (!expected.SetEquals(values.Keys))
        {
            throw new InvalidOperationException("Operation delivery template data must contain every declared key and no undeclared key.");
        }

        return values;
    }

    public static FoundationOperationDeliveryRenderedTemplate Render(
        FoundationOperationDeliveryTemplate template,
        IReadOnlyDictionary<string, string> values,
        string? actionUrl)
    {
        var validated = ValidateTemplateData(template, values);
        if (UsesActionUrl(template) && !IsSafeActionUrl(actionUrl))
        {
            throw new FoundationOperationDeliveryRenderingException("The template requires a validated resolved action URL.");
        }

        var subject = RenderText(template.SubjectTemplate, validated, actionUrl, encodeHtml: false);
        if (subject.Length == 0 || subject.Length > 998 || subject.Contains('\r') || subject.Contains('\n'))
        {
            throw new FoundationOperationDeliveryRenderingException("Rendered delivery subjects must be bounded single-line text.");
        }

        return new FoundationOperationDeliveryRenderedTemplate(
            subject,
            RenderText(template.HtmlTemplate, validated, actionUrl, encodeHtml: true),
            RenderText(template.TextTemplate, validated, actionUrl, encodeHtml: false));
    }

    public static bool UsesActionUrl(FoundationOperationDeliveryTemplate template) =>
        TokenPattern().Matches(template.SubjectTemplate)
            .Concat(TokenPattern().Matches(template.HtmlTemplate))
            .Concat(TokenPattern().Matches(template.TextTemplate))
            .Any(match => string.Equals(match.Groups[1].Value, "actionUrl", StringComparison.Ordinal));

    private static void ValidateTokens(FoundationOperationDeliveryTemplate template, IReadOnlyCollection<string> declared)
    {
        var allowed = declared.Append("actionUrl").ToHashSet(StringComparer.Ordinal);
        foreach (var match in TokenPattern().Matches(template.SubjectTemplate)
                     .Concat(TokenPattern().Matches(template.HtmlTemplate))
                     .Concat(TokenPattern().Matches(template.TextTemplate)))
        {
            if (!allowed.Contains(match.Groups[1].Value))
            {
                throw new InvalidOperationException("Operation delivery templates may use only declared data keys and actionUrl.");
            }
        }
    }

    private static string RenderText(string template, IReadOnlyDictionary<string, string> values, string? actionUrl, bool encodeHtml) =>
        TokenPattern().Replace(template, match =>
        {
            var token = match.Groups[1].Value;
            var value = string.Equals(token, "actionUrl", StringComparison.Ordinal) ? actionUrl! : values[token];
            return encodeHtml ? HtmlEncoder.Default.Encode(value) : value;
        });

    private static bool IsSafeActionUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
        !string.IsNullOrWhiteSpace(uri.Host) &&
        !value!.Contains('\r') && !value.Contains('\n');

    private static void ValidateTemplateText(string? value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxTemplateLength)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Template text must be non-empty and bounded.");
        }
    }

    private static void ValidateDataKey(string? value)
    {
        FoundationOperationDeliverySafetyPolicy.ValidateSafeIdentifier(value, nameof(value), 128);
    }

    [GeneratedRegex(@"\{\{([A-Za-z][A-Za-z0-9_.-]{0,127})\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();
}

internal sealed record FoundationOperationDeliveryRenderedTemplate(string Subject, string HtmlBody, string TextBody);

internal sealed class FoundationOperationDeliveryRenderingException(string message) : InvalidOperationException(message);
