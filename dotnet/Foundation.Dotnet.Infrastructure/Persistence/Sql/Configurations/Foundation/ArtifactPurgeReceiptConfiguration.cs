using Foundation.Dotnet.Infrastructure.Artifacts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class ArtifactPurgeReceiptConfiguration : IEntityTypeConfiguration<ArtifactPurgeReceipt>
{
    public void Configure(EntityTypeBuilder<ArtifactPurgeReceipt> builder)
    {
        builder.ToTable("ArtifactPurgeReceipts", "Foundation");
        builder.HasKey(receipt => receipt.Id);

        builder.Property(receipt => receipt.Id).ValueGeneratedNever();
        builder.Property(receipt => receipt.ArtifactId).ValueGeneratedNever();
        builder.Property(receipt => receipt.RequestId).ValueGeneratedNever();
        builder.Property(receipt => receipt.StorageKind).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(receipt => receipt.ArtifactType).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(receipt => receipt.JobId).ValueGeneratedNever();
        builder.Property(receipt => receipt.Producer).HasMaxLength(128).IsUnicode();
        builder.Property(receipt => receipt.RetentionCategory).HasMaxLength(64).IsUnicode().IsRequired();
        builder.Property(receipt => receipt.ContentHash).HasMaxLength(128).IsUnicode(false);
        builder.Property(receipt => receipt.ActorUserId).HasMaxLength(128).IsUnicode();
        builder.Property(receipt => receipt.PolicyCode).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(receipt => receipt.ReasonCode).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(receipt => receipt.EligibleAtUtc).HasColumnType("datetime2(7)");
        builder.Property(receipt => receipt.DeletedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(receipt => receipt.PurgedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(receipt => receipt.PhysicalCleanupCompletedAtUtc).HasColumnType("datetime2(7)");

        builder.HasIndex(receipt => receipt.ArtifactId).IsUnique();
        builder.HasIndex(receipt => receipt.RequestId).IsUnique();
        builder.HasIndex(receipt => receipt.PurgedAtUtc);
    }
}
