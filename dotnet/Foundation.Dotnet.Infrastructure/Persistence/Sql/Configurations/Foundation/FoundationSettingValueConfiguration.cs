using Foundation.Dotnet.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class FoundationSettingValueConfiguration : IEntityTypeConfiguration<FoundationSettingValueEntity>
{
    public void Configure(EntityTypeBuilder<FoundationSettingValueEntity> builder)
    {
        builder.ToTable("SettingValues", "Foundation", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_SettingValues_Global_UserId_Null",
                "[Scope] <> 'Global' OR [UserId] IS NULL");
            tableBuilder.HasCheckConstraint(
                "CK_SettingValues_User_UserId_NotNull",
                "[Scope] <> 'User' OR [UserId] IS NOT NULL");
        });
        builder.HasKey(value => value.Id);

        builder.Property(value => value.Id).ValueGeneratedNever();
        builder.Property(value => value.AppId).HasMaxLength(128).IsUnicode().IsRequired();
        builder.Property(value => value.Key).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(value => value.Scope).HasConversion<string>().HasMaxLength(32).IsRequired();
        ConfigureUnlimitedString(builder.Property(value => value.ValueJson));
        builder.Property(value => value.ValueType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(value => value.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(value => value.UpdatedAtUtc).HasColumnType("datetime2(7)");

        builder.HasIndex(value => new { value.AppId, value.Key, value.Scope })
            .IsUnique()
            .HasFilter("[Scope] = 'Global'")
            .HasDatabaseName("UX_SettingValues_Global");

        builder.HasIndex(value => new { value.AppId, value.Key, value.Scope, value.UserId })
            .IsUnique()
            .HasFilter("[Scope] = 'User' AND [UserId] IS NOT NULL")
            .HasDatabaseName("UX_SettingValues_User");

        builder.HasIndex(value => new { value.AppId, value.Scope });
        builder.HasIndex(value => value.UserId);
        builder.HasIndex(value => value.UpdatedAtUtc);
    }

    private static void ConfigureUnlimitedString(PropertyBuilder property)
    {
        property.HasColumnType("nvarchar(max)").IsUnicode();
        property.Metadata.SetMaxLength(null);
    }
}
