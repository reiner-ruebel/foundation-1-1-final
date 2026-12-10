using Foundation.Dotnet.Application.Notifications;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Notifications;

/// <summary>
/// Resolves an address only at terminal delivery after rechecking the active
/// notification and current confirmed identity. No address is put in the
/// ordinary background-operation payload or evidence projection.
/// </summary>
public sealed class SqlFoundationNotificationEmailDeliveryResolver(
    FoundationDbContext db,
    TimeProvider timeProvider) : IFoundationNotificationEmailDeliveryResolver
{
    public Task<FoundationNotificationEmailDeliveryTarget?> ResolveAsync(
        Guid notificationId,
        string producerKey,
        CancellationToken cancellationToken = default) =>
        ResolveAtAsync(db, notificationId, producerKey, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

    internal static async Task<FoundationNotificationEmailDeliveryTarget?> ResolveAtAsync(
        FoundationDbContext db,
        Guid notificationId,
        string producerKey,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (notificationId == Guid.Empty || string.IsNullOrWhiteSpace(producerKey))
        {
            return null;
        }

        var subjectKey = await db.Notifications.AsNoTracking()
            .Where(item => item.Id == notificationId &&
                           item.ProducerKey == producerKey &&
                           item.DismissedAtUtc == null &&
                           item.ExpiresAtUtc > nowUtc)
            .Select(item => item.RecipientSubjectKey)
            .SingleOrDefaultAsync(cancellationToken);
        if (!TryParseSubjectKey(subjectKey, out var userId))
        {
            return null;
        }

        var address = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId &&
                           user.IsActive &&
                           !user.IsDeleted &&
                           user.EmailConfirmed &&
                           user.Email != null)
            .Select(user => user.Email)
            .SingleOrDefaultAsync(cancellationToken);
        address = address?.Trim();
        return string.IsNullOrWhiteSpace(address) ||
               address.Length > 320 ||
               address.Any(char.IsControl) ||
               !address.Contains('@', StringComparison.Ordinal)
            ? null
            : new FoundationNotificationEmailDeliveryTarget(address);
    }

    private static bool TryParseSubjectKey(string? value, out Guid userId)
    {
        const string prefix = "subject-";
        userId = Guid.Empty;
        return value is not null &&
               value.Length == prefix.Length + 32 &&
               value.StartsWith(prefix, StringComparison.Ordinal) &&
               Guid.TryParseExact(value.AsSpan(prefix.Length), "N", out userId) &&
               userId != Guid.Empty;
    }
}
