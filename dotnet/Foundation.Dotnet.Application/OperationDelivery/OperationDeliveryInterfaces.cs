using Foundation.Dotnet.Application.BackgroundJobs;
using System.Security.Claims;

namespace Foundation.Dotnet.Application.OperationDelivery;

public interface IFoundationOperationDeliveryTemplateCatalog
{
    FoundationOperationDeliveryTemplate GetRequired(string key, int version);
}

public interface IFoundationDistributionEmailIntentPublisher
{
    Task<FoundationDistributionEmailIntentResult> PublishAsync(
        FoundationDistributionEmailIntentRequest request,
        CancellationToken cancellationToken = default);
}

public interface IFoundationDistributionEmailDeliveryResolver
{
    Task<FoundationDistributionEmailDeliveryTarget?> ResolveAsync(
        string recipientAlias,
        CancellationToken cancellationToken = default);
}

public interface IFoundationOperationDeliveryIntentService
{
    Task<FoundationOperationDeliveryIntentResult> CreateTerminalIntentAsync(
        IBackgroundOperationContext operation,
        FoundationOperationDeliveryIntentRequest request,
        CancellationToken cancellationToken = default);
}

public interface IFoundationOperationDeliveryOutboxProcessor
{
    Task<FoundationOperationDeliveryClaim?> ClaimNextAsync(
        string workerId,
        DateTime nowUtc,
        DateTime leaseUntilUtc,
        CancellationToken cancellationToken = default);

    Task<bool> CompleteSucceededAsync(
        FoundationOperationDeliveryClaim claim,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    Task<FoundationOperationDeliveryProcessResult?> ProcessNextAsync(
        string workerId,
        DateTime nowUtc,
        DateTime leaseUntilUtc,
        CancellationToken cancellationToken = default);
}

public interface IFoundationOperationDeliveryEvidenceQueryService
{
    Task<IReadOnlyList<FoundationOperationDeliveryEvidenceCandidate>> ListAsync(
        CancellationToken cancellationToken = default);

    Task<FoundationOperationDeliveryEvidenceCandidate?> GetAsync(
        Guid outboxItemId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Host policy seam for body-free delivery evidence. Its default implementation
/// denies every request; a consuming application must explicitly compose policy.
/// </summary>
public interface IFoundationOperationDeliveryEvidenceAuthorizer
{
    Task<bool> CanReadAsync(
        ClaimsPrincipal principal,
        FoundationOperationDeliveryEvidenceCandidate candidate,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Resolves the opaque reference only at dispatch time. Returning null denies
/// the action and prevents delivery; a resolved URL is never persisted.
/// </summary>
public interface IFoundationOperationDeliveryActionResolver
{
    Task<string?> ResolveAsync(
        Guid operationId,
        string actionReference,
        CancellationToken cancellationToken = default);
}

public interface IFoundationOperationDeliveryMultipartSender
{
    Task SendAsync(
        FoundationOperationDeliveryMultipartMessage message,
        CancellationToken cancellationToken = default);
}

public sealed record FoundationOperationDeliveryMultipartMessage(
    string RecipientAddress,
    string Subject,
    string TextBody,
    string HtmlBody,
    string ProducerKey);
