namespace Foundation.Dotnet.Application.BackgroundJobs;

public sealed class BackgroundJobNotification
{
    public Guid JobId { get; init; }

    public string JobType { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    public string? Title { get; init; }

    public string? Message { get; init; }

    public int? ProgressPercent { get; init; }

    public Guid? ResultArtifactId { get; init; }

    public string? CreatedByUserId { get; init; }

    public string? CreatedByUserName { get; init; }

    public string? CorrelationId { get; init; }

    public string? TraceId { get; init; }

    public DateTimeOffset CreatedUtc { get; init; } = DateTimeOffset.UtcNow;
}

public interface IBackgroundJobNotificationSink
{
    Task NotifyAsync(
        BackgroundJobNotification notification,
        CancellationToken cancellationToken = default);
}
