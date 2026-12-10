using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Notifications;

public sealed class SqlFoundationNotificationRetentionService(
    FoundationDbContext db,
    TimeProvider timeProvider)
{
    public async Task<int> CleanupAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        if (db.Database.IsRelational())
        {
            return await db.Notifications
                .Where(item => item.ExpiresAtUtc <= nowUtc)
                .ExecuteDeleteAsync(cancellationToken);
        }

        var expired = await db.Notifications
            .Where(item => item.ExpiresAtUtc <= nowUtc)
            .ToArrayAsync(cancellationToken);
        if (expired.Length == 0)
        {
            return 0;
        }

        db.Notifications.RemoveRange(expired);
        await db.SaveChangesAsync(cancellationToken);
        return expired.Length;
    }
}
