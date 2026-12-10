using Foundation.Dotnet.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class FoundationAuthAbuseEvidenceConfiguration : IEntityTypeConfiguration<FoundationAuthAbuseEvidence>
{
    public void Configure(EntityTypeBuilder<FoundationAuthAbuseEvidence> builder)
    {
        builder.ToTable("AuthAbuseEvidence", "Foundation");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.OccurredAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.Kind).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.AuthPhase).HasMaxLength(64).IsRequired();
        builder.Property(item => item.AccountCohortToken).HasMaxLength(96).IsUnicode(false);
        builder.Property(item => item.SourceCohortToken).HasMaxLength(96).IsUnicode(false);
        builder.Property(item => item.WindowStartedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.WindowEndsAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.Classifier).HasMaxLength(128).IsRequired();
        var metadataProperty = builder.Property(item => item.ClassifierMetadataJson).HasColumnType("nvarchar(max)");
        metadataProperty.Metadata.SetMaxLength(null);
        builder.Property(item => item.ExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.HasIndex(item => item.ExpiresAtUtc);
        builder.HasIndex(item => new { item.Classifier, item.AuthPhase, item.AccountCohortToken, item.OccurredAtUtc });
        builder.HasIndex(item => new { item.Classifier, item.AuthPhase, item.SourceCohortToken, item.WindowEndsAtUtc });
        builder.HasIndex(item => new { item.Kind, item.OccurredAtUtc });
    }
}
