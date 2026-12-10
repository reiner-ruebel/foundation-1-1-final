using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.Notifications;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Notifications;

/// <summary>
/// Resolves a recipient address only inside Foundation after proving the
/// active notification owner and current confirmed identity, then queues a
/// fenced background operation for the existing delivery outbox.
/// </summary>
public sealed class SqlFoundationNotificationEmailIntentPublisher(
    FoundationDbContext db,
    TimeProvider timeProvider,
    IFoundationNotificationDescriptorRegistry descriptors,
    IBackgroundJobClient jobs) : IFoundationNotificationEmailIntentPublisher
{
    public async Task<FoundationNotificationEmailIntentResult> PublishAsync(
        FoundationNotificationEmailIntentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.RecipientSubjectKey);
        ArgumentNullException.ThrowIfNull(request.Descriptor);
        ArgumentNullException.ThrowIfNull(request.TemplateData);
        if (request.NotificationId == Guid.Empty ||
            !descriptors.IsRegistered(request.Descriptor) ||
            string.IsNullOrWhiteSpace(request.TemplateKey) ||
            request.TemplateVersion <= 0 ||
            request.MaxDeliveryAttempts is < 1 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Notification email intent metadata is invalid.");
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var recipientStorageKey = request.RecipientSubjectKey.ToStorageKey();
        var ownsActiveNotification = await db.Notifications.AsNoTracking().AnyAsync(
            item => item.Id == request.NotificationId &&
                    item.RecipientSubjectKey == recipientStorageKey &&
                    item.ProducerKey == request.Descriptor.ProducerKey &&
                    item.TypeKey == request.Descriptor.TypeKey &&
                    item.DestinationKey == request.Descriptor.DestinationKey &&
                    item.DismissedAtUtc == null &&
                    item.ExpiresAtUtc > nowUtc,
            cancellationToken);
        if (!ownsActiveNotification)
        {
            return new(FoundationNotificationEmailIntentOutcome.Unavailable);
        }

        var hasCurrentConfirmedAddress = await db.Users.AsNoTracking().AnyAsync(
            user => user.Id == request.RecipientSubjectKey.UserId &&
                    user.IsActive &&
                    !user.IsDeleted &&
                    user.EmailConfirmed &&
                    user.Email != null &&
                    user.Email != string.Empty,
            cancellationToken);
        if (!hasCurrentConfirmedAddress)
        {
            return new(FoundationNotificationEmailIntentOutcome.Unavailable);
        }

        var payload = new FoundationNotificationEmailDeliveryJobPayload
        {
            ProducerKey = request.Descriptor.ProducerKey,
            NotificationId = request.NotificationId,
            TemplateKey = request.TemplateKey,
            TemplateVersion = request.TemplateVersion,
            TemplateData = new Dictionary<string, string>(request.TemplateData, StringComparer.Ordinal),
            MaxDeliveryAttempts = request.MaxDeliveryAttempts
        };
        var operationId = await jobs.EnqueueAsync(
            FoundationNotificationEmailDeliveryJobPayload.JobType,
            payload,
            FoundationNotificationEmailDeliveryJobPayload.EnqueueOptions(request.NotificationId),
            cancellationToken);
        return new(FoundationNotificationEmailIntentOutcome.Enqueued, operationId);
    }
}
