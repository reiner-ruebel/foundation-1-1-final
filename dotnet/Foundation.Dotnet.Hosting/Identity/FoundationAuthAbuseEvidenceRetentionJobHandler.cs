using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.Identity;

namespace Foundation.Dotnet.Hosting.Identity;

/// <summary>
/// Uses the existing Foundation background-job execution path for an explicit, bounded
/// evidence-retention run. Scheduling/enqueueing remains a host operation; this handler
/// never creates jobs or changes authentication state by itself.
/// </summary>
public sealed class FoundationAuthAbuseEvidenceRetentionJobHandler(
    IFoundationAuthAbuseEvidenceMaintenanceService maintenanceService) :
    IBackgroundJobHandler<FoundationAuthAbuseEvidenceRetentionJobPayload>
{
    public const string JobType = "Foundation.AuthAbuseEvidence.Retention";

    public async Task ExecuteAsync(
        FoundationAuthAbuseEvidenceRetentionJobPayload payload,
        IJobReporter reporter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var deletedCount = await maintenanceService.PurgeExpiredAsync(cancellationToken);
        await reporter.ReportAsync(
            new JobProgressUpdate
            {
                Current = 1,
                Total = 1,
                ProgressPercent = 100,
                Message = $"Removed {deletedCount} expired authentication-abuse evidence records."
            },
            cancellationToken);
    }
}
