using Foundation.Dotnet.Infrastructure.Cache;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class CacheEntryConfiguration : IEntityTypeConfiguration<CacheEntry>
{
    public void Configure(EntityTypeBuilder<CacheEntry> builder)
    {
        builder.ToTable("CacheEntries", "Foundation");
        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.Scope).HasMaxLength(128).IsUnicode().IsRequired();
        builder.Property(entry => entry.Region).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(entry => entry.CacheKey).HasMaxLength(1024).IsUnicode().IsRequired();
        builder.Property(entry => entry.KeyHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(entry => entry.Version).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(entry => entry.Status).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(entry => entry.ValueType).HasMaxLength(512).IsUnicode();
        builder.Property(entry => entry.Serializer).HasMaxLength(64).IsUnicode().IsRequired();
        ConfigureUnlimitedString(builder.Property(entry => entry.ContentJson));
        builder.Property(entry => entry.ContentBytes).HasColumnType("varbinary(max)");
        builder.Property(entry => entry.ContentHash).HasMaxLength(64).IsUnicode(false);
        ConfigureUnlimitedString(builder.Property(entry => entry.TagsJson));
        ConfigureUnlimitedString(builder.Property(entry => entry.MetadataJson));
        builder.Property(entry => entry.InvalidationReason).HasMaxLength(2048).IsUnicode();

        builder.Property(entry => entry.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(entry => entry.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(entry => entry.LastAccessedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(entry => entry.ExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(entry => entry.InvalidatedAtUtc).HasColumnType("datetime2(7)");

        builder.HasIndex(entry => new { entry.Scope, entry.Region, entry.KeyHash, entry.Version }).IsUnique();
        builder.HasIndex(entry => new { entry.Scope, entry.Region, entry.Version });
        builder.HasIndex(entry => new { entry.Scope, entry.Region, entry.Status });
        builder.HasIndex(entry => entry.ExpiresAtUtc);
        builder.HasIndex(entry => entry.Status);
    }

    private static void ConfigureUnlimitedString(PropertyBuilder property)
    {
        property.HasColumnType("nvarchar(max)").IsUnicode();
        property.Metadata.SetMaxLength(null);
    }
}
