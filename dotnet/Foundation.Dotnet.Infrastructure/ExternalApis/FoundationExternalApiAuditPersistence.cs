using Foundation.Dotnet.Application.ExternalApis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

public static class FoundationExternalApiAuditPersistence
{
    public const string MigrationsHistoryTableName = "__FoundationExternalApiAuditMigrationsHistory";
    public const string SchemaName = "Foundation";

    public static IServiceCollection AddFoundationExternalApiAuditPersistence(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<FoundationExternalApiAuditDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(FoundationExternalApiAuditDbContext).Assembly.GetName().Name);
                sql.MigrationsHistoryTable(MigrationsHistoryTableName, SchemaName);
            }));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IExternalApiAuditAttemptStore, SqlExternalApiAuditAttemptStore>();
        services.AddScoped<IExternalApiAuditQueryService, SqlExternalApiAuditQueryService>();
        services.AddScoped<IExternalApiAuditDatabaseMigrator, ExternalApiAuditDatabaseMigrator>();
        return services;
    }

    public static IServiceCollection AddFoundationExternalApiAuditEvidenceDebt(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IExternalApiAuditEvidenceDebtStore, SqlExternalApiAuditEvidenceDebtStore>();
        return services;
    }
}

public interface IExternalApiAuditDatabaseMigrator
{
    Task MigrateAsync(CancellationToken cancellationToken = default);
}

internal sealed class ExternalApiAuditDatabaseMigrator(FoundationExternalApiAuditDbContext db)
    : IExternalApiAuditDatabaseMigrator
{
    public Task MigrateAsync(CancellationToken cancellationToken = default) =>
        db.Database.MigrateAsync(cancellationToken);
}
