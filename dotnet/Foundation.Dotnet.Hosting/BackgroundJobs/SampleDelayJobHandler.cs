using Foundation.Dotnet.Application.BackgroundJobs;

namespace Foundation.Dotnet.Hosting.BackgroundJobs;

public sealed class SampleDelayJobHandler : IBackgroundJobHandler<SampleDelayJobPayload>
{
    public const string JobType = "Foundation.SampleDelayJob";

    public async Task ExecuteAsync(
        SampleDelayJobPayload payload,
        IJobReporter reporter,
        CancellationToken cancellationToken)
    {
        var steps = Math.Max(1, payload.Steps);
        var delay = Math.Max(0, payload.DelayMillisecondsPerStep);

        for (var step = 1; step <= steps; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (payload.FailAtStep == step)
            {
                throw new InvalidOperationException($"Sample delay job failed at step {step}.");
            }

            if (delay > 0)
            {
                await Task.Delay(delay, cancellationToken);
            }

            await reporter.ReportAsync(
                new JobProgressUpdate
                {
                    Message = $"Completed step {step} of {steps}.",
                    Current = step,
                    Total = steps,
                    ProgressPercent = Math.Round(step * 100m / steps, 4)
                },
                cancellationToken);
        }
    }
}
