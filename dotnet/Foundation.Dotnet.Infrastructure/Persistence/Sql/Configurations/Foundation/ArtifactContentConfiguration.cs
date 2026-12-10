using Foundation.Dotnet.Infrastructure.Artifacts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class ArtifactContentConfiguration : IEntityTypeConfiguration<ArtifactContent>
{
    public void Configure(EntityTypeBuilder<ArtifactContent> builder)
    {
        builder.ToTable("ArtifactContents", "Foundation");
        builder.HasKey(content => content.Id);

        builder.Property(content => content.Id).ValueGeneratedNever();
        ConfigureUnlimitedString(builder.Property(content => content.ContentText));
        builder.Property(content => content.ContentBytes).HasColumnType("varbinary(max)");
        builder.Property(content => content.CreatedAtUtc).HasColumnType("datetime2(7)");

        builder.HasIndex(content => content.ArtifactId).IsUnique();
    }

    private static void ConfigureUnlimitedString(PropertyBuilder property)
    {
        property.HasColumnType("nvarchar(max)").IsUnicode();
        property.Metadata.SetMaxLength(null);
    }
}
