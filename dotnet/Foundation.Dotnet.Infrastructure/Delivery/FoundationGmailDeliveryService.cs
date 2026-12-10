using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.OperationDelivery;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Foundation.Dotnet.Infrastructure.Delivery;

public interface IFoundationGmailSender
{
    Task<string> SendAsync(FoundationGmailDeliveryOptions options, string rawMessage, CancellationToken cancellationToken);
}

/// <summary>Gmail API delivery with the same identity content as the other transports.</summary>
public sealed class FoundationGmailDeliveryService(
    IOptions<FoundationDeliveryOptions> options,
    IFoundationGmailSender sender,
    IEnumerable<IFoundationIdentityMailTemplateProvider> templates) : IFoundationDeliveryService, IFoundationOperationDeliveryMultipartSender
{
    public async Task<FoundationDeliveryResult> DeliverAsync(FoundationDeliveryMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        var providers = templates.ToArray();
        if (providers.Length > 1) throw new InvalidOperationException("Only one Foundation identity-mail template provider may be registered.");
        var content = providers.Length == 1 ? new FoundationIdentityMailRenderer(providers[0].Manifest).Render(message) : null;
        var id = await SendContentAsync(message.Recipient, message.Subject,
            content?.TextBody ?? FoundationMailTextBuilder.BuildTextBody(message),
            content?.HtmlBody, content?.InlineResources, cancellationToken);
        return new(true, "Gmail", id);
    }

    public async Task SendAsync(FoundationOperationDeliveryMultipartMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (string.IsNullOrWhiteSpace(message.HtmlBody) || string.IsNullOrWhiteSpace(message.TextBody))
            throw new InvalidOperationException("Operation delivery requires both HTML and plain-text message alternatives.");
        await SendContentAsync(message.RecipientAddress, message.Subject, message.TextBody, message.HtmlBody, null, cancellationToken);
    }

    private async Task<string> SendContentAsync(string recipient, string subject, string text, string? html,
        IReadOnlyList<FoundationMailInlineResource>? resources, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var delivery = options.Value;
        if (!delivery.Enabled || delivery.Mode != FoundationDeliveryMode.Gmail)
            throw new InvalidOperationException("Gmail delivery is not selected and enabled.");
        if (ValidateOptions(delivery.Gmail).Count != 0)
            throw new InvalidOperationException("Gmail delivery configuration is incomplete or invalid.");
        if (!IsAddress(recipient) || string.IsNullOrWhiteSpace(subject) || subject.Any(char.IsControl))
            throw new InvalidOperationException("Mail recipient or subject is invalid.");
        if (delivery.Gmail.AllowedRecipients.Count > 0 && !delivery.Gmail.AllowedRecipients.Contains(recipient, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Gmail recipient is outside this installation's configured allowlist.");

        using var mail = new MimeMessage();
        mail.From.Add(new MailboxAddress(delivery.Gmail.FromName ?? string.Empty, delivery.Gmail.FromAddress));
        mail.To.Add(MailboxAddress.Parse(recipient));
        mail.Subject = subject;
        var body = new BodyBuilder { TextBody = text, HtmlBody = html };
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var resource in resources ?? [])
        {
            if (string.IsNullOrWhiteSpace(html) || string.IsNullOrWhiteSpace(resource.ContentId) ||
                !System.Text.RegularExpressions.Regex.IsMatch(resource.ContentId, "^[A-Za-z0-9][A-Za-z0-9._-]{0,127}$") ||
                !ids.Add(resource.ContentId) || !resource.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ||
                resource.Content.IsEmpty || resource.Content.Length > 256 * 1024)
                throw new InvalidOperationException("Mail inline resource is invalid.");
            var part = body.LinkedResources.Add(resource.ContentId, resource.Content.ToArray(), ContentType.Parse(resource.MediaType));
            part.ContentId = resource.ContentId;
        }
        mail.Body = body.ToMessageBody();
        using var stream = new MemoryStream();
        await mail.WriteToAsync(stream, cancellationToken);
        var raw = Convert.ToBase64String(stream.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return await sender.SendAsync(delivery.Gmail, raw, cancellationToken);
    }

    public static IReadOnlyList<string> ValidateOptions(FoundationGmailDeliveryOptions options)
    {
        var issues = new List<string>();
        if (!IsAddress(options.FromAddress)) issues.Add("Foundation:Delivery:Gmail:FromAddress must be a mailbox address.");
        if (options.FromName?.Any(char.IsControl) == true) issues.Add("Foundation:Delivery:Gmail:FromName is invalid.");
        if (string.IsNullOrWhiteSpace(options.ClientId)) issues.Add("Foundation:Delivery:Gmail:ClientId is required.");
        if (string.IsNullOrWhiteSpace(options.ClientSecret)) issues.Add("Foundation:Delivery:Gmail:ClientSecret is required.");
        if (string.IsNullOrWhiteSpace(options.RefreshToken)) issues.Add("Foundation:Delivery:Gmail:RefreshToken is required.");
        if (options.TimeoutSeconds is < 1 or > 120) issues.Add("Foundation:Delivery:Gmail:TimeoutSeconds must be between 1 and 120.");
        if (options.AllowedRecipients.Any(value => !IsAddress(value))) issues.Add("Foundation:Delivery:Gmail:AllowedRecipients contains an invalid mailbox address.");
        return issues;
    }

    private static bool IsAddress(string? value) => !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsWhiteSpace) &&
        !value.Any(char.IsControl) && MailboxAddress.TryParse(value, out var address) && address.Address == value && value.Contains('@');
}
