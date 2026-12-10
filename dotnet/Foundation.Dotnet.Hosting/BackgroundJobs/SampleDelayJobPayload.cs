namespace Foundation.Dotnet.Hosting.BackgroundJobs;

public sealed class SampleDelayJobPayload
{
    public int Steps { get; init; } = 5;

    public int DelayMillisecondsPerStep { get; init; } = 250;

    public int? FailAtStep { get; init; }
}
