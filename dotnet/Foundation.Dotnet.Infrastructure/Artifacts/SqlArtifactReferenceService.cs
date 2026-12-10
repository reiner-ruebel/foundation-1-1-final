using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class SqlArtifactReferenceService(FoundationDbContext db) : IArtifactReferenceService
{
    public async Task<ArtifactSourceClaimResult?> GetSourceClaimAsync(
        Guid artifactId,
        CancellationToken cancellationToken = default)
    {
        var artifact = await db.Artifacts
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == artifactId, cancellationToken);
        return artifact?.JobId is Guid operationId
            ? new ArtifactSourceClaimResult(artifact.Id, operationId, artifact.RunId, true)
            : null;
    }

    public async Task<ArtifactSourceClaimResult> ClaimSourceAsync(
        ArtifactSourceClaimRequest request,
        CancellationToken cancellationToken = default)
    {
        var existing = await db.Artifacts
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == request.ArtifactId, cancellationToken)
            ?? throw new InvalidOperationException("Source artifact was not found.");

        if (existing.Status != ArtifactStatus.Available)
        {
            throw new InvalidOperationException("Source artifact is not available.");
        }

        if (existing.JobId == request.OperationId)
        {
            if (!string.IsNullOrWhiteSpace(request.RunId) &&
                !string.Equals(existing.RunId, request.RunId.Trim(), StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Source artifact is already associated with this operation using a different run reference.");
            }

            return new ArtifactSourceClaimResult(existing.Id, request.OperationId, existing.RunId, true);
        }

        if (existing.JobId is not null || !string.IsNullOrWhiteSpace(existing.RunId))
        {
            throw new InvalidOperationException("Source artifact is already associated with another operation.");
        }

        var runId = string.IsNullOrWhiteSpace(request.RunId)
            ? request.OperationId.ToString("N")
            : request.RunId.Trim();

        var updated = db.Database.IsRelational()
            ? await db.Artifacts
                .Where(item => item.Id == request.ArtifactId && item.JobId == null && item.RunId == null && item.Status == ArtifactStatus.Available)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.JobId, request.OperationId)
                    .SetProperty(item => item.RunId, runId)
                    .SetProperty(item => item.UpdatedAtUtc, DateTime.UtcNow), cancellationToken)
            : await ClaimForNonRelationalTestAsync(request.ArtifactId, request.OperationId, runId, cancellationToken);

        if (updated == 1)
        {
            return new ArtifactSourceClaimResult(request.ArtifactId, request.OperationId, runId, false);
        }

        var winner = await db.Artifacts
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == request.ArtifactId, cancellationToken);

        if (winner?.JobId == request.OperationId)
        {
            return new ArtifactSourceClaimResult(winner.Id, request.OperationId, winner.RunId, true);
        }

        throw new InvalidOperationException("Source artifact is already associated with another operation.");
    }

    public async Task ReleaseSourceClaimAsync(
        Guid artifactId,
        Guid operationId,
        CancellationToken cancellationToken = default)
    {
        if (db.Database.IsRelational())
        {
            await db.Artifacts
                .Where(item => item.Id == artifactId && item.JobId == operationId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.JobId, (Guid?)null)
                    .SetProperty(item => item.RunId, (string?)null)
                    .SetProperty(item => item.UpdatedAtUtc, DateTime.UtcNow), cancellationToken);
            return;
        }

        var artifact = await db.Artifacts.SingleOrDefaultAsync(item => item.Id == artifactId, cancellationToken);
        if (artifact?.JobId == operationId)
        {
            artifact.JobId = null;
            artifact.RunId = null;
            artifact.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<int> ClaimForNonRelationalTestAsync(
        Guid artifactId,
        Guid operationId,
        string runId,
        CancellationToken cancellationToken)
    {
        var artifact = await db.Artifacts.SingleOrDefaultAsync(item => item.Id == artifactId, cancellationToken);
        if (artifact is null || artifact.JobId is not null || !string.IsNullOrWhiteSpace(artifact.RunId) || artifact.Status != ArtifactStatus.Available)
        {
            return 0;
        }

        artifact.JobId = operationId;
        artifact.RunId = runId;
        artifact.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return 1;
    }
}
