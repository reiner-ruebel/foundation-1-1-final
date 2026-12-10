using Foundation.Dotnet.Application.MigrationRuns;
using Foundation.Dotnet.Infrastructure.MigrationRuns;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class MigrationRunConfiguration : IEntityTypeConfiguration<MigrationRun>
{
    public void Configure(EntityTypeBuilder<MigrationRun> builder)
    {
        builder.ToTable("MigrationRuns", "Foundation");
        builder.HasKey(run => run.Id);

        builder.Property(run => run.Id).ValueGeneratedNever();
        builder.Property(run => run.IntentKeyHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(run => run.IntentFingerprint).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(run => run.ContractFingerprint).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(run => run.MappingFingerprint).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(run => run.State).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(run => run.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(run => run.ActivatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(run => run.CancellationRecordedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(run => run.TerminalAtUtc).HasColumnType("datetime2(7)");
        builder.Property(run => run.UpdatedAtUtc).HasColumnType("datetime2(7)");

        builder.HasMany(run => run.Crosswalks)
            .WithOne(crosswalk => crosswalk.MigrationRun)
            .HasForeignKey(crosswalk => crosswalk.MigrationRunId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(run => run.IntentKeyHash).IsUnique();
        builder.HasIndex(run => new { run.State, run.CreatedAtUtc });
    }
}
