using Foundation.Dotnet.Application.MigrationRuns;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// One immutable aggregate-only reconciliation outcome for a migration run.
/// Optional evidence is constrained to an existing link for the same run.
/// </summary>
public sealed class MigrationRunReconciliationEnvelope
{
    public Guid MigrationRunId { get; set; }

    public MigrationReconciliationOutcome Outcome { get; set; }

    public int TotalCount { get; set; }

    public int MatchedCount { get; set; }

    public int ExceptionCount { get; set; }

    public Guid? EvidenceArtifactId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime CompletedAtUtc { get; set; }

    public MigrationRun MigrationRun { get; set; } = null!;

    public MigrationRunArtifactAssociation? EvidenceArtifactAssociation { get; set; }
}
