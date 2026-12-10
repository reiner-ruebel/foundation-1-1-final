namespace Foundation.Dotnet.Application.Delivery;

public interface IFoundationDeliveryService
{
    Task<FoundationDeliveryResult> DeliverAsync(
        FoundationDeliveryMessage message,
        CancellationToken cancellationToken = default);
}

public interface IFoundationDeliveryOutboxService
{
    Task<IReadOnlyList<FoundationDeliveryOutboxMessageDto>> ListAsync(
        CancellationToken cancellationToken = default);

    Task<FoundationDeliveryOutboxMessageDetailDto?> GetAsync(
        string messageId,
        CancellationToken cancellationToken = default);

    Task<FoundationDeliveryOutboxDownload?> DownloadAsync(
        string messageId,
        CancellationToken cancellationToken = default);
}

public interface IFoundationSmtpSender
{
    Task SendAsync(
        FoundationSmtpSendRequest request,
        CancellationToken cancellationToken = default);
}

public interface IFoundationIdentityMailTemplateProvider
{
    FoundationIdentityMailTemplateManifest Manifest { get; }
}
