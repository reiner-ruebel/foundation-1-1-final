using Foundation.Dotnet.Infrastructure.UiPreferences;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class FoundationUiPreferenceConfiguration : IEntityTypeConfiguration<FoundationUiPreferenceEntity>
{
    public void Configure(EntityTypeBuilder<FoundationUiPreferenceEntity> builder)
    {
        builder.ToTable("UiPreferences", "Foundation");
        builder.HasKey(preference => preference.Id);

        builder.Property(preference => preference.Id).ValueGeneratedNever();
        builder.Property(preference => preference.UserId).IsRequired();
        builder.Property(preference => preference.Scope).HasMaxLength(128).IsUnicode().IsRequired();
        builder.Property(preference => preference.Key).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(preference => preference.Version).HasMaxLength(64).IsUnicode().IsRequired();
        ConfigureUnlimitedString(builder.Property(preference => preference.ValueJson));
        builder.Property(preference => preference.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(preference => preference.UpdatedAtUtc).HasColumnType("datetime2(7)");

        builder.HasIndex(preference => new { preference.UserId, preference.Scope, preference.Key })
            .IsUnique()
            .HasDatabaseName("UX_UiPreferences_User_Scope_Key");

        builder.HasIndex(preference => new { preference.Scope, preference.Key });
        builder.HasIndex(preference => preference.UpdatedAtUtc);
    }

    private static void ConfigureUnlimitedString(PropertyBuilder property)
    {
        property.HasColumnType("nvarchar(max)").IsUnicode();
        property.Metadata.SetMaxLength(null);
    }
}
