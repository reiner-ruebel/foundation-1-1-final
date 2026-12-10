using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

internal sealed class FoundationExternalApiAuditDbContextFactory
    : IDesignTimeDbContextFactory<FoundationExternalApiAuditDbContext>
{
    public FoundationExternalApiAuditDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("FOUNDATION_EXTERNAL_API_AUDIT_DESIGN_TIME_CONNECTION")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=foundation_external_api_audit_design_time;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<FoundationExternalApiAuditDbContext>();
        options.UseSqlServer(connectionString, sql =>
        {
            sql.MigrationsAssembly(typeof(FoundationExternalApiAuditDbContext).Assembly.GetName().Name);
            sql.MigrationsHistoryTable(
                FoundationExternalApiAuditPersistence.MigrationsHistoryTableName,
                FoundationExternalApiAuditPersistence.SchemaName);
        });
        return new FoundationExternalApiAuditDbContext(options.Options);
    }
}
