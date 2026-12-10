using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class SqlArtifactParentChildCreateService(
    FoundationDbContext db,
    SqlArtifactService artifacts) : IArtifactParentChildCreateService
{
    public async Task<ArtifactParentChildCreateResult> CreateAsync(
        CreateArtifactRequest parentRequest,
        Func<Guid, CreateArtifactRequest> childRequestFactory,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parentRequest);
        ArgumentNullException.ThrowIfNull(childRequestFactory);

        if (!db.Database.IsRelational())
        {
            throw new InvalidOperationException("Atomic parent/child artifact creation requires a relational artifact store.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var parentArtifactId = await artifacts.CreateAsync(parentRequest, cancellationToken);
            var childRequest = childRequestFactory(parentArtifactId)
                ?? throw new InvalidOperationException("The child artifact request was not created.");
            childRequest.ParentArtifactId = parentArtifactId;
            var childArtifactId = await artifacts.CreateAsync(childRequest, cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new ArtifactParentChildCreateResult(parentArtifactId, childArtifactId);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
