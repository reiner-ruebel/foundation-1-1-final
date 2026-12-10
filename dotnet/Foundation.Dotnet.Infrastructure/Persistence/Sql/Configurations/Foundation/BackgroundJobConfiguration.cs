using Foundation.Dotnet.Infrastructure.BackgroundJobs;
using Foundation.Dotnet.Application.BackgroundJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class BackgroundJobConfiguration : IEntityTypeConfiguration<BackgroundJob>
{
    public void Configure(EntityTypeBuilder<BackgroundJob> builder)
    {
        builder.ToTable("BackgroundJobs", "Foundation");
        builder.HasKey(job => job.Id);

        builder.Property(job => job.Id).ValueGeneratedNever();
        builder.Property(job => job.JobType).HasMaxLength(256).IsUnicode().IsRequired();
        builder.Property(job => job.PayloadType).HasMaxLength(512).IsUnicode();
        ConfigureUnlimitedString(builder.Property(job => job.PayloadJson));
        builder.Property(job => job.Status).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(job => job.QueueName).HasMaxLength(128).IsUnicode().IsRequired();
        builder.Property(job => job.DeliveryPreference)
            .HasConversion<string>()
            .HasMaxLength(16)
            .HasDefaultValue(BackgroundOperationDeliveryPreference.None)
            .IsRequired();
        builder.Property(job => job.IdempotencyKey).HasMaxLength(128).IsUnicode();
        builder.Property(job => job.PayloadIntentHash).HasMaxLength(64).IsUnicode();

        builder.Property(job => job.CreatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.ScheduledAtUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.StartedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.CompletedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.NextAttemptAtUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.LockedUntilUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.HeartbeatAtUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.ProgressUpdatedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.CancellationRequestedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.UpdatedAtUtc).HasColumnType("datetime2(7)");

        builder.Property(job => job.ProgressPercent).HasPrecision(9, 4);

        builder.Property(job => job.LockedBy).HasMaxLength(256).IsUnicode();
        builder.Property(job => job.LeaseToken);
        builder.Property(job => job.LastErrorType).HasMaxLength(512).IsUnicode();
        builder.Property(job => job.LastErrorMessage).HasMaxLength(2048).IsUnicode();
        ConfigureUnlimitedString(builder.Property(job => job.LastErrorStackTrace));
        builder.Property(job => job.ProgressMessage).HasMaxLength(2048).IsUnicode();
        builder.Property(job => job.ResultArtifactType).HasMaxLength(128).IsUnicode();
        ConfigureUnlimitedString(builder.Property(job => job.ResultSummaryJson));
        builder.Property(job => job.CorrelationId).HasMaxLength(128).IsUnicode();
        builder.Property(job => job.TraceId).HasMaxLength(128).IsUnicode();
        builder.Property(job => job.RequestId).HasMaxLength(128).IsUnicode();
        builder.Property(job => job.CreatedByUserId).HasMaxLength(128).IsUnicode();
        builder.Property(job => job.CreatedByUserName).HasMaxLength(256).IsUnicode();
        builder.Property(job => job.CreatedByCompanyId).HasMaxLength(128).IsUnicode();
        builder.Property(job => job.CreatedByCompanyName).HasMaxLength(256).IsUnicode();
        builder.Property(job => job.OriginalActorUserId).HasMaxLength(128).IsUnicode();
        builder.Property(job => job.EffectiveSubjectUserId).HasMaxLength(128).IsUnicode();
        builder.Property(job => job.ImpersonationStartedAtUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.ImpersonationAbsoluteExpiresAtUtc).HasColumnType("datetime2(7)");
        builder.Property(job => job.ImpersonationStartReason).HasMaxLength(64).IsUnicode();
        builder.Property(job => job.ImpersonationCorrelationId).HasMaxLength(128).IsUnicode();
        builder.Property(job => job.CancellationReason).HasMaxLength(2048).IsUnicode();

        builder.HasMany(job => job.Events)
            .WithOne(jobEvent => jobEvent.BackgroundJob)
            .HasForeignKey(jobEvent => jobEvent.BackgroundJobId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(job => job.Checkpoints)
            .WithOne(checkpoint => checkpoint.BackgroundJob)
            .HasForeignKey(checkpoint => checkpoint.BackgroundJobId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(job => job.TerminalEffects)
            .WithOne(effect => effect.BackgroundJob)
            .HasForeignKey(effect => effect.BackgroundJobId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(job => new { job.Status, job.ScheduledAtUtc, job.Priority });
        builder.HasIndex(job => new { job.QueueName, job.Status, job.ScheduledAtUtc });
        builder.HasIndex(job => job.JobType);
        builder.HasIndex(job => job.CorrelationId);
        builder.HasIndex(job => job.TraceId);
        builder.HasIndex(job => job.CreatedAtUtc);
        builder.HasIndex(job => job.ImpersonationSessionId);
        builder.HasIndex(job => new { job.JobType, job.QueueName, job.IdempotencyKey }).IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL");
    }

    private static void ConfigureUnlimitedString(PropertyBuilder property)
    {
        property.HasColumnType("nvarchar(max)").IsUnicode();
        property.Metadata.SetMaxLength(null);
    }
}
