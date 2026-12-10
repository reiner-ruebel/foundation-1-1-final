using Foundation.Dotnet.Infrastructure.BackgroundJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class BackgroundJobTerminalEffectConfiguration : IEntityTypeConfiguration<BackgroundJobTerminalEffect>
{
    public void Configure(EntityTypeBuilder<BackgroundJobTerminalEffect> builder)
    {
        builder.ToTable("BackgroundJobTerminalEffects", "Foundation");
        builder.HasKey(effect => effect.Id);
        builder.Property(effect => effect.Id).ValueGeneratedNever();
        builder.Property(effect => effect.EffectName).HasMaxLength(128).IsUnicode().IsRequired();
        builder.Property(effect => effect.EffectKey).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(effect => effect.State).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(effect => effect.LeaseToken).IsRequired();
        builder.Property(effect => effect.ResultReference).HasMaxLength(512).IsUnicode();
        builder.Property(effect => effect.ReservedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(effect => effect.UpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(effect => effect.CompletedAtUtc).HasColumnType("datetime2(7)");
        builder.HasIndex(effect => new { effect.BackgroundJobId, effect.EffectName }).IsUnique();
        builder.HasIndex(effect => effect.EffectKey).IsUnique();
    }
}
