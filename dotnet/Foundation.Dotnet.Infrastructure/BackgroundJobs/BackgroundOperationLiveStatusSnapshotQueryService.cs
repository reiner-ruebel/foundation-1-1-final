using Foundation.Dotnet.Application.BackgroundJobs;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

/// <summary>
/// Maps only the established owner-scoped durable operation projection to the
/// reusable transport snapshot. There is intentionally no separate query,
/// cache, status table, or transport-specific mapper.
/// </summary>
public sealed class BackgroundOperationLiveStatusSnapshotQueryService(
    IBackgroundOperationQueryService operations) : ILiveOperationStatusSnapshotQueryService
{
    public async Task<LiveOperationStatusSnapshot?> GetForOwnerAsync(
        Guid operationId,
        string ownerUserId,
        CancellationToken cancellationToken = default)
    {
        var operation = await operations.GetForOwnerAsync(operationId, ownerUserId, cancellationToken);
        return operation is null ? null : LiveOperationStatusSnapshot.From(operation);
    }
}
