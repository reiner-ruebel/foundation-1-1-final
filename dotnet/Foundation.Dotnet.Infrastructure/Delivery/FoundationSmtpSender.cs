using Foundation.Dotnet.Application.Delivery;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text.RegularExpressions;

namespace Foundation.Dotnet.Infrastructure.Delivery;

public sealed class FoundationSmtpSender : IFoundationSmtpSender
{
    public async Task SendAsync(
        FoundationSmtpSendRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var message = BuildMailMessage(request);

        using var client = new SmtpClient(request.Host, request.Port)
        {
            EnableSsl = request.UseStartTls,
            Timeout = checked(request.TimeoutSeconds * 1000)
        };

        if (!string.IsNullOrWhiteSpace(request.Username) &&
            !string.IsNullOrWhiteSpace(request.Password))
        {
            client.Credentials = new NetworkCredential(request.Username, request.Password);
        }

        await client.SendMailAsync(message, cancellationToken);
    }

    internal static MailMessage BuildMailMessage(FoundationSmtpSendRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var message = new MailMessage
        {
            From = string.IsNullOrWhiteSpace(request.FromName)
                ? new MailAddress(request.FromAddress)
                : new MailAddress(request.FromAddress, request.FromName),
            Subject = request.Subject,
            Body = request.TextBody,
            IsBodyHtml = false
        };
        var resources = request.InlineResources ?? [];
        if (resources.Count > 0 && string.IsNullOrWhiteSpace(request.HtmlBody))
        {
            message.Dispose();
            throw new InvalidOperationException("SMTP inline resources require an HTML alternative.");
        }

        if (!string.IsNullOrWhiteSpace(request.HtmlBody))
        {
            var htmlView = AlternateView.CreateAlternateViewFromString(
                request.HtmlBody,
                null,
                MediaTypeNames.Text.Html);
            try
            {
                var seenContentIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var resource in resources)
                {
                    ValidateInlineResource(resource, seenContentIds);
                    var linkedResource = new LinkedResource(
                        new MemoryStream(resource.Content.ToArray(), writable: false),
                        resource.MediaType)
                    {
                        ContentId = resource.ContentId,
                        TransferEncoding = TransferEncoding.Base64
                    };
                    linkedResource.ContentType.Name = resource.ContentId;
                    htmlView.LinkedResources.Add(linkedResource);
                }

                message.AlternateViews.Add(htmlView);
            }
            catch
            {
                htmlView.Dispose();
                message.Dispose();
                throw;
            }
        }
        message.To.Add(request.ToAddress);
        return message;
    }

    private static void ValidateInlineResource(
        FoundationMailInlineResource resource,
        ISet<string> seenContentIds)
    {
        if (string.IsNullOrWhiteSpace(resource.ContentId) ||
            resource.ContentId.Length > 128 ||
            !Regex.IsMatch(resource.ContentId, "^[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.CultureInvariant) ||
            !seenContentIds.Add(resource.ContentId))
        {
            throw new InvalidOperationException("SMTP inline resource content IDs must be unique and safe.");
        }

        if (string.IsNullOrWhiteSpace(resource.MediaType) ||
            !resource.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("SMTP inline resources must use an image media type.");
        }

        if (resource.Content.IsEmpty || resource.Content.Length > 256 * 1024)
        {
            throw new InvalidOperationException("SMTP inline resources must contain at most 256 KiB.");
        }
    }
}
