using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.OperationDelivery;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.OperationDelivery;

public sealed class FoundationDistributionEmailIntentPublisher(
    IBackgroundJobClient jobs,
    IFoundationOperationDeliveryTemplateCatalog templates)
    : IFoundationDistributionEmailIntentPublisher
{
    public async Task<FoundationDistributionEmailIntentResult> PublishAsync(
        FoundationDistributionEmailIntentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.TemplateData);
        FoundationOperationDeliverySafetyPolicy.ValidateSafeIdentifier(request.ProducerKey, nameof(request.ProducerKey), 128);
        FoundationOperationDeliverySafetyPolicy.ValidateSafeIdentifier(request.RecipientAlias, nameof(request.RecipientAlias), 64);
        FoundationOperationDeliverySafetyPolicy.ValidateSafeIdentifier(request.TemplateKey, nameof(request.TemplateKey), 128);
        if (request.LogicalEventId == Guid.Empty || request.TemplateVersion <= 0 ||
            request.MaxDeliveryAttempts is < 1 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Distribution email intent metadata is invalid.");
        }

        var template = templates.GetRequired(request.TemplateKey, request.TemplateVersion);
        _ = FoundationOperationDeliveryTemplateRenderer.ValidateTemplateData(template, request.TemplateData);
        var payload = new FoundationDistributionEmailDeliveryJobPayload
        {
            ProducerKey = request.ProducerKey.Trim(),
            LogicalEventId = request.LogicalEventId,
            RecipientAlias = request.RecipientAlias.Trim(),
            TemplateKey = request.TemplateKey.Trim(),
            TemplateVersion = request.TemplateVersion,
            TemplateData = new Dictionary<string, string>(request.TemplateData, StringComparer.Ordinal),
            MaxDeliveryAttempts = request.MaxDeliveryAttempts
        };
        var operationId = await jobs.EnqueueAsync(
            FoundationDistributionEmailDeliveryJobPayload.JobType,
            payload,
            FoundationDistributionEmailDeliveryJobPayload.EnqueueOptions(
                request.LogicalEventId,
                payload.RecipientAlias,
                request.MaxDeliveryAttempts),
            cancellationToken);
        return new FoundationDistributionEmailIntentResult(operationId);
    }
}

public sealed class FoundationDistributionEmailDeliveryResolver(
    IOptions<FoundationDeliveryOptions> options) : IFoundationDistributionEmailDeliveryResolver
{
    public Task<FoundationDistributionEmailDeliveryTarget?> ResolveAsync(
        string recipientAlias,
        CancellationToken cancellationToken = default)
    {
        FoundationOperationDeliverySafetyPolicy.ValidateSafeIdentifier(recipientAlias, nameof(recipientAlias), 64);
        if (!options.Value.DistributionAliases.TryGetValue(recipientAlias.Trim(), out var address))
        {
            return Task.FromResult<FoundationDistributionEmailDeliveryTarget?>(null);
        }

        var normalized = address?.Trim();
        return Task.FromResult(string.IsNullOrWhiteSpace(normalized) ||
                               normalized.Length > 320 ||
                               normalized.Any(char.IsControl) ||
                               !normalized.Contains('@', StringComparison.Ordinal)
            ? null
            : new FoundationDistributionEmailDeliveryTarget(normalized));
    }
}
