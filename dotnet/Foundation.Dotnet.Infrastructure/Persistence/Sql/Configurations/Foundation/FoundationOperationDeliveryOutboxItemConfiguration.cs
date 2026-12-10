using Foundation.Dotnet.Infrastructure.OperationDelivery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class FoundationOperationDeliveryOutboxItemConfiguration : IEntityTypeConfiguration<FoundationOperationDeliveryOutboxItem>
{
    public void Configure(EntityTypeBuilder<FoundationOperationDeliveryOutboxItem> builder)
    {
        builder.ToTable("OperationDeliveryOutbox", "Foundation");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.ProducerKey).HasMaxLength(128).IsUnicode().IsRequired();
        builder.Property(item => item.EffectName).HasMaxLength(128).IsUnicode().IsRequired();
        builder.Property(item => item.EffectKey).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(item => item.Channel).HasMaxLength(32).IsUnicode().IsRequired();
        builder.Property(item => item.Preference).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(item => item.RecipientAddress).HasMaxLength(320).IsUnicode();
        builder.Property(item => item.RecipientReference).HasMaxLength(128).IsUnicode();
        builder.Property(item => item.TemplateKey).HasMaxLength(128).IsUnicode();
        builder.Property(item => item.TemplateDataJson)
            .HasMaxLength(FoundationOperationDeliverySafetyPolicy.MaxSerializedTemplateDataLength)
            .IsUnicode();
        builder.Property(item => item.ActionReference).HasMaxLength(256).IsUnicode();
        builder.Property(item => item.State).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.LeaseOwner).HasMaxLength(256).IsUnicode();
        builder.Property(item => item.LastFailureCode).HasMaxLength(64).IsUnicode();
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.CompletedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.NextAttemptAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.LeaseUntilUtc).HasColumnType("datetime2(7)");
        builder.HasOne(item => item.BackgroundJob)
            .WithMany()
            .HasForeignKey(item => item.BackgroundJobId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(item => item.EffectKey).IsUnique();
        builder.HasIndex(item => new { item.State, item.NextAttemptAtUtc });
        builder.HasIndex(item => item.BackgroundJobId);
    }
}
