using Foundation.Dotnet.Infrastructure.MigrationRuns;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class MigrationRunArtifactAssociationConfiguration : IEntityTypeConfiguration<MigrationRunArtifactAssociation>
{
    public void Configure(EntityTypeBuilder<MigrationRunArtifactAssociation> builder)
    {
        builder.ToTable("MigrationRunArtifactAssociations", "Foundation");
        builder.HasKey(association => association.ArtifactId);

        builder.Property(association => association.CreatedAtUtc).HasColumnType("datetime2(7)");

        builder.HasOne(association => association.MigrationRun)
            .WithMany(run => run.ArtifactAssociations)
            .HasForeignKey(association => association.MigrationRunId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(association => association.Artifact)
            .WithOne(artifact => artifact.MigrationRunArtifactAssociation)
            .HasForeignKey<MigrationRunArtifactAssociation>(association => association.ArtifactId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasAlternateKey(association => new { association.MigrationRunId, association.ArtifactId });
        builder.HasIndex(association => association.MigrationRunId);
    }
}
