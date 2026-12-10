using Foundation.Dotnet.Infrastructure.MigrationRuns;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class MigrationRunOperationAssociationConfiguration : IEntityTypeConfiguration<MigrationRunOperationAssociation>
{
    public void Configure(EntityTypeBuilder<MigrationRunOperationAssociation> builder)
    {
        builder.ToTable("MigrationRunOperationAssociations", "Foundation");
        builder.HasKey(association => association.MigrationRunId);

        builder.Property(association => association.CreatedAtUtc).HasColumnType("datetime2(7)");

        builder.HasOne(association => association.MigrationRun)
            .WithOne(run => run.OperationAssociation)
            .HasForeignKey<MigrationRunOperationAssociation>(association => association.MigrationRunId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(association => association.BackgroundJob)
            .WithOne(job => job.MigrationRunOperationAssociation)
            .HasForeignKey<MigrationRunOperationAssociation>(association => association.BackgroundJobId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(association => association.BackgroundJobId).IsUnique();
    }
}
