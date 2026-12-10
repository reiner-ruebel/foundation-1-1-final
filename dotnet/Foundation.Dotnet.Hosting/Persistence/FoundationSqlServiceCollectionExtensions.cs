using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Hosting.Persistence;

public static class FoundationSqlServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationSql(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationDatabaseOptions>()
            .BindConfiguration(FoundationDatabaseOptions.SectionName)
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ConnectionStringName),
                $"{FoundationDatabaseOptions.SectionName}:ConnectionStringName must not be empty.")
            .ValidateOnStart();

        if (services.Any(descriptor => descriptor.ServiceType == typeof(DbContextOptions<FoundationDbContext>)))
        {
            return services;
        }

        var databaseOptions = new FoundationDatabaseOptions();
        configuration.GetSection(FoundationDatabaseOptions.SectionName).Bind(databaseOptions);

        var connectionString = configuration.GetConnectionString(databaseOptions.ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Missing connection string 'ConnectionStrings:{databaseOptions.ConnectionStringName}'.");
        }

        services.AddDbContext<FoundationDbContext>(options =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(FoundationDbContext).Assembly.GetName().Name);
                sql.MigrationsHistoryTable("__FoundationEfMigrationsHistory", "Foundation");
            });
        });

        return services;
    }
}
