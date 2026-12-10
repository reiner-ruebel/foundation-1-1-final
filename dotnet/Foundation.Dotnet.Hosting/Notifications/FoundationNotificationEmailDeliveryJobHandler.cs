using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.Notifications;
using Foundation.Dotnet.Application.OperationDelivery;

namespace Foundation.Dotnet.Hosting.Notifications;

/// <summary>
/// Bridges an explicitly queued notification email operation to Foundation's
/// existing terminal-effect-protected delivery outbox.
/// </summary>
public sealed class FoundationNotificationEmailDeliveryJobHandler(
    IFoundationOperationDeliveryIntentService intents,
    IFoundationNotificationEmailDeliveryResolver recipients)
    : IBackgroundOperationHandler<FoundationNotificationEmailDeliveryJobPayload>
{
    public Task ExecuteAsync(
        FoundationNotificationEmailDeliveryJobPayload payload,
        IJobReporter reporter,
        CancellationToken cancellationToken) =>
        reporter is IBackgroundOperationContext operation
            ? ExecuteAsync(payload, operation, cancellationToken)
            : throw new InvalidOperationException("Notification email delivery requires a background operation context.");

    public async Task ExecuteAsync(
        FoundationNotificationEmailDeliveryJobPayload payload,
        IBackgroundOperationContext operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(operation);

        var recipient = await recipients.ResolveAsync(
            payload.NotificationId,
            payload.ProducerKey,
            cancellationToken);
        if (recipient is null)
        {
            return;
        }

        await intents.CreateTerminalIntentAsync(
            operation,
            new FoundationOperationDeliveryIntentRequest
            {
                ProducerKey = payload.ProducerKey,
                EffectName = "email",
                RecipientAddress = recipient.RecipientAddress,
                TemplateKey = payload.TemplateKey,
                TemplateVersion = payload.TemplateVersion,
                TemplateData = payload.TemplateData,
                MaxAttempts = payload.MaxDeliveryAttempts
            },
            cancellationToken);
    }
}
