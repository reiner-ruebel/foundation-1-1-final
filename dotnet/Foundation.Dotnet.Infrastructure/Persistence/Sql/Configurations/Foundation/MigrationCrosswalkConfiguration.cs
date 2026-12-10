using Foundation.Dotnet.Infrastructure.MigrationRuns;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class MigrationCrosswalkConfiguration : IEntityTypeConfiguration<MigrationCrosswalk>
{
    public void Configure(EntityTypeBuilder<MigrationCrosswalk> builder)
    {
        builder.ToTable("MigrationCrosswalks", "Foundation");
        builder.HasKey(crosswalk => crosswalk.Id);

        builder.Property(crosswalk => crosswalk.Id).ValueGeneratedNever();
        builder.Property(crosswalk => crosswalk.EntityKind).HasMaxLength(128).IsUnicode().IsRequired();
        builder.Property(crosswalk => crosswalk.OpaqueReference).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(crosswalk => crosswalk.CounterpartReference).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(crosswalk => crosswalk.IntentFingerprint).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(crosswalk => crosswalk.CreatedAtUtc).HasColumnType("datetime2(7)");

        builder.HasIndex(crosswalk => new
        {
            crosswalk.MigrationRunId,
            crosswalk.EntityKind,
            crosswalk.OpaqueReference
        }).IsUnique();
        builder.HasIndex(crosswalk => crosswalk.MigrationRunId);
    }
}
