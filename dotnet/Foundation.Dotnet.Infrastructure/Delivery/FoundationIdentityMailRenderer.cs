using Foundation.Dotnet.Application.Delivery;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Foundation.Dotnet.Infrastructure.Delivery;

public sealed partial class FoundationIdentityMailRenderer
{
    public const string PasswordResetMessageType = "foundation.identity.passwordReset";
    public const string AccountActivationMessageType = "foundation.identity.accountActivation";
    public const string TwoFactorResetMessageType = "foundation.identity.twoFactorReset";
    public const string EmailChangeConfirmationMessageType = "foundation.identity.emailChangeConfirmation";

    private const int MaximumLogoBytes = 128 * 1024;
    private readonly FoundationIdentityMailTemplateManifest manifest;
    private readonly CultureInfo expiryCulture;
    private readonly TimeZoneInfo expiryTimeZone;
    private readonly string expiryTimeZoneDisplayName;

    public FoundationIdentityMailRenderer(FoundationIdentityMailTemplateManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ValidateManifest(manifest);
        this.manifest = manifest;
        expiryCulture = manifest.DateTimeDisplay is null
            ? CultureInfo.InvariantCulture
            : CultureInfo.GetCultureInfo(manifest.DateTimeDisplay.Locale.Trim());
        expiryTimeZone = manifest.DateTimeDisplay is null
            ? TimeZoneInfo.Utc
            : ResolveTimeZone(manifest.DateTimeDisplay.TimeZoneId.Trim());
        expiryTimeZoneDisplayName = manifest.DateTimeDisplay?.TimeZoneDisplayName.Trim() ?? "UTC";
    }

    public FoundationIdentityMailContent? Render(FoundationDeliveryMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var purpose = ResolvePurpose(message.MessageType);
        if (purpose is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(message.ActionUrl))
        {
            throw new InvalidOperationException("Branded identity mail requires an action URL.");
        }

        var actionUrl = message.ActionUrl.Trim();
        if (!Uri.TryCreate(actionUrl, UriKind.Absolute, out var actionUri) ||
            (actionUri.Scheme != Uri.UriSchemeHttps && actionUri.Scheme != Uri.UriSchemeHttp))
        {
            throw new InvalidOperationException("Branded identity mail requires an absolute HTTP or HTTPS action URL.");
        }
        var expiry = message.ExpiresAtUtc is null
            ? null
            : FormatExpiry(message.ExpiresAtUtc.Value);
        var text = BuildTextBody(purpose, actionUrl, expiry);
        var html = BuildHtmlBody(purpose, actionUrl, expiry);

        return new FoundationIdentityMailContent(text, html, [manifest.Logo]);
    }

    private string BuildTextBody(IdentityMailPurpose purpose, string actionUrl, string? expiry)
    {
        var builder = new StringBuilder()
            .AppendLine(manifest.ProductName)
            .AppendLine()
            .AppendLine(purpose.Title)
            .AppendLine()
            .AppendLine(purpose.Explanation)
            .AppendLine()
            .AppendLine($"{purpose.ActionLabel}:")
            .AppendLine(actionUrl)
            .AppendLine()
            .AppendLine(purpose.OneTimeGuidance);

        if (expiry is not null)
        {
            builder
                .AppendLine()
                .Append("This link expires on ")
                .Append(expiry)
                .AppendLine(".");
        }

        return builder
            .AppendLine()
            .AppendLine(purpose.UnexpectedGuidance)
            .AppendLine()
            .AppendLine(manifest.FooterText)
            .ToString();
    }

