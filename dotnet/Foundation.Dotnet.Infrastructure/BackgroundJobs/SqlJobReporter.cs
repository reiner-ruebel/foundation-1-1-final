using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

internal sealed class SqlJobReporter(
    IServiceScopeFactory scopeFactory,
    Guid jobId,
    ILiveOperationStatusPublisher? liveStatusPublisher = null) : IJobReporter
{
    private readonly ILiveOperationStatusPublisher liveStatusPublisher =
        liveStatusPublisher ?? new NullLiveOperationStatusPublisher();

    public async Task ReportAsync(
        JobProgressUpdate update,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        var now = DateTime.UtcNow;

        await db.BackgroundJobs
            .Where(job => job.Id == jobId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.ProgressMessage, Truncate(update.Message, 2048))
                    .SetProperty(job => job.ProgressPercent, update.ProgressPercent)
                    .SetProperty(job => job.ProgressCurrent, update.Current)
                    .SetProperty(job => job.ProgressTotal, update.Total)
                    .SetProperty(job => job.ProgressUpdatedAtUtc, now)
                    .SetProperty(job => job.UpdatedAtUtc, now),
                cancellationToken);

        db.BackgroundJobEvents.Add(new BackgroundJobEvent
        {
            Id = Guid.NewGuid(),
            BackgroundJobId = jobId,
            CreatedAtUtc = now,
            EventType = BackgroundJobEventTypes.Progress,
            Severity = string.IsNullOrWhiteSpace(update.Severity) ? "Info" : update.Severity,
            Message = Truncate(update.Message, 2048),
            ProgressPercent = update.ProgressPercent,
            ProgressCurrent = update.Current,
            ProgressTotal = update.Total,
            DataJson = update.DataJson
        });

        await db.SaveChangesAsync(cancellationToken);
        try
        {
            await liveStatusPublisher.PublishAsync(jobId, LiveOperationStatusChangeKind.Progress, cancellationToken);
        }
        catch
        {
            // The persisted progress/history record remains authoritative when
            // the optional live hint cannot be delivered.
        }
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value[..maxLength];
    }
}
