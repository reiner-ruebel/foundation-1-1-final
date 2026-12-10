using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.Notifications;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Notifications;

public sealed class SqlFoundationNotificationService(
    FoundationDbContext db,
    TimeProvider timeProvider,
    IFoundationNotificationDestinationResolver destinationResolver,
    IFoundationNotificationDescriptorRegistry descriptorRegistry,
    ICurrentExecutionContext? executionContext = null) :
    IFoundationNotificationPublisher,
    IFoundationNotificationUnitOfWorkPublisher,
    IFoundationNotificationRecipientService,
    IFoundationNotificationDestinationService
{
    private const int MaximumRecipientListItems = 50;

    public async Task<FoundationNotificationPublishResult> PublishAsync(
        FoundationNotificationPublishRequest request,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var validated = FoundationNotificationSafetyPolicy.ValidatePublishRequest(request, nowUtc, descriptorRegistry);
        var existing = await FindByIdempotencyAsync(validated, cancellationToken);
        if (existing is not null)
        {
            return new FoundationNotificationPublishResult(existing.Id, true);
        }

        if (request.ImpersonationContext is not null &&
            !FoundationImpersonationContextRules.IsValid(request.ImpersonationContext))
        {
            throw new InvalidOperationException("Notification impersonation attribution is invalid.");
        }
        var impersonation = request.ImpersonationContext ?? executionContext?.ImpersonationContext;
        var item = new FoundationNotificationItem
        {
            Id = Guid.NewGuid(),
            RecipientSubjectKey = validated.RecipientSubjectKey,
            ProducerKey = validated.ProducerKey,
            TypeKey = validated.TypeKey,
            IdempotencyKey = validated.IdempotencyKey,
            DestinationKey = validated.DestinationKey,
            DestinationReference = validated.DestinationReference,
            OriginalActorUserId = impersonation?.OriginalActorUserId,
            EffectiveSubjectUserId = impersonation?.EffectiveSubjectUserId,
            ImpersonationSessionId = impersonation?.ImpersonationSessionId,
            ImpersonationStartedAtUtc = impersonation?.StartedAtUtc,
            ImpersonationStartReason = impersonation?.StartReason,
            ImpersonationCorrelationId = impersonation?.CorrelationId,
            ExpiresAtUtc = validated.ExpiresAtUtc,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
        db.Notifications.Add(item);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The unique recipient/producer/idempotency index is the durable
            // arbiter when concurrent producer retries race each other.
            db.ChangeTracker.Clear();
            existing = await FindByIdempotencyAsync(validated, cancellationToken);
            if (existing is null)
            {
                throw;
            }

            return new FoundationNotificationPublishResult(existing.Id, true);
        }

        return new FoundationNotificationPublishResult(item.Id, false);
    }

    public async Task<FoundationNotificationPublishResult> EnqueueAsync(
        FoundationNotificationPublishRequest request,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var validated = FoundationNotificationSafetyPolicy.ValidatePublishRequest(request, nowUtc, descriptorRegistry);
        var existing = await FindByIdempotencyAsync(validated, cancellationToken);
        if (existing is not null)
        {
            return new FoundationNotificationPublishResult(existing.Id, true);
        }
        if (request.ImpersonationContext is not null &&
            !FoundationImpersonationContextRules.IsValid(request.ImpersonationContext))
        {
            throw new InvalidOperationException("Notification impersonation attribution is invalid.");
        }
        var impersonation = request.ImpersonationContext ?? executionContext?.ImpersonationContext;
        var item = new FoundationNotificationItem
        {
            Id = Guid.NewGuid(),
            RecipientSubjectKey = validated.RecipientSubjectKey,
            ProducerKey = validated.ProducerKey,
            TypeKey = validated.TypeKey,
            IdempotencyKey = validated.IdempotencyKey,
            DestinationKey = validated.DestinationKey,
            DestinationReference = validated.DestinationReference,
            OriginalActorUserId = impersonation?.OriginalActorUserId,
            EffectiveSubjectUserId = impersonation?.EffectiveSubjectUserId,
            ImpersonationSessionId = impersonation?.ImpersonationSessionId,
            ImpersonationStartedAtUtc = impersonation?.StartedAtUtc,
            ImpersonationStartReason = impersonation?.StartReason,
            ImpersonationCorrelationId = impersonation?.CorrelationId,
            ExpiresAtUtc = validated.ExpiresAtUtc,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
        db.Notifications.Add(item);
        return new FoundationNotificationPublishResult(item.Id, false);
    }

    public async Task<IReadOnlyList<FoundationNotificationListItem>> ListAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        CancellationToken cancellationToken = default)
    {
        if (!FoundationNotificationSafetyPolicy.IsValidRecipientSubjectKey(recipientSubjectKey))
        {
            return [];
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var recipientStorageKey = recipientSubjectKey.ToStorageKey();
        return await db.Notifications
            .AsNoTracking()
            .Where(item => item.RecipientSubjectKey == recipientStorageKey &&
                           item.DismissedAtUtc == null &&
                           item.ExpiresAtUtc > nowUtc)
            .OrderByDescending(item => item.CreatedAtUtc)
            .Take(MaximumRecipientListItems)
            .Select(item => new FoundationNotificationListItem(
                item.Id,
                item.TypeKey,
                item.ReadAtUtc != null,
                item.CreatedAtUtc,
                item.ExpiresAtUtc))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<bool> MarkReadAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var item = await FindActiveOwnedAsync(recipientSubjectKey, notificationId, cancellationToken);
        if (item is null)
        {
            return false;
        }

        if (item.ReadAtUtc is null)
        {
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            item.ReadAtUtc = nowUtc;
            item.UpdatedAtUtc = nowUtc;
            await db.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public async Task<bool> DismissAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var item = await FindActiveOwnedAsync(recipientSubjectKey, notificationId, cancellationToken);
        if (item is null)
        {
            return false;
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        item.DismissedAtUtc = nowUtc;
        item.UpdatedAtUtc = nowUtc;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<FoundationNotificationOwnedItem?> FindOwnedAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var item = await FindActiveOwnedAsync(recipientSubjectKey, notificationId, cancellationToken);
        return item is null
            ? null
            : new FoundationNotificationOwnedItem(item.Id, item.TypeKey, item.DestinationKey, item.DestinationReference);
    }

    public async Task<string?> ResolveDestinationAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var item = await FindActiveOwnedAsync(recipientSubjectKey, notificationId, cancellationToken);
        if (item is null)
        {
            return null;
        }

        var result = await destinationResolver.ResolveAsync(
            new FoundationNotificationDestinationRequest(
                recipientSubjectKey,
                item.Id,
                item.DestinationKey,
                item.DestinationReference),
            cancellationToken);
        return FoundationNotificationSafetyPolicy.IsSafeApplicationPath(result) ? result : null;
    }

    private async Task<FoundationNotificationItem?> FindActiveOwnedAsync(
        FoundationNotificationSubjectKey recipientSubjectKey,
        Guid notificationId,
        CancellationToken cancellationToken)
    {
        if (notificationId == Guid.Empty ||
            !FoundationNotificationSafetyPolicy.IsValidRecipientSubjectKey(recipientSubjectKey))
        {
            return null;
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var recipientStorageKey = recipientSubjectKey.ToStorageKey();
        return await db.Notifications.SingleOrDefaultAsync(
            item => item.Id == notificationId &&
                    item.RecipientSubjectKey == recipientStorageKey &&
                    item.DismissedAtUtc == null &&
                    item.ExpiresAtUtc > nowUtc,
            cancellationToken);
    }

    private async Task<FoundationNotificationItem?> FindByIdempotencyAsync(
        FoundationNotificationSafetyPolicy.ValidatedPublishRequest request,
        CancellationToken cancellationToken)
    {
        var tracked = db.Notifications.Local.SingleOrDefault(
            item => item.RecipientSubjectKey == request.RecipientSubjectKey &&
                    item.ProducerKey == request.ProducerKey &&
                    item.IdempotencyKey == request.IdempotencyKey);
        if (tracked is not null)
        {
            return tracked;
        }

        return await db.Notifications.SingleOrDefaultAsync(
            item => item.RecipientSubjectKey == request.RecipientSubjectKey &&
                    item.ProducerKey == request.ProducerKey &&
                    item.IdempotencyKey == request.IdempotencyKey,
            cancellationToken);
    }
}
