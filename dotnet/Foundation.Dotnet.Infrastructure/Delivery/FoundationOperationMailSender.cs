using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.OperationDelivery;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.Delivery;

/// <summary>Durable mail uses the selected external transport and never a diagnostic file outbox.</summary>
public sealed class FoundationOperationMailSender(IOptions<FoundationDeliveryOptions> options,
    FoundationSmtpDeliveryService smtp, FoundationGmailDeliveryService gmail) : IFoundationOperationDeliveryMultipartSender
{
    public Task SendAsync(FoundationOperationDeliveryMultipartMessage message, CancellationToken cancellationToken = default)
    {
        var delivery = options.Value;
        if (!delivery.Enabled) throw new InvalidOperationException("Foundation delivery is disabled.");
        return delivery.Mode switch
        {
            FoundationDeliveryMode.Gmail => gmail.SendAsync(message, cancellationToken),
            FoundationDeliveryMode.Smtp or FoundationDeliveryMode.FileAndSmtp => smtp.SendAsync(message, cancellationToken),
            _ => throw new InvalidOperationException("Operation mail requires an enabled external delivery transport.")
        };
    }
}
