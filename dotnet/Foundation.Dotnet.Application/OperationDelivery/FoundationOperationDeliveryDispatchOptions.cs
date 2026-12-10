namespace Foundation.Dotnet.Application.OperationDelivery;

/// <summary>
/// Bounded host-side controls for the generic durable operation-delivery
/// dispatcher. They do not select a producer, recipient, action, or evidence
/// policy.
/// </summary>
public sealed class FoundationOperationDeliveryDispatchOptions
{
    public const string SectionName = "Foundation:OperationDelivery";

    // These controls bound generic host recovery and work admission without
    // choosing any application delivery policy.
    public const int MinimumPollIntervalMilliseconds = 1;
    public const int MaximumPollIntervalMilliseconds = 60_000;
    public const int MinimumLeaseDurationSeconds = 1;
    public const int MaximumLeaseDurationSeconds = 3_600;
    public const int MinimumItemsPerPoll = 1;
    public const int MaximumItemsPerPoll = 64;

    public bool Enabled { get; set; } = true;

    public int PollIntervalMilliseconds { get; set; } = 5_000;

    public int LeaseDurationSeconds { get; set; } = 300;

    public int MaxItemsPerPoll { get; set; } = 8;
}
