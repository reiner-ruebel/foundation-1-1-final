using Foundation.Dotnet.Infrastructure.Audit;
using Foundation.Dotnet.Infrastructure.Artifacts;
using Foundation.Dotnet.Infrastructure.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Cache;
using Foundation.Dotnet.Infrastructure.CompanyMetadata;
using Foundation.Dotnet.Infrastructure.ExternalApis;
using Foundation.Dotnet.Infrastructure.Identity;
using Foundation.Dotnet.Infrastructure.FileManager;
using Foundation.Dotnet.Infrastructure.Notifications;
using Foundation.Dotnet.Infrastructure.OperationDelivery;
using Foundation.Dotnet.Infrastructure.MigrationRuns;
using Foundation.Dotnet.Infrastructure.Settings;
using Foundation.Dotnet.Infrastructure.UiPreferences;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;

public class FoundationDbContext(DbContextOptions<FoundationDbContext> options)
    : IdentityDbContext<
        FoundationUser,
        FoundationRole,
        Guid,
        FoundationUserClaim,
        FoundationUserRole,
        FoundationUserLogin,
        FoundationRoleClaim,
        FoundationUserToken>(options)
{
    public DbSet<HttpAuditLog> HttpAuditLogs => Set<HttpAuditLog>();

    public DbSet<FileManagerShareGrantEntity> FileManagerShareGrants => Set<FileManagerShareGrantEntity>();

    public DbSet<FileManagerShareEventEntity> FileManagerShareEvents => Set<FileManagerShareEventEntity>();

    public DbSet<BackgroundJob> BackgroundJobs => Set<BackgroundJob>();

    public DbSet<BackgroundJobEvent> BackgroundJobEvents => Set<BackgroundJobEvent>();

    public DbSet<BackgroundJobCheckpoint> BackgroundJobCheckpoints => Set<BackgroundJobCheckpoint>();

    public DbSet<BackgroundJobTerminalEffect> BackgroundJobTerminalEffects => Set<BackgroundJobTerminalEffect>();

    internal DbSet<FoundationOperationDeliveryOutboxItem> OperationDeliveryOutbox => Set<FoundationOperationDeliveryOutboxItem>();

    internal DbSet<FoundationExternalApiAuditEvidenceDebt> ExternalApiAuditEvidenceDebts => Set<FoundationExternalApiAuditEvidenceDebt>();

    internal DbSet<FoundationNotificationItem> Notifications => Set<FoundationNotificationItem>();

    public DbSet<Artifact> Artifacts => Set<Artifact>();

    public DbSet<ArtifactContent> ArtifactContents => Set<ArtifactContent>();

    public DbSet<ArtifactLifecycleActivity> ArtifactLifecycleActivities => Set<ArtifactLifecycleActivity>();

    public DbSet<ArtifactPurgeReceipt> ArtifactPurgeReceipts => Set<ArtifactPurgeReceipt>();

    public DbSet<ArtifactProducerProvenance> ArtifactProducerProvenance => Set<ArtifactProducerProvenance>();

    public DbSet<ArtifactConsumerReference> ArtifactConsumerReferences => Set<ArtifactConsumerReference>();

    public DbSet<MigrationRun> MigrationRuns => Set<MigrationRun>();

    public DbSet<MigrationCrosswalk> MigrationCrosswalks => Set<MigrationCrosswalk>();

    public DbSet<MigrationRunOperationAssociation> MigrationRunOperationAssociations => Set<MigrationRunOperationAssociation>();

    public DbSet<MigrationRunArtifactAssociation> MigrationRunArtifactAssociations => Set<MigrationRunArtifactAssociation>();

    public DbSet<MigrationRunReconciliationEnvelope> MigrationRunReconciliationEnvelopes => Set<MigrationRunReconciliationEnvelope>();

    public DbSet<CacheEntry> CacheEntries => Set<CacheEntry>();

    public DbSet<FoundationSettingValueEntity> SettingValues => Set<FoundationSettingValueEntity>();

    public DbSet<FoundationUiPreferenceEntity> UiPreferences => Set<FoundationUiPreferenceEntity>();

    public DbSet<FoundationCompanyMetadataValueEntity> CompanyMetadataValues => Set<FoundationCompanyMetadataValueEntity>();

    public DbSet<FoundationCompany> Companies => Set<FoundationCompany>();

    public DbSet<FoundationUserCompany> UserCompanies => Set<FoundationUserCompany>();

    public DbSet<FoundationPermission> Permissions => Set<FoundationPermission>();

    public DbSet<FoundationRolePermission> RolePermissions => Set<FoundationRolePermission>();

    public DbSet<FoundationUserPermission> UserPermissions => Set<FoundationUserPermission>();

    public DbSet<FoundationRefreshToken> RefreshTokens => Set<FoundationRefreshToken>();

    public DbSet<FoundationImpersonationSession> ImpersonationSessions => Set<FoundationImpersonationSession>();

    public DbSet<FoundationImpersonationTransition> ImpersonationTransitions => Set<FoundationImpersonationTransition>();

    public DbSet<FoundationIdentityAuditEvent> IdentityAuditEvents => Set<FoundationIdentityAuditEvent>();

    public DbSet<FoundationAuthAbuseEvidence> AuthAbuseEvidence => Set<FoundationAuthAbuseEvidence>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasAnnotation("Relational:Collation", "SQL_Latin1_General_CP1_CI_AS");
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(FoundationDbContext).Assembly,
            type => type.Namespace is not null &&
                    type.Namespace.StartsWith(GetConfigurationNamespacePrefix(), StringComparison.Ordinal));
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        configurationBuilder.Properties<decimal>().HavePrecision(19, 8);
        configurationBuilder.Properties<string>().AreUnicode(true).HaveMaxLength(256);
        configurationBuilder.Properties<DateTime>().HaveColumnType("datetime2(0)");
    }

    private static string GetConfigurationNamespacePrefix() =>
        "Foundation.Dotnet.Infrastructure.Persistence.Sql.Configurations.Foundation";
}
