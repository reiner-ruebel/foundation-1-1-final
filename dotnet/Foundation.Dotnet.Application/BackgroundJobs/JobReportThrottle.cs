namespace Foundation.Dotnet.Application.BackgroundJobs;

public sealed class JobReportThrottle
{
    private readonly long? everyNItems;
    private readonly TimeSpan? every;
    private DateTime lastReportedAtUtc;
    private long? lastReportedItem;

    private JobReportThrottle(long? everyNItems, TimeSpan? every)
    {
        this.everyNItems = everyNItems;
        this.every = every;
        lastReportedAtUtc = DateTime.MinValue;
    }

    public static JobReportThrottle Every(long? everyNItems = null, TimeSpan? every = null) =>
        new(everyNItems, every);

    public bool ShouldReport(long currentItem)
    {
        var now = DateTime.UtcNow;

        if (everyNItems is not null &&
            (lastReportedItem is null || currentItem - lastReportedItem.Value >= everyNItems.Value))
        {
            MarkReported(currentItem, now);
            return true;
        }

        if (every is not null && now - lastReportedAtUtc >= every.Value)
        {
            MarkReported(currentItem, now);
            return true;
        }

        return false;
    }

    private void MarkReported(long currentItem, DateTime now)
    {
        lastReportedItem = currentItem;
        lastReportedAtUtc = now;
    }
}
