namespace Foundation.Dotnet.Application.BackgroundJobs;

public sealed class BackgroundJobEnqueueOptions
{
    public Guid? JobId { get; set; }

    public int Priority { get; set; }

    public string QueueName { get; set; } = "default";

    public DateTime? ScheduledAtUtc { get; set; }

    public int? MaxAttempts { get; set; }

    /// <summary>
    /// Immutable operation-level delivery intent. Callers must explicitly opt
    /// into the currently supported email channel.
    /// </summary>
    public BackgroundOperationDeliveryPreference DeliveryPreference { get; set; } =
        BackgroundOperationDeliveryPreference.None;

    /// <summary>
    /// Optional caller-owned key for an idempotent enqueue. The same job type,
    /// queue and payload intent returns the original operation; a different
    /// intent using this key is rejected.
    /// </summary>
    public string? IdempotencyKey { get; set; }
}
