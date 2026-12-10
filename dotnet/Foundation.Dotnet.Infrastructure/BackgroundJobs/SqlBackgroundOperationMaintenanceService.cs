using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

/// <summary>
/// Explicit, host-invoked maintenance for Foundation operation records. It has
/// no schedule and never touches artifacts or other consumer-owned data.
/// </summary>
public sealed class SqlBackgroundOperationMaintenanceService(
    FoundationDbContext db,
    IOptions<FoundationBackgroundJobOptions> options,
    IEnumerable<IBackgroundOperationReferenceVeto> referenceVetos) : IBackgroundOperationMaintenanceService
{
    private const int MaxTake = 1000;

    public async Task<BackgroundOperationCleanupResult> CleanupAsync(
        BackgroundOperationCleanupRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = request.NowUtc ?? DateTime.UtcNow;
        var take = Math.Clamp(request.Take, 1, MaxTake);
        var successThreshold = now.AddDays(-Math.Max(0, options.Value.KeepSucceededJobsForDays));
        var failureThreshold = now.AddDays(-Math.Max(0, options.Value.KeepFailedJobsForDays));

        var candidates = await db.BackgroundJobs
            .Where(job =>
                job.CompletedAtUtc != null &&
                job.LockedBy == null &&
                job.LockedUntilUtc == null &&
                ((job.Status == BackgroundJobStatus.Succeeded || job.Status == BackgroundJobStatus.Cancelled) &&
                 job.CompletedAtUtc <= successThreshold ||
                 (job.Status == BackgroundJobStatus.Failed || job.Status == BackgroundJobStatus.DeadLettered) &&
                 job.CompletedAtUtc <= failureThreshold))
            .OrderBy(job => job.CompletedAtUtc)
            .Take(take)
            .Select(job => new BackgroundOperationCleanupCandidate(
                job.Id,
                job.JobType,
                job.Status,
                job.CompletedAtUtc!.Value))
            .ToListAsync(cancellationToken);

        var deletable = new List<BackgroundOperationCleanupCandidate>();
        var vetoed = 0;
        foreach (var candidate in candidates)
        {
            var referenced = false;
            foreach (var veto in referenceVetos)
            {
                if (await veto.IsReferencedAsync(candidate, cancellationToken))
                {
                    referenced = true;
                    break;
                }
            }

            if (referenced)
            {
                vetoed++;
            }
            else
            {
                deletable.Add(candidate);
            }
        }

        if (!request.DryRun && deletable.Count > 0)
        {
            var ids = deletable.Select(candidate => candidate.OperationId).ToList();
            if (db.Database.IsRelational())
            {
                await db.BackgroundJobCheckpoints.Where(item => ids.Contains(item.BackgroundJobId)).ExecuteDeleteAsync(cancellationToken);
                await db.BackgroundJobTerminalEffects.Where(item => ids.Contains(item.BackgroundJobId)).ExecuteDeleteAsync(cancellationToken);
                await db.BackgroundJobEvents.Where(item => ids.Contains(item.BackgroundJobId)).ExecuteDeleteAsync(cancellationToken);
                await db.BackgroundJobs.Where(item => ids.Contains(item.Id) && item.CompletedAtUtc != null && item.LockedBy == null && item.LockedUntilUtc == null)
                    .ExecuteDeleteAsync(cancellationToken);
            }
            else
            {
                // EF's in-memory provider does not implement ExecuteDelete. This
                // keeps provider-limited unit tests honest without changing the
                // relational production path.
                db.RemoveRange(await db.BackgroundJobCheckpoints.Where(item => ids.Contains(item.BackgroundJobId)).ToListAsync(cancellationToken));
                db.RemoveRange(await db.BackgroundJobTerminalEffects.Where(item => ids.Contains(item.BackgroundJobId)).ToListAsync(cancellationToken));
                db.RemoveRange(await db.BackgroundJobEvents.Where(item => ids.Contains(item.BackgroundJobId)).ToListAsync(cancellationToken));
                db.RemoveRange(await db.BackgroundJobs.Where(item => ids.Contains(item.Id) && item.CompletedAtUtc != null && item.LockedBy == null && item.LockedUntilUtc == null)
                    .ToListAsync(cancellationToken));
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        return new BackgroundOperationCleanupResult(
            request.DryRun,
            candidates.Count,
            request.DryRun ? 0 : deletable.Count,
            vetoed,
            deletable.Select(candidate => candidate.OperationId).ToList());
    }
}
