namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

public sealed class MigrationCrosswalk
{
    public Guid Id { get; set; }

    public Guid MigrationRunId { get; set; }

    public string EntityKind { get; set; } = string.Empty;

    public string OpaqueReference { get; set; } = string.Empty;

    public string CounterpartReference { get; set; } = string.Empty;

    public string IntentFingerprint { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public MigrationRun MigrationRun { get; set; } = null!;
}
