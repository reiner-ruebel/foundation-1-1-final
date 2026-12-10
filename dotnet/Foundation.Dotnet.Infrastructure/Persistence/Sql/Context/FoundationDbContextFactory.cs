using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;

public sealed class FoundationDbContextFactory : IDesignTimeDbContextFactory<FoundationDbContext>
{
    public FoundationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FoundationDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("FOUNDATION_DESIGN_TIME_CONNECTION")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=foundation_design_time;Trusted_Connection=True;TrustServerCertificate=True";

        options.UseSqlServer(connectionString, sql =>
        {
            sql.MigrationsAssembly(typeof(FoundationDbContext).Assembly.GetName().Name);
            sql.MigrationsHistoryTable("__FoundationEfMigrationsHistory", "Foundation");
        });

        return new FoundationDbContext(options.Options);
    }
}
