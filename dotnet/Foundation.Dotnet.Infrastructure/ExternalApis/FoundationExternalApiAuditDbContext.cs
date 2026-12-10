using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

internal sealed class FoundationExternalApiAuditDbContext(
    DbContextOptions<FoundationExternalApiAuditDbContext> options) : DbContext(options)
{
    internal DbSet<FoundationExternalApiAuditAttempt> Attempts => Set<FoundationExternalApiAuditAttempt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasAnnotation("Relational:Collation", "SQL_Latin1_General_CP1_CI_AS");
        modelBuilder.ApplyConfiguration(new FoundationExternalApiAuditAttemptConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<string>().AreUnicode(true).HaveMaxLength(256);
        configurationBuilder.Properties<DateTime>().HaveColumnType("datetime2(7)");
    }
}
