using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

internal static class ArtifactReusableReferenceGuard
{
    // Use the caller's enlisted Foundation context, including direct archive.
    // A terminal consumer still holds until an explicitly authorized release.
    internal static async Task<bool> IsHeldAsync(FoundationDbContext db, Guid artifactId, CancellationToken token)
    {
        if (await db.ArtifactConsumerReferences.AsNoTracking().AnyAsync(
            x => x.ArtifactId == artifactId && x.ReleasedAtUtc == null, token)) return true;
        return await db.ArtifactProducerProvenance.AsNoTracking().AnyAsync(p => p.ArtifactId == artifactId &&
            !db.BackgroundJobs.Any(j => j.Id == p.ProducerOperationId &&
                (j.Status == BackgroundJobStatus.Succeeded || j.Status == BackgroundJobStatus.Failed ||
                 j.Status == BackgroundJobStatus.Cancelled || j.Status == BackgroundJobStatus.DeadLettered)), token);
    }
}
