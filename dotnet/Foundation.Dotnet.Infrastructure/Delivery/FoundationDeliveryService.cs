using Foundation.Dotnet.Application.Delivery;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.Delivery;

public sealed class FoundationDeliveryService(
    IOptions<FoundationDeliveryOptions> options,
    FoundationFileDeliveryService fileDeliveryService,
    FoundationSmtpDeliveryService smtpDeliveryService,
    ILogger<FoundationDeliveryService> logger,
    FoundationGmailDeliveryService? gmailDeliveryService = null) : IFoundationDeliveryService
{
    public async Task<FoundationDeliveryResult> DeliverAsync(
        FoundationDeliveryMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var deliveryOptions = options.Value;
        if (!deliveryOptions.Enabled)
        {
            throw new InvalidOperationException("Foundation delivery is disabled.");
        }

        return deliveryOptions.Mode switch
        {
            FoundationDeliveryMode.File => await fileDeliveryService.DeliverAsync(message, cancellationToken),
            FoundationDeliveryMode.Smtp => await smtpDeliveryService.DeliverAsync(message, cancellationToken),
            FoundationDeliveryMode.FileAndSmtp => await DeliverFileAndSmtpAsync(message, cancellationToken),
            FoundationDeliveryMode.Gmail => await (gmailDeliveryService ?? throw new InvalidOperationException("Gmail delivery is not registered.")).DeliverAsync(message, cancellationToken),
            _ => throw new InvalidOperationException(
                $"Foundation:Delivery:Mode '{deliveryOptions.Mode}' is not supported.")
        };
    }

    private async Task<FoundationDeliveryResult> DeliverFileAndSmtpAsync(
        FoundationDeliveryMessage message,
        CancellationToken cancellationToken)
    {
        var fileResult = await fileDeliveryService.DeliverAsync(message, cancellationToken);
        var smtpResult = await smtpDeliveryService.DeliverAsync(message, cancellationToken);
        var providers = new[]
        {
            ToProviderResult(fileResult),
            ToProviderResult(smtpResult)
        };

        logger.LogInformation(
            "Foundation delivery completed through multiple providers. MessageType={MessageType}; DeliveryKind={DeliveryKind}",
            message.MessageType,
            "FileOutbox+Smtp");

        return new FoundationDeliveryResult(
            providers.All(provider => provider.Delivered),
            "FileOutbox+Smtp",
            fileResult.MessageId,
            providers);
    }

    private static FoundationDeliveryProviderResult ToProviderResult(FoundationDeliveryResult result) =>
        new(result.DeliveryKind, result.Delivered, result.MessageId);
}
