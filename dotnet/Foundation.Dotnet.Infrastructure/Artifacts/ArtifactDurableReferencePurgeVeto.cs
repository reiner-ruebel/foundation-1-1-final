using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

/// <summary>
/// Prevents physical purge while generic Foundation relationships still point
/// at the artifact. It is intentionally inert for the reversible lifecycle.
/// </summary>
public sealed class ArtifactDurableReferencePurgeVeto(FoundationDbContext db) : IArtifactLifecycleReferenceVeto
{
    public async Task<ArtifactLifecycleVeto?> GetVetoAsync(
        ArtifactMetadataDto artifact,
        ArtifactLifecycleAction action,
        CancellationToken cancellationToken = default)
    {
        if (artifact.Status != ArtifactStatus.Deleted || action != ArtifactLifecycleAction.Remove)
        {
            return null;
        }

        if (await db.Artifacts.AnyAsync(item => item.ParentArtifactId == artifact.Id, cancellationToken))
        {
            return new ArtifactLifecycleVeto("ChildArtifactReference");
        }

        return await db.MigrationRunArtifactAssociations.AnyAsync(
                item => item.ArtifactId == artifact.Id,
                cancellationToken)
            ? new ArtifactLifecycleVeto("MigrationRunReference")
            : null;
    }
}
