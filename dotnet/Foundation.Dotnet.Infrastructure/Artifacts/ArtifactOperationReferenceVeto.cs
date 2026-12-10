using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

/// <summary>
/// Retains an operation record while any artifact still points at it. This is
/// a generic Foundation relationship, not consumer workflow policy.
/// </summary>
public sealed class ArtifactOperationReferenceVeto(FoundationDbContext db) : IBackgroundOperationReferenceVeto
{
    public async Task<bool> IsReferencedAsync(
        BackgroundOperationCleanupCandidate operation,
        CancellationToken cancellationToken = default) =>
        await db.Artifacts.AnyAsync(item => item.JobId == operation.OperationId, cancellationToken) ||
        await db.ArtifactProducerProvenance.AnyAsync(p => p.ProducerOperationId == operation.OperationId &&
            db.Artifacts.Any(a => a.Id == p.ArtifactId), cancellationToken) ||
        await db.ArtifactConsumerReferences.AnyAsync(r => r.ConsumerOperationId == operation.OperationId &&
            r.ReleasedAtUtc == null, cancellationToken);
}
