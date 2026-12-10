using Foundation.Dotnet.Infrastructure.MigrationRuns;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class MigrationRunReconciliationEnvelopeConfiguration : IEntityTypeConfiguration<MigrationRunReconciliationEnvelope>
{
    public void Configure(EntityTypeBuilder<MigrationRunReconciliationEnvelope> builder)
    {
        builder.ToTable("MigrationRunReconciliationEnvelopes", "Foundation", table =>
            table.HasCheckConstraint(
                "CK_MigrationRunReconciliationEnvelopes_AggregateCounts",
                "[TotalCount] >= 0 AND [MatchedCount] >= 0 AND [ExceptionCount] >= 0 AND [MatchedCount] + [ExceptionCount] <= [TotalCount]"));
        builder.HasKey(envelope => envelope.MigrationRunId);

        builder.Property(envelope => envelope.Outcome).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(envelope => envelope.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(envelope => envelope.CompletedAtUtc).HasColumnType("datetime2(7)");

        builder.HasOne(envelope => envelope.MigrationRun)
            .WithOne(run => run.ReconciliationEnvelope)
            .HasForeignKey<MigrationRunReconciliationEnvelope>(envelope => envelope.MigrationRunId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(envelope => envelope.EvidenceArtifactAssociation)
            .WithMany()
            .HasForeignKey(envelope => new { envelope.MigrationRunId, envelope.EvidenceArtifactId })
            .HasPrincipalKey(association => new { association.MigrationRunId, association.ArtifactId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
