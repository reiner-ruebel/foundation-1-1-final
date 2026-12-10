using Foundation.Dotnet.Application.BackgroundJobs;
using Microsoft.Extensions.Logging;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

public sealed class LogBackgroundJobNotificationSink(
    ILogger<LogBackgroundJobNotificationSink> logger) : IBackgroundJobNotificationSink
{
    public Task NotifyAsync(
        BackgroundJobNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        logger.LogInformation(
            "Background job notification: job {JobId} type {JobType} status {Status} progress {ProgressPercent}% artifact {ResultArtifactId}. {Message}",
            notification.JobId,
            notification.JobType,
            notification.Status,
            notification.ProgressPercent,
            notification.ResultArtifactId,
            notification.Message);

        return Task.CompletedTask;
    }
}
