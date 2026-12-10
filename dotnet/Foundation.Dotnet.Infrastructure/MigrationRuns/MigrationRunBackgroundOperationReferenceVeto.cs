using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// Reuses the existing operation-cleanup reference-veto contract so a durable
/// run association remains historical truth after an operation terminalizes.
/// </summary>
public sealed class MigrationRunBackgroundOperationReferenceVeto(FoundationDbContext db) : IBackgroundOperationReferenceVeto
{
    public Task<bool> IsReferencedAsync(
        BackgroundOperationCleanupCandidate operation,
        CancellationToken cancellationToken = default) =>
        db.MigrationRunOperationAssociations
            .AsNoTracking()
            .AnyAsync(association => association.BackgroundJobId == operation.OperationId, cancellationToken);
}
