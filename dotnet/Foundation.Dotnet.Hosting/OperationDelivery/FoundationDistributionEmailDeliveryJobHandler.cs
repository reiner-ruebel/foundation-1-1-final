using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.OperationDelivery;

namespace Foundation.Dotnet.Hosting.OperationDelivery;

/// <summary>
/// Resolves a protected distribution alias only inside the terminal job, then
/// creates the normal fenced operation-delivery outbox intent.
/// </summary>
public sealed class FoundationDistributionEmailDeliveryJobHandler(
    IFoundationOperationDeliveryIntentService intents,
    IFoundationDistributionEmailDeliveryResolver recipients)
    : IBackgroundOperationHandler<FoundationDistributionEmailDeliveryJobPayload>
{
    public Task ExecuteAsync(
        FoundationDistributionEmailDeliveryJobPayload payload,
        IJobReporter reporter,
        CancellationToken cancellationToken) =>
        reporter is IBackgroundOperationContext operation
            ? ExecuteAsync(payload, operation, cancellationToken)
            : throw new InvalidOperationException("Distribution email delivery requires a background operation context.");

    public async Task ExecuteAsync(
        FoundationDistributionEmailDeliveryJobPayload payload,
        IBackgroundOperationContext operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(operation);

        var recipient = await recipients.ResolveAsync(payload.RecipientAlias, cancellationToken);
        if (recipient is null)
        {
            throw new InvalidOperationException($"Distribution email alias '{payload.RecipientAlias}' is unavailable.");
        }

        await intents.CreateTerminalIntentAsync(
            operation,
            new FoundationOperationDeliveryIntentRequest
            {
                ProducerKey = payload.ProducerKey,
                EffectName = $"email-{payload.RecipientAlias}",
                RecipientAddress = recipient.RecipientAddress,
                RecipientReference = $"distribution-{payload.RecipientAlias}",
                TemplateKey = payload.TemplateKey,
                TemplateVersion = payload.TemplateVersion,
                TemplateData = payload.TemplateData,
                MaxAttempts = payload.MaxDeliveryAttempts
            },
            cancellationToken);
    }
}
