using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Infrastructure.Audit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation;

internal sealed class HttpAuditLogConfiguration : IEntityTypeConfiguration<HttpAuditLog>
{
    public void Configure(EntityTypeBuilder<HttpAuditLog> builder)
    {
        builder.ToTable("HttpAuditLogs", "Foundation");

        builder.HasKey(log => log.Id);

        builder.Property(log => log.Id).ValueGeneratedNever();
        builder.Property(log => log.Direction)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        ConfigureString(builder.Property(log => log.ApplicationName), 128);
        ConfigureString(builder.Property(log => log.EnvironmentName), 64);
        ConfigureString(builder.Property(log => log.CorrelationId), 128);
        ConfigureString(builder.Property(log => log.TraceId), 128);
        ConfigureString(builder.Property(log => log.RequestId), 128);
        ConfigureString(builder.Property(log => log.HttpMethod), 16);
        ConfigureString(builder.Property(log => log.Scheme), 16);
        ConfigureString(builder.Property(log => log.Host), 512);
        ConfigureString(builder.Property(log => log.Path), 2048);
        ConfigureString(builder.Property(log => log.QueryString), 4000);
        ConfigureString(builder.Property(log => log.RoutePattern), 2048);
        ConfigureString(builder.Property(log => log.TargetUrl), 4000);
        ConfigureString(builder.Property(log => log.UserId), 128);
        ConfigureString(builder.Property(log => log.UserName), 256);
        ConfigureString(builder.Property(log => log.CompanyId), 128);
        ConfigureString(builder.Property(log => log.CompanyName), 256);
        ConfigureString(builder.Property(log => log.OriginalActorUserId), 128);
        ConfigureString(builder.Property(log => log.EffectiveSubjectUserId), 128);
        ConfigureString(builder.Property(log => log.ImpersonationStartReason), 64);
        ConfigureString(builder.Property(log => log.ImpersonationCorrelationId), 128);
        ConfigureString(builder.Property(log => log.RemoteIpAddress), 128);
        ConfigureString(builder.Property(log => log.UserAgent), 1024);
        ConfigureString(builder.Property(log => log.ProviderName), 128);
        ConfigureString(builder.Property(log => log.EndpointName), 256);
        ConfigureString(builder.Property(log => log.ExceptionType), 512);
        ConfigureString(builder.Property(log => log.ExceptionMessage), 2048);

        builder.Property(log => log.StartedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Required).HasColumnType("datetime2(7)");
        builder.Property(log => log.CompletedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Required).HasColumnType("datetime2(7)");
        builder.Property(log => log.CreatedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Required).HasColumnType("datetime2(7)");
        builder.Property(log => log.ImpersonationStartedAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");
        builder.Property(log => log.ImpersonationAbsoluteExpiresAtUtc).HasConversion(FoundationUtcDateTimeConverters.Optional).HasColumnType("datetime2(7)");

        ConfigureUnlimitedString(builder.Property(log => log.RequestHeadersJson));
        ConfigureUnlimitedString(builder.Property(log => log.ResponseHeadersJson));
        ConfigureUnlimitedString(builder.Property(log => log.RequestBody));
        ConfigureUnlimitedString(builder.Property(log => log.ResponseBody));
        ConfigureUnlimitedString(builder.Property(log => log.ExceptionStackTrace));

        builder.HasIndex(log => log.StartedAtUtc);
        builder.HasIndex(log => log.CorrelationId);
        builder.HasIndex(log => log.TraceId);
        builder.HasIndex(log => log.StatusCode);
        builder.HasIndex(log => new { log.Direction, log.StartedAtUtc });
        builder.HasIndex(log => log.Path);
        builder.HasIndex(log => log.ImpersonationSessionId);
    }

    private static void ConfigureString(
        PropertyBuilder<string?> property,
        int maxLength)
    {
        property.HasMaxLength(maxLength).IsUnicode();
    }

    private static void ConfigureUnlimitedString(PropertyBuilder<string?> property)
    {
        property.HasColumnType("nvarchar(max)").IsUnicode();
        property.Metadata.SetMaxLength(null);
    }
}
