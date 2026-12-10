using Foundation.Dotnet.Application.Delivery;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foundation.Dotnet.Application.OperationDelivery;

namespace Foundation.Dotnet.Infrastructure.Delivery;

public sealed class FoundationSmtpDeliveryService(
    IOptions<FoundationDeliveryOptions> options,
    IFoundationSmtpSender smtpSender,
    ILogger<FoundationSmtpDeliveryService> logger,
    IEnumerable<IFoundationIdentityMailTemplateProvider>? identityMailTemplateProviders = null) : IFoundationDeliveryService, IFoundationOperationDeliveryMultipartSender
{

    public async Task<FoundationDeliveryResult> DeliverAsync(
        FoundationDeliveryMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var smtpOptions = options.Value.Smtp;
        var request = BuildSendRequest(smtpOptions, message);
        var providers = identityMailTemplateProviders?.ToArray() ?? [];
        if (providers.Length > 1)
        {
            throw new InvalidOperationException("Only one Foundation identity-mail template provider may be registered.");
        }

        if (providers.Length == 1)
        {
            var content = new FoundationIdentityMailRenderer(providers[0].Manifest).Render(message);
            if (content is not null)
            {
                request = request with
                {
                    TextBody = content.TextBody,
                    HtmlBody = content.HtmlBody,
                    InlineResources = content.InlineResources
                };
            }
        }

        await smtpSender.SendAsync(request, cancellationToken);

        logger.LogInformation(
            "Foundation SMTP delivery sent. MessageType={MessageType}",
            message.MessageType);

        return new FoundationDeliveryResult(true, "Smtp");
    }

    /// <summary>
    /// Dedicated SMTP-only operation delivery path. It intentionally bypasses
    /// the diagnostic file outbox used by direct identity delivery.
    /// </summary>
    public async Task SendAsync(
        FoundationOperationDeliveryMultipartMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (string.IsNullOrWhiteSpace(message.HtmlBody) || string.IsNullOrWhiteSpace(message.TextBody))
        {
            throw new InvalidOperationException("Operation delivery requires both HTML and plain-text message alternatives.");
        }

        var deliveryMessage = new FoundationDeliveryMessage
        {
            Recipient = message.RecipientAddress,
            Subject = message.Subject,
            MessageType = message.ProducerKey,
            TextBody = message.TextBody
        };
        var request = BuildSendRequest(options.Value.Smtp, deliveryMessage) with { HtmlBody = message.HtmlBody };
        await smtpSender.SendAsync(request, cancellationToken);
        logger.LogInformation("Foundation SMTP operation delivery sent. ProducerKey={ProducerKey}", message.ProducerKey);
    }

    private static FoundationSmtpSendRequest BuildSendRequest(
        FoundationSmtpDeliveryOptions smtpOptions,
        FoundationDeliveryMessage message)
    {
        var validationFailures = ValidateSmtpOptions(smtpOptions).ToArray();
        if (validationFailures.Length > 0)
        {
            throw new InvalidOperationException(string.Join(" ", validationFailures));
        }

        if (string.IsNullOrWhiteSpace(message.Recipient))
        {
            throw new InvalidOperationException("Foundation SMTP delivery requires a recipient address.");
        }

        if (string.IsNullOrWhiteSpace(message.Subject))
        {
            throw new InvalidOperationException("Foundation SMTP delivery requires a message subject.");
        }

        var username = FoundationDeliverySecretResolver.Resolve(smtpOptions.Username);
        var password = FoundationDeliverySecretResolver.Resolve(smtpOptions.Password);

        return new FoundationSmtpSendRequest(
            smtpOptions.Host.Trim(),
            smtpOptions.Port,
            smtpOptions.UseStartTls,
            smtpOptions.FromAddress.Trim(),
            string.IsNullOrWhiteSpace(smtpOptions.FromName) ? null : smtpOptions.FromName.Trim(),
            string.IsNullOrWhiteSpace(username) ? null : username,
            string.IsNullOrWhiteSpace(password) ? null : password,
            message.Recipient.Trim(),
            message.Subject.Trim(),
            FoundationMailTextBuilder.BuildTextBody(message),
            message.MessageType,
            smtpOptions.TimeoutSeconds);
    }

    public static IReadOnlyList<string> ValidateSmtpOptions(FoundationSmtpDeliveryOptions smtpOptions)
    {
        ArgumentNullException.ThrowIfNull(smtpOptions);

        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(smtpOptions.Host))
        {
            failures.Add("Foundation:Delivery:Smtp:Host must be configured when SMTP delivery is selected.");
        }

        if (smtpOptions.Port <= 0)
        {
            failures.Add("Foundation:Delivery:Smtp:Port must be greater than zero when SMTP delivery is selected.");
        }

        if (string.IsNullOrWhiteSpace(smtpOptions.FromAddress))
        {
            failures.Add("Foundation:Delivery:Smtp:FromAddress must be configured when SMTP delivery is selected.");
        }

        if (smtpOptions.TimeoutSeconds <= 0)
        {
            failures.Add("Foundation:Delivery:Smtp:TimeoutSeconds must be greater than zero when SMTP delivery is selected.");
        }

        var username = FoundationDeliverySecretResolver.Resolve(smtpOptions.Username);
        var password = FoundationDeliverySecretResolver.Resolve(smtpOptions.Password);
        if (string.IsNullOrWhiteSpace(username) != string.IsNullOrWhiteSpace(password))
        {
            failures.Add("Foundation:Delivery:Smtp:Username and Password must both be configured or both be empty.");
        }

        return failures;
    }

}
