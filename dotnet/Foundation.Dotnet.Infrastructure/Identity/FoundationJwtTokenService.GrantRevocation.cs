using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed partial class FoundationJwtTokenService
{
    private Task<bool> IsGrantFamilyCurrentAsync(FoundationRefreshToken session, CancellationToken ct)
    {
        var rootId = session.GrantRootId ?? session.Id;
        // A root is normally revoked by rotation and can have an older inactivity
        // deadline than an activity-extended descendant. Neither ends the family.
        return db.RefreshTokens.AsNoTracking().AnyAsync(root => root.Id == rootId &&
            root.UserId == session.UserId && root.Purpose == session.Purpose &&
            root.ClientCompanyId == session.ClientCompanyId && root.GrantRevokedAtUtc == null &&
            (root.GrantRootId == null || root.GrantRootId == root.Id), ct);
    }

    private async Task MarkFamilyRevokedInCurrentUnitOfWorkAsync(FoundationRefreshToken session,
        DateTime now, CancellationToken ct)
    {
        var rootId = session.GrantRootId ?? session.Id;
        var root = await db.RefreshTokens.SingleOrDefaultAsync(item => item.Id == rootId &&
            item.UserId == session.UserId, ct);
        if (root is not null) root.GrantRevokedAtUtc ??= now;
    }

    private async Task MarkUserFamiliesRevokedInCurrentUnitOfWorkAsync(Guid userId, DateTime now, CancellationToken ct)
    {
        var roots = await db.RefreshTokens.Where(item => item.UserId == userId &&
            (item.GrantRootId == null || item.GrantRootId == item.Id) && item.GrantRevokedAtUtc == null).ToListAsync(ct);
        foreach (var root in roots) root.GrantRevokedAtUtc = now;
    }
}
