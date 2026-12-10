using Foundation.Dotnet.Infrastructure.Artifacts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class ArtifactProducerProvenanceConfiguration : IEntityTypeConfiguration<ArtifactProducerProvenance>
{
    public void Configure(EntityTypeBuilder<ArtifactProducerProvenance> builder)
    {
        builder.ToTable("ArtifactProducerProvenance", "Foundation");
        builder.HasKey(x => x.ArtifactId);
        builder.Property(x => x.ArtifactId).ValueGeneratedNever();
        builder.HasIndex(x => x.ProducerOperationId);
        builder.Property(x => x.ProducerRunId).HasMaxLength(256);
        builder.Property(x => x.ProducerIntentSha256).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(x => x.StorageKind).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(x => x.StorageIdentity).HasMaxLength(2048).IsRequired();
        builder.Property(x => x.ContentSha256).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(x => x.RegisteredAtUtc).HasColumnType("datetime2(7)");
    }
}

internal sealed class ArtifactConsumerReferenceConfiguration : IEntityTypeConfiguration<ArtifactConsumerReference>
{
    public void Configure(EntityTypeBuilder<ArtifactConsumerReference> builder)
    {
        builder.ToTable("ArtifactConsumerReferences", "Foundation");
        builder.HasKey(x => new {x.ArtifactId, x.ConsumerOperationId});
        builder.Property(x => x.ArtifactId).ValueGeneratedNever();
        builder.Property(x => x.ConsumerOperationId).ValueGeneratedNever();
        builder.HasIndex(x => new {x.ArtifactId, x.ReleasedAtUtc});
        builder.HasIndex(x => new {x.ConsumerOperationId, x.ReleasedAtUtc});
        builder.Property(x => x.ProducerRunId).HasMaxLength(256);
        builder.Property(x => x.ProducerIntentSha256).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(x => x.StorageKind).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(x => x.StorageIdentity).HasMaxLength(2048).IsRequired();
        builder.Property(x => x.ContentSha256).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(x => x.ConsumerIntentSha256).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(x => x.AcquiredAtUtc).HasColumnType("datetime2(7)");
        builder.Property(x => x.ReleasedAtUtc).HasColumnType("datetime2(7)");
    }
}
