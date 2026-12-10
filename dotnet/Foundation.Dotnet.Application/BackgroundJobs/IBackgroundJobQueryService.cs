using Foundation.Dotnet.Application.Audit;

namespace Foundation.Dotnet.Application.BackgroundJobs;

public interface IBackgroundJobQueryService
{
    Task<PagedResult<BackgroundJobListItem>> ListAsync(
        BackgroundJobFilter filter,
        CancellationToken cancellationToken);

    Task<BackgroundJobDetail?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>One-based position of eligible waiting work. Callers must authorize the job first.</summary>
    Task<int?> GetQueuePositionAsync(Guid id, string jobType, string ownerUserId, CancellationToken cancellationToken) =>
        Task.FromResult<int?>(null);

    /// <summary>Trusted-host lookup by an exact durable admission key; no replay or mutation.</summary>
    Task<BackgroundJobDetail?> FindByIdempotencyKeyAsync(string key, CancellationToken cancellationToken) =>
        throw new NotSupportedException("background-job-key-readback-unavailable");

    Task<IReadOnlyList<BackgroundJobEventItem>> GetEventsAsync(
        Guid id,
        CancellationToken cancellationToken);

    Task<bool> RequestCancellationAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken);
}

public sealed record JobTypeDispatcherRegistration(string JobType);

public static class BackgroundJobStatusBatchQueryLimits
{
    public const int MaxIds = 250;
}

public sealed record BackgroundJobStatusSnapshot(
    Guid Id,
    string JobType,
    BackgroundJobStatus Status,
    DateTime CreatedAtUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    string? ProgressMessage,
    decimal? ProgressPercent,
    long? ProgressCurrent,
    long? ProgressTotal,
    DateTime? CancellationRequestedAtUtc,
    string? OwnerUserId);

/// <summary>
/// Provides a bounded, diagnostic-free status projection for trusted host
/// services that have already identified the operation IDs they may inspect.
/// </summary>
public interface IBackgroundJobStatusBatchQueryService
{
    Task<IReadOnlyList<BackgroundJobStatusSnapshot>> GetManyAsync(
        IReadOnlyCollection<Guid> operationIds,
        CancellationToken cancellationToken = default);
}
