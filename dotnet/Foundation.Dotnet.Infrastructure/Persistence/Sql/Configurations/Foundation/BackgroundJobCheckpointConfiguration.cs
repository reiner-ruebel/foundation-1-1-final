using Foundation.Dotnet.Infrastructure.BackgroundJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class BackgroundJobCheckpointConfiguration : IEntityTypeConfiguration<BackgroundJobCheckpoint>
{
    public void Configure(EntityTypeBuilder<BackgroundJobCheckpoint> builder)
    {
        builder.ToTable("BackgroundJobCheckpoints", "Foundation");
        builder.HasKey(checkpoint => checkpoint.Id);
        builder.Property(checkpoint => checkpoint.Id).ValueGeneratedNever();
        builder.Property(checkpoint => checkpoint.Key).HasMaxLength(128).IsUnicode().IsRequired();
        builder.Property(checkpoint => checkpoint.State).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(checkpoint => checkpoint.Message).HasMaxLength(2048).IsUnicode();
        builder.Property(checkpoint => checkpoint.ProgressPercent).HasPrecision(9, 4);
        builder.Property(checkpoint => checkpoint.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(checkpoint => checkpoint.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.HasIndex(checkpoint => new { checkpoint.BackgroundJobId, checkpoint.Key }).IsUnique();
        builder.HasIndex(checkpoint => new { checkpoint.BackgroundJobId, checkpoint.Ordinal });
    }
}
