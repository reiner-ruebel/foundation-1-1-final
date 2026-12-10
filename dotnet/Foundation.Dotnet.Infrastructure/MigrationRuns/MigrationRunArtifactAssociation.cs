using Foundation.Dotnet.Infrastructure.Artifacts;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// Immutable evidence link from one migration run to one existing artifact.
/// It contains only durable identifiers and a creation timestamp.
/// </summary>
public sealed class MigrationRunArtifactAssociation
{
    public Guid MigrationRunId { get; set; }

    public Guid ArtifactId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public MigrationRun MigrationRun { get; set; } = null!;

    public Artifact Artifact { get; set; } = null!;
}
