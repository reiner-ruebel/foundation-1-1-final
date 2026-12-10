using Foundation.Dotnet.Infrastructure.ExternalApis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class FoundationExternalApiAuditEvidenceDebtConfiguration
    : IEntityTypeConfiguration<FoundationExternalApiAuditEvidenceDebt>
{
    public void Configure(EntityTypeBuilder<FoundationExternalApiAuditEvidenceDebt> builder)
    {
        builder.ToTable("ExternalApiAuditEvidenceDebts", "Foundation");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.AuditAttemptId).IsRequired();
        builder.Property(item => item.PreparedAttemptJson)
            .HasMaxLength(1_200_000)
            .HasColumnType("nvarchar(max)");
        builder.Property(item => item.PreparedAttemptSha256)
            .HasMaxLength(64)
            .IsUnicode(false)
            .IsRequired();
        builder.Property(item => item.CurrentPayloadSha256)
            .HasMaxLength(64)
            .IsUnicode(false)
            .IsRequired();
        builder.Property(item => item.State).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.FailureCode).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.InitialFailureCode).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.LeaseOwner).HasMaxLength(128).IsUnicode();
        builder.Property(item => item.NextAttemptAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.RequestPayloadExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.ResponsePayloadExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.RequestPayloadSuppressedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.ResponsePayloadSuppressedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.LeaseExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.CompletedAtUtc).HasColumnType("datetime2(7)");
        builder.HasIndex(item => item.AuditAttemptId).IsUnique();
        builder.HasIndex(item => new { item.State, item.NextAttemptAtUtc });
        builder.HasIndex(item => item.RequestPayloadExpiresAtUtc);
        builder.HasIndex(item => item.ResponsePayloadExpiresAtUtc);
        builder.HasIndex(item => item.LeaseExpiresAtUtc);
    }
}
