using Foundation.Dotnet.Application.FileManager;
using Foundation.Dotnet.Infrastructure.FileManager;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class FileManagerShareGrantConfiguration : IEntityTypeConfiguration<FileManagerShareGrantEntity>
{
    public void Configure(EntityTypeBuilder<FileManagerShareGrantEntity> builder)
    {
        builder.ToTable("FileManagerShareGrants", "Foundation");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.SourceRootKey).HasMaxLength(64).IsRequired();
        builder.Property(item => item.SourceSegmentsJson).HasColumnType("nvarchar(max)").IsRequired();
        builder.Property(item => item.GrantorSubjectKey).HasMaxLength(128).IsRequired();
        builder.Property(item => item.GranteeSubjectKey).HasMaxLength(128);
        builder.Property(item => item.SubmittedReference).HasMaxLength(320).IsRequired();
        builder.Property(item => item.SourceKind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(item => item.Mode).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(item => item.State).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(item => item.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.ExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.HasIndex(item => new { item.GrantorSubjectKey, item.SourceRootKey });
        builder.HasIndex(item => new { item.GranteeSubjectKey, item.State, item.ExpiresAtUtc });
        builder.HasMany(item => item.Events).WithOne(item => item.Grant).HasForeignKey(item => item.GrantId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class FileManagerShareEventConfiguration : IEntityTypeConfiguration<FileManagerShareEventEntity>
{
    public void Configure(EntityTypeBuilder<FileManagerShareEventEntity> builder)
    {
        builder.ToTable("FileManagerShareEvents", "Foundation");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.Code).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.OccurredAtUtc).HasColumnType("datetime2(7)");
        builder.Property(item => item.ActorSubjectKey).HasMaxLength(128);
        builder.HasIndex(item => new { item.GrantId, item.OccurredAtUtc });
        builder.HasIndex(item => item.OccurredAtUtc);
    }
}
