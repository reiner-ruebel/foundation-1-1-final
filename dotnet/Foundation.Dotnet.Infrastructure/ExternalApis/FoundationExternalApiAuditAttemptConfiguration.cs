using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

internal sealed class FoundationExternalApiAuditAttemptConfiguration
    : IEntityTypeConfiguration<FoundationExternalApiAuditAttempt>
{
    public void Configure(EntityTypeBuilder<FoundationExternalApiAuditAttempt> builder)
    {
        builder.ToTable("ExternalApiAuditAttempts", FoundationExternalApiAuditPersistence.SchemaName);
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Property(item => item.LogicalCallId).IsRequired();
        builder.Property(item => item.AttemptOrdinal).IsRequired();
        Required(builder.Property(item => item.ProviderName), 128);
        Required(builder.Property(item => item.EndpointName), 256);
        Required(builder.Property(item => item.AuditManifestVersion), 64);
        Required(builder.Property(item => item.HttpMethod), 16);
        Optional(builder.Property(item => item.BusinessCorrelationId), 128);
        Optional(builder.Property(item => item.ImpersonationStartReason), 512);
        Optional(builder.Property(item => item.ImpersonationCorrelationId), 128);
        Optional(builder.Property(item => item.Scheme), 16);
        Optional(builder.Property(item => item.Host), 512);
        Required(builder.Property(item => item.Path), 2048);
        Required(builder.Property(item => item.QueryNamesJson), 16384);
        Optional(builder.Property(item => item.ErrorCode), 128);
        Required(builder.Property(item => item.RequestHeadersJson), 32768);
        Required(builder.Property(item => item.ResponseHeadersJson), 32768);
        Optional(builder.Property(item => item.RequestRedactedSha256), 64);
        Optional(builder.Property(item => item.ResponseRedactedSha256), 64);
        builder.Property(item => item.RequestBody).HasColumnType("nvarchar(max)");
        builder.Property(item => item.ResponseBody).HasColumnType("nvarchar(max)");
        builder.Property(item => item.Outcome).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.RequestBodyState).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(item => item.ResponseBodyState).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.HasIndex(item => new { item.LogicalCallId, item.AttemptOrdinal }).IsUnique();
        builder.HasIndex(item => item.BusinessCorrelationId);
        builder.HasIndex(item => new { item.ImpersonationSessionId, item.StartedAtUtc });
        builder.HasIndex(item => item.StartedAtUtc);
        builder.HasIndex(item => new { item.ProviderName, item.EndpointName, item.StartedAtUtc });
        builder.HasIndex(item => new { item.Outcome, item.StatusCode, item.StartedAtUtc });
        builder.HasIndex(item => item.RequestPayloadExpiresAtUtc);
        builder.HasIndex(item => item.ResponsePayloadExpiresAtUtc);
    }

    private static void Required(PropertyBuilder<string> property, int maximumLength) =>
        property.HasMaxLength(maximumLength).IsUnicode().IsRequired();

    private static void Optional(PropertyBuilder<string?> property, int maximumLength) =>
        property.HasMaxLength(maximumLength).IsUnicode();
}
