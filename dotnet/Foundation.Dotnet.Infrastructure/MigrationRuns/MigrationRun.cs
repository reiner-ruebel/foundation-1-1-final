using Foundation.Dotnet.Application.MigrationRuns;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

public sealed class MigrationRun
{
    public Guid Id { get; set; }

    public string IntentKeyHash { get; set; } = string.Empty;

    public string IntentFingerprint { get; set; } = string.Empty;

    public string ContractFingerprint { get; set; } = string.Empty;

    public string MappingFingerprint { get; set; } = string.Empty;

    public MigrationRunState State { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? ActivatedAtUtc { get; set; }

    public DateTime? CancellationRecordedAtUtc { get; set; }

    public DateTime? TerminalAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public List<MigrationCrosswalk> Crosswalks { get; set; } = [];

    public MigrationRunOperationAssociation? OperationAssociation { get; set; }

    public List<MigrationRunArtifactAssociation> ArtifactAssociations { get; set; } = [];

    public MigrationRunReconciliationEnvelope? ReconciliationEnvelope { get; set; }
}