    private string BuildHtmlBody(IdentityMailPurpose purpose, string actionUrl, string? expiry)
    {
        var productName = Encode(manifest.ProductName);
        var logoAlt = Encode(manifest.LogoAlternativeText);
        var title = Encode(purpose.Title);
        var explanation = Encode(purpose.Explanation);
        var actionLabel = Encode(purpose.ActionLabel);
        var encodedActionUrl = Encode(actionUrl);
        var oneTimeGuidance = Encode(purpose.OneTimeGuidance);
        var unexpectedGuidance = Encode(purpose.UnexpectedGuidance);
        var footer = Encode(manifest.FooterText);
        var expiryBlock = expiry is null
            ? string.Empty
            : $"<p style=\"margin:20px 0 0;color:{manifest.TextColor};font-size:15px;line-height:1.6;\"><strong>Expiry:</strong> {Encode(expiry)}</p>";

        return $$"""
            <!doctype html>
            <html lang="en">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>{{title}}</title>
            </head>
            <body style="margin:0;padding:0;background:{{manifest.OuterBackgroundColor}};font-family:Arial,Helvetica,sans-serif;color:{{manifest.TextColor}};">
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" style="background:{{manifest.OuterBackgroundColor}};padding:28px 12px;">
                <tr>
                  <td align="center">
                    <table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0" style="max-width:620px;background:{{manifest.CardBackgroundColor}};border-collapse:collapse;">
                      <tr>
                        <td style="padding:28px 38px 22px;border-bottom:4px solid {{manifest.AccentColor}};">
                          <img src="cid:{{manifest.Logo.ContentId}}" width="{{manifest.LogoDisplayWidth}}" height="{{manifest.LogoDisplayHeight}}" alt="{{logoAlt}}" style="display:block;border:0;max-width:100%;height:auto;">
                        </td>
                      </tr>
                      <tr>
                        <td style="padding:38px;">
                          <p style="margin:0 0 8px;color:{{manifest.MutedTextColor}};font-size:14px;line-height:1.5;">{{productName}}</p>
                          <h1 style="margin:0 0 22px;color:{{manifest.PrimaryColor}};font-size:30px;line-height:1.2;font-weight:700;">{{title}}</h1>
                          <p style="margin:0 0 26px;color:{{manifest.TextColor}};font-size:16px;line-height:1.65;">{{explanation}}</p>
                          <table role="presentation" cellspacing="0" cellpadding="0" border="0" style="margin:0 0 28px;">
                            <tr>
                              <td bgcolor="{{manifest.PrimaryColor}}" style="border-radius:3px;">
                                <a href="{{encodedActionUrl}}" style="display:inline-block;padding:14px 24px;color:#ffffff;text-decoration:none;font-size:16px;font-weight:700;">{{actionLabel}}</a>
                              </td>
                            </tr>
                          </table>
                          <p style="margin:0 0 8px;color:{{manifest.MutedTextColor}};font-size:14px;line-height:1.55;">If the button does not work, copy and paste this address into your browser:</p>
                          <p style="margin:0;overflow-wrap:anywhere;word-break:break-word;color:{{manifest.PrimaryColor}};font-size:13px;line-height:1.55;"><a href="{{encodedActionUrl}}" style="color:{{manifest.PrimaryColor}};text-decoration:underline;">{{encodedActionUrl}}</a></p>
                          <p style="margin:20px 0 0;color:{{manifest.TextColor}};font-size:15px;line-height:1.6;">{{oneTimeGuidance}}</p>
                          {{expiryBlock}}
                          <div style="margin:28px 0 0;padding:18px 20px;background:#eef8f8;border-left:4px solid {{manifest.AccentColor}};">
                            <p style="margin:0;color:{{manifest.TextColor}};font-size:14px;line-height:1.6;">{{unexpectedGuidance}}</p>
                          </div>
                        </td>
                      </tr>
                      <tr>
                        <td style="padding:20px 38px;background:{{manifest.OuterBackgroundColor}};color:{{manifest.MutedTextColor}};font-size:12px;line-height:1.5;text-align:center;">{{footer}}</td>
                      </tr>
                    </table>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;
    }

    private string FormatExpiry(DateTime value)
    {
        var utcValue = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
        var displayValue = TimeZoneInfo.ConvertTimeFromUtc(utcValue, expiryTimeZone);

        return $"{displayValue.ToString("d MMMM yyyy 'at' HH:mm", expiryCulture)} {expiryTimeZoneDisplayName}";
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    private static IdentityMailPurpose? ResolvePurpose(string messageType) => messageType switch
    {
        PasswordResetMessageType => new(
            "Reset your password",
            "A password reset was requested for your account. Use the button below to choose a new password.",
            "Reset password",
            "This secure link can be used once.",
            "If you did not request this password reset, you can ignore this message."),
        AccountActivationMessageType => new(
            "Activate your account",
            "An account has been created for you. Use the button below to activate it and set your password.",
            "Activate account",
            "This secure activation link can be used once.",
            "If you were not expecting this invitation, you can ignore this message."),
        TwoFactorResetMessageType => new(
            "Reset your authenticator",
            "An authenticator reset was requested for your account. Use the button below to begin secure setup again.",
            "Reset authenticator",
            "This secure link can be used once. If setup is not completed, request a new reset link.",
            "If you did not request this authenticator reset, you can ignore this message."),
        EmailChangeConfirmationMessageType => new(
            "Confirm your new email address",
            "An administrator changed the email address on your account. Confirm the new address before signing in or recovering your password.",
            "Confirm email address",
            "This secure link can be used once.",
            "If you did not expect this change, contact your administrator."),
        _ => null
    };

    private static void ValidateManifest(FoundationIdentityMailTemplateManifest manifest)
    {
        RequireText(manifest.ContractVersion, nameof(manifest.ContractVersion), 64);
        RequireText(manifest.ProductName, nameof(manifest.ProductName), 160);
        RequireText(manifest.LogoAlternativeText, nameof(manifest.LogoAlternativeText), 160);
        RequireText(manifest.FooterText, nameof(manifest.FooterText), 240);

        if (manifest.DateTimeDisplay is not null)
        {
            RequireText(manifest.DateTimeDisplay.Locale, nameof(manifest.DateTimeDisplay.Locale), 64);
            RequireText(manifest.DateTimeDisplay.TimeZoneId, nameof(manifest.DateTimeDisplay.TimeZoneId), 128);
            RequireText(manifest.DateTimeDisplay.TimeZoneDisplayName, nameof(manifest.DateTimeDisplay.TimeZoneDisplayName), 64);

            try
            {
                _ = CultureInfo.GetCultureInfo(manifest.DateTimeDisplay.Locale.Trim());
            }
            catch (CultureNotFoundException exception)
            {
                throw new InvalidOperationException("Identity-mail date/time locale is invalid.", exception);
            }

            try
            {
                _ = ResolveTimeZone(manifest.DateTimeDisplay.TimeZoneId.Trim());
            }
            catch (TimeZoneNotFoundException exception)
            {
                throw new InvalidOperationException("Identity-mail date/time zone is unavailable.", exception);
            }
            catch (InvalidTimeZoneException exception)
            {
                throw new InvalidOperationException("Identity-mail date/time zone is invalid.", exception);
            }
        }

        if (manifest.LogoDisplayWidth is < 1 or > 600 || manifest.LogoDisplayHeight is < 1 or > 300)
        {
            throw new InvalidOperationException("Identity-mail logo display dimensions are outside the allowed range.");
        }

        foreach (var (name, value) in new[]
                 {
                     (nameof(manifest.OuterBackgroundColor), manifest.OuterBackgroundColor),
                     (nameof(manifest.CardBackgroundColor), manifest.CardBackgroundColor),
                     (nameof(manifest.PrimaryColor), manifest.PrimaryColor),
                     (nameof(manifest.AccentColor), manifest.AccentColor),
                     (nameof(manifest.TextColor), manifest.TextColor),
                     (nameof(manifest.MutedTextColor), manifest.MutedTextColor)
                 })
        {
            if (!ColorPattern().IsMatch(value ?? string.Empty))
            {
                throw new InvalidOperationException($"Identity-mail {name} must be a six-digit hexadecimal color.");
            }
        }

        if (!ContentIdPattern().IsMatch(manifest.Logo.ContentId ?? string.Empty))
        {
            throw new InvalidOperationException("Identity-mail logo content ID is invalid.");
        }

        if (!string.Equals(manifest.Logo.MediaType, "image/png", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Identity-mail logo must use image/png.");
        }

        var bytes = manifest.Logo.Content.Span;
        if (bytes.Length is < 8 or > MaximumLogoBytes ||
            !bytes[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            throw new InvalidOperationException("Identity-mail logo must be a bounded PNG resource.");
        }
    }

    private static void RequireText(string value, string name, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength)
        {
            throw new InvalidOperationException($"Identity-mail {name} is required and must not exceed {maximumLength} characters.");
        }
    }

    private static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var direct))
        {
            return direct;
        }

        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var windowsId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(windowsId, out var windows))
        {
            return windows;
        }

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZoneId, out var ianaId) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(ianaId, out var iana))
        {
            return iana;
        }

        throw new TimeZoneNotFoundException($"Time zone '{timeZoneId}' is unavailable.");
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorPattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex ContentIdPattern();

    private sealed record IdentityMailPurpose(
        string Title,
        string Explanation,
        string ActionLabel,
        string OneTimeGuidance,
        string UnexpectedGuidance);
}
