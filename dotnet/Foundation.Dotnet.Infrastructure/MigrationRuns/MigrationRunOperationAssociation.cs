using Foundation.Dotnet.Infrastructure.BackgroundJobs;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// The immutable persistence bridge from one migration run to one existing
/// Foundation background operation. It deliberately carries no operation
/// payload, checkpoint, cancellation, or result state.
/// </summary>
public sealed class MigrationRunOperationAssociation
{
    public Guid MigrationRunId { get; set; }

    public Guid BackgroundJobId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public MigrationRun MigrationRun { get; set; } = null!;

    public BackgroundJob BackgroundJob { get; set; } = null!;
}
