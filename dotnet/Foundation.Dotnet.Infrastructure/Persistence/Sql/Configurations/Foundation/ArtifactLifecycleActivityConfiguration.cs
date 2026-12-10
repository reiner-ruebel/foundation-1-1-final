using Foundation.Dotnet.Infrastructure.Artifacts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class ArtifactLifecycleActivityConfiguration : IEntityTypeConfiguration<ArtifactLifecycleActivity>
{
    public void Configure(EntityTypeBuilder<ArtifactLifecycleActivity> builder)
    {
        builder.ToTable("ArtifactLifecycleActivities", "Foundation");
        builder.HasKey(activity => activity.Id);

        builder.Property(activity => activity.Id).ValueGeneratedNever();
        builder.Property(activity => activity.Action).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(activity => activity.FromStatus).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(activity => activity.ToStatus).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(activity => activity.ActorUserId).HasMaxLength(128).IsUnicode();
        builder.Property(activity => activity.OriginalActorUserId).HasMaxLength(128).IsUnicode();
        builder.Property(activity => activity.EffectiveSubjectUserId).HasMaxLength(128).IsUnicode();
        builder.Property(activity => activity.ImpersonationStartReason).HasMaxLength(64).IsUnicode();
        builder.Property(activity => activity.ImpersonationCorrelationId).HasMaxLength(128).IsUnicode();
        builder.Property(activity => activity.ImpersonationStartedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(activity => activity.ReasonCode).HasMaxLength(64).IsUnicode(false);
        builder.Property(activity => activity.OccurredAtUtc).HasColumnType("datetime2(7)");

        builder.HasOne(activity => activity.Artifact)
            .WithMany(artifact => artifact.LifecycleActivities)
            .HasForeignKey(activity => activity.ArtifactId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(activity => new { activity.ArtifactId, activity.OccurredAtUtc });
        builder.HasIndex(activity => activity.ImpersonationSessionId);
    }
}
