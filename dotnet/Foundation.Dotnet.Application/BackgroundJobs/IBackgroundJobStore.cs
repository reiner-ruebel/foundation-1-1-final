using Foundation.Dotnet.Application.Audit;

namespace Foundation.Dotnet.Application.BackgroundJobs;

public interface IBackgroundJobStore
{
    Task<BackgroundJobRuntimeItem?> ClaimNextAsync(
        string workerId,
        DateTime nowUtc,
        DateTime lockedUntilUtc,
        CancellationToken cancellationToken);

    /// <summary>Claims only the exact registered job type; unsupported stores must fail closed.</summary>
    Task<BackgroundJobRuntimeItem?> ClaimNextOfTypeAsync(
        string jobType,
        string workerId,
        DateTime nowUtc,
        DateTime lockedUntilUtc,
        CancellationToken cancellationToken) => throw new NotSupportedException("Scoped job claims are not supported by this store.");

    Task<bool> HeartbeatAsync(
        Guid jobId,
        string workerId,
        Guid leaseToken,
        DateTime nowUtc,
        DateTime lockedUntilUtc,
        bool writeEvent,
        CancellationToken cancellationToken);

    Task<bool> MarkSucceededAsync(
        Guid jobId,
        string workerId,
        Guid leaseToken,
        BackgroundJobResult? result,
        DateTime nowUtc,
        CancellationToken cancellationToken);

    Task<bool> MarkFailedAsync(
        Guid jobId,
        string workerId,
        Guid leaseToken,
        Exception exception,
        bool storeStackTrace,
        int[] retryDelaysSeconds,
        DateTime nowUtc,
        CancellationToken cancellationToken);

    Task<bool> MarkCancelledAsync(
        Guid jobId,
        string workerId,
        Guid leaseToken,
        DateTime nowUtc,
        CancellationToken cancellationToken);

    Task<bool> IsCancellationRequestedAsync(
        Guid jobId,
        CancellationToken cancellationToken);

    IJobReporter CreateReporter(Guid jobId);

    IBackgroundOperationContext CreateOperationContext(
        BackgroundJobRuntimeItem job,
        string workerId,
        CancellationToken cancellationToken);
}

public sealed record BackgroundJobRuntimeItem(
    Guid Id,
    string JobType,
    string PayloadJson,
    string? PayloadType,
    int AttemptCount,
    Guid LeaseToken,
    BackgroundOperationDeliveryPreference DeliveryPreference,
    FoundationExecutionContextSnapshot ExecutionContext,
    bool HasInvalidImpersonationContext = false)
{
    public BackgroundJobRuntimeItem(
        Guid id,
        string jobType,
        string payloadJson,
        string? payloadType,
        int attemptCount,
        Guid leaseToken,
        BackgroundOperationDeliveryPreference deliveryPreference)
        : this(
            id,
            jobType,
            payloadJson,
            payloadType,
            attemptCount,
            leaseToken,
            deliveryPreference,
            FoundationExecutionContextSnapshot.Empty)
    {
    }
}
