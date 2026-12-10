using Foundation.Dotnet.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class FoundationNotificationItemConfiguration : IEntityTypeConfiguration<FoundationNotificationItem>
{
    public void Configure(EntityTypeBuilder<FoundationNotificationItem> builder)
    {
        builder.ToTable("Notifications", "Foundation");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.RecipientSubjectKey)
            .HasMaxLength(FoundationNotificationSafetyPolicy.MaxSubjectKeyLength)
            .IsUnicode()
            .IsRequired();
        builder.Property(item => item.ProducerKey)
            .HasMaxLength(FoundationNotificationSafetyPolicy.MaxProducerKeyLength)
            .IsUnicode()
            .IsRequired();
        builder.Property(item => item.TypeKey)
            .HasMaxLength(FoundationNotificationSafetyPolicy.MaxTypeKeyLength)
            .IsUnicode()
            .IsRequired();
        builder.Property(item => item.IdempotencyKey)
            .HasMaxLength(FoundationNotificationSafetyPolicy.MaxIdempotencyKeyLength)
            .IsUnicode()
            .IsRequired();
        builder.Property(item => item.DestinationKey)
            .HasMaxLength(FoundationNotificationSafetyPolicy.MaxDestinationKeyLength)
            .IsUnicode()
            .IsRequired();
        builder.Property(item => item.DestinationReference)
            .HasMaxLength(FoundationNotificationSafetyPolicy.MaxDestinationReferenceLength)
            .IsUnicode()
            .IsRequired();
        builder.Property(item => item.ImpersonationStartedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.ImpersonationStartReason).HasMaxLength(512).IsUnicode();
        builder.Property(item => item.ImpersonationCorrelationId).HasMaxLength(128).IsUnicode();
        builder.Property(item => item.ExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.ReadAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.DismissedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.HasIndex(item => new { item.RecipientSubjectKey, item.ProducerKey, item.IdempotencyKey }).IsUnique();
        builder.HasIndex(item => new { item.RecipientSubjectKey, item.DismissedAtUtc, item.ExpiresAtUtc });
        builder.HasIndex(item => new { item.ImpersonationSessionId, item.CreatedAtUtc });
    }
}
