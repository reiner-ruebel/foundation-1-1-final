using Foundation.Dotnet.Infrastructure.CompanyMetadata;
using Foundation.Dotnet.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class FoundationCompanyMetadataValueConfiguration : IEntityTypeConfiguration<FoundationCompanyMetadataValueEntity>
{
    public void Configure(EntityTypeBuilder<FoundationCompanyMetadataValueEntity> builder)
    {
        builder.ToTable("CompanyMetadataValues", "Foundation");
        builder.HasKey(value => value.Id);

        builder.Property(value => value.Id).ValueGeneratedNever();
        builder.Property(value => value.AppId).HasMaxLength(128).IsUnicode().IsRequired();
        builder.Property(value => value.Key).HasMaxLength(256).IsUnicode().IsRequired();
        ConfigureUnlimitedString(builder.Property(value => value.ValueJson));
        builder.Property(value => value.ValueType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(value => value.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(value => value.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(value => value.ConcurrencyStamp).HasMaxLength(64).IsConcurrencyToken().IsRequired();

        builder.HasOne<FoundationCompany>()
            .WithMany()
            .HasForeignKey(value => value.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(value => new { value.CompanyId, value.AppId, value.Key })
            .IsUnique()
            .HasDatabaseName("UX_CompanyMetadataValues_Company_App_Key");
        builder.HasIndex(value => new { value.AppId, value.Key });
        builder.HasIndex(value => value.CompanyId);
        builder.HasIndex(value => value.UpdatedAtUtc);
    }

    private static void ConfigureUnlimitedString(PropertyBuilder property)
    {
        property.HasColumnType("nvarchar(max)").IsUnicode();
        property.Metadata.SetMaxLength(null);
    }
}
