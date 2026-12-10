using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

/// <summary>
/// Blocks lifecycle changes while the Foundation operation linked to an
/// artifact has not durably reached a terminal state.
/// </summary>
public sealed class ArtifactBackgroundOperationLifecycleVeto(FoundationDbContext db) : IArtifactLifecycleReferenceVeto
{
    public async Task<ArtifactLifecycleVeto?> GetVetoAsync(
        ArtifactMetadataDto artifact,
        ArtifactLifecycleAction action,
        CancellationToken cancellationToken = default)
    {
        if (await ArtifactReusableReferenceGuard.IsHeldAsync(db, artifact.Id, cancellationToken))
            return new ArtifactLifecycleVeto("ReusableSourceReference");
        if (artifact.JobId is not Guid operationId)
        {
            return null;
        }

        var active = await db.BackgroundJobs
            .AsNoTracking()
            .AnyAsync(job => job.Id == operationId &&
                (job.Status == BackgroundJobStatus.Queued ||
                 job.Status == BackgroundJobStatus.RetryScheduled ||
                 job.Status == BackgroundJobStatus.CancellationRequested ||
                 job.Status == BackgroundJobStatus.Running), cancellationToken);
        return active ? new ArtifactLifecycleVeto("ActiveOperation") : null;
    }
}
