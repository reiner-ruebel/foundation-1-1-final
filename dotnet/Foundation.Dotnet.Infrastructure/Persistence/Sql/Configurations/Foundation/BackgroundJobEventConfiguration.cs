using Foundation.Dotnet.Infrastructure.BackgroundJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class BackgroundJobEventConfiguration : IEntityTypeConfiguration<BackgroundJobEvent>
{
    public void Configure(EntityTypeBuilder<BackgroundJobEvent> builder)
    {
        builder.ToTable("BackgroundJobEvents", "Foundation");
        builder.HasKey(jobEvent => jobEvent.Id);

        builder.Property(jobEvent => jobEvent.Id).ValueGeneratedNever();
        builder.Property(jobEvent => jobEvent.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(jobEvent => jobEvent.EventType).HasMaxLength(64).IsUnicode().IsRequired();
        builder.Property(jobEvent => jobEvent.Severity).HasMaxLength(32).IsUnicode().IsRequired();
        builder.Property(jobEvent => jobEvent.Message).HasMaxLength(2048).IsUnicode();
        builder.Property(jobEvent => jobEvent.StatusBefore).HasConversion<string>().HasMaxLength(64);
        builder.Property(jobEvent => jobEvent.StatusAfter).HasConversion<string>().HasMaxLength(64);
        builder.Property(jobEvent => jobEvent.ProgressPercent).HasPrecision(9, 4);
        ConfigureUnlimitedString(builder.Property(jobEvent => jobEvent.DataJson));
        builder.Property(jobEvent => jobEvent.ExceptionType).HasMaxLength(512).IsUnicode();
        builder.Property(jobEvent => jobEvent.ExceptionMessage).HasMaxLength(2048).IsUnicode();
        ConfigureUnlimitedString(builder.Property(jobEvent => jobEvent.ExceptionStackTrace));

        builder.HasIndex(jobEvent => new { jobEvent.BackgroundJobId, jobEvent.CreatedAtUtc });
        builder.HasIndex(jobEvent => jobEvent.EventType);
    }

    private static void ConfigureUnlimitedString(PropertyBuilder<string?> property)
    {
        property.HasColumnType("nvarchar(max)").IsUnicode();
        property.Metadata.SetMaxLength(null);
    }
}
