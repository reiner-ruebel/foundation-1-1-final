using Foundation.Dotnet.Infrastructure.Artifacts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class ArtifactConfiguration : IEntityTypeConfiguration<Artifact>
{
    public void Configure(EntityTypeBuilder<Artifact> builder)
    {
        builder.ToTable("Artifacts", "Foundation");
        builder.HasKey(artifact => artifact.Id);

        builder.Property(artifact => artifact.Id).ValueGeneratedNever();
        builder.Property(artifact => artifact.ArtifactType).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(artifact => artifact.StorageKind).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(artifact => artifact.Status).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(artifact => artifact.Title).HasMaxLength(512).IsUnicode();
        builder.Property(artifact => artifact.Description).HasMaxLength(2048).IsUnicode();
        builder.Property(artifact => artifact.Group).HasMaxLength(256).IsUnicode();
        ConfigureUnlimitedString(builder.Property(artifact => artifact.TagsJson));
        builder.Property(artifact => artifact.MimeType).HasMaxLength(256).IsUnicode();
        builder.Property(artifact => artifact.FileName).HasMaxLength(512).IsUnicode();
        builder.Property(artifact => artifact.FileExtension).HasMaxLength(32).IsUnicode();
        builder.Property(artifact => artifact.StoragePath).HasMaxLength(2048).IsUnicode();
        builder.Property(artifact => artifact.ExternalUrl).HasMaxLength(2048).IsUnicode();
        builder.Property(artifact => artifact.ContentHash).HasMaxLength(128).IsUnicode();
        builder.Property(artifact => artifact.AcquisitionKeyHash).HasMaxLength(64).IsUnicode(false);
        builder.Property(artifact => artifact.RunId).HasMaxLength(256).IsUnicode();
        builder.Property(artifact => artifact.CorrelationId).HasMaxLength(128).IsUnicode();
        builder.Property(artifact => artifact.TraceId).HasMaxLength(128).IsUnicode();
        builder.Property(artifact => artifact.RequestId).HasMaxLength(128).IsUnicode();
        builder.Property(artifact => artifact.Producer).HasMaxLength(128).IsUnicode();
        builder.Property(artifact => artifact.ProducerVersion).HasMaxLength(128).IsUnicode();
        ConfigureUnlimitedString(builder.Property(artifact => artifact.MetadataJson));
        builder.Property(artifact => artifact.RetentionCategory).HasMaxLength(64).IsUnicode().IsRequired();
        builder.Property(artifact => artifact.CreatedByUserId).HasMaxLength(128).IsUnicode();
        builder.Property(artifact => artifact.CreatedByUserName).HasMaxLength(256).IsUnicode();
        builder.Property(artifact => artifact.CreatedByCompanyId).HasMaxLength(128).IsUnicode();
        builder.Property(artifact => artifact.CreatedByCompanyName).HasMaxLength(256).IsUnicode();
        builder.Property(artifact => artifact.OriginalActorUserId).HasMaxLength(128).IsUnicode();
        builder.Property(artifact => artifact.EffectiveSubjectUserId).HasMaxLength(128).IsUnicode();
        builder.Property(artifact => artifact.ImpersonationStartReason).HasMaxLength(64).IsUnicode();
        builder.Property(artifact => artifact.ImpersonationCorrelationId).HasMaxLength(128).IsUnicode();

        builder.Property(artifact => artifact.ExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(artifact => artifact.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(artifact => artifact.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(artifact => artifact.AvailableAtUtc).HasColumnType("datetime2(7)");
        builder.Property(artifact => artifact.DeletedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(artifact => artifact.ImpersonationStartedAtUtc).HasColumnType("datetime2(7)");

        builder.HasOne(artifact => artifact.Content)
            .WithOne(content => content.Artifact)
            .HasForeignKey<ArtifactContent>(content => content.ArtifactId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(artifact => artifact.ArtifactType);
        builder.HasIndex(artifact => artifact.StorageKind);
        builder.HasIndex(artifact => artifact.Status);
        builder.HasIndex(artifact => artifact.Group);
        builder.HasIndex(artifact => artifact.RunId);
        builder.HasIndex(artifact => artifact.JobId);
        builder.HasIndex(artifact => new { artifact.JobId, artifact.RunId, artifact.AcquisitionKeyHash })
            .IsUnique()
            .HasFilter("[AcquisitionKeyHash] IS NOT NULL");
        builder.HasIndex(artifact => artifact.Producer);
        builder.HasIndex(artifact => artifact.CreatedAtUtc);
        builder.HasIndex(artifact => artifact.CorrelationId);
        builder.HasIndex(artifact => artifact.TraceId);
        builder.HasIndex(artifact => artifact.ImpersonationSessionId);
    }

    private static void ConfigureUnlimitedString(PropertyBuilder property)
    {
        property.HasColumnType("nvarchar(max)").IsUnicode();
        property.Metadata.SetMaxLength(null);
    }
}
