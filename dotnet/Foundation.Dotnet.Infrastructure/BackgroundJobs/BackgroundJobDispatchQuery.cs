using Foundation.Dotnet.Application.BackgroundJobs;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

internal static class BackgroundJobDispatchQuery
{
    // The suffix keeps SQL Server from ignoring trailing spaces in a job type.
    internal static IQueryable<BackgroundJob> ForType(this IQueryable<BackgroundJob> jobs, string? jobType) =>
        jobType is null ? jobs : jobs.Where(job =>
            EF.Functions.Collate(job.JobType + "!", "Latin1_General_100_BIN2") == jobType + "!");

    internal static IQueryable<BackgroundJob> EligibleAt(this IQueryable<BackgroundJob> jobs, DateTime nowUtc) =>
        jobs.Where(job =>
            (job.Status == BackgroundJobStatus.Queued && job.ScheduledAtUtc <= nowUtc) ||
            (job.Status == BackgroundJobStatus.RetryScheduled && job.NextAttemptAtUtc <= nowUtc) ||
            ((job.Status == BackgroundJobStatus.Running || job.Status == BackgroundJobStatus.CancellationRequested) &&
             job.LockedUntilUtc != null && job.LockedUntilUtc <= nowUtc));
}
