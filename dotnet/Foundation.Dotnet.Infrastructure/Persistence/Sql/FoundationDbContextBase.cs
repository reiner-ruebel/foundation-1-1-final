using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Persistence.Sql;

public abstract class FoundationDbContextBase<TContext>(DbContextOptions options) : DbContext(options)
    where TContext : DbContext
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasAnnotation("Relational:Collation", "SQL_Latin1_General_CP1_CI_AS");

        ApplyContextConfigurations(modelBuilder);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        configurationBuilder.Properties<decimal>().HavePrecision(19, 8);
        configurationBuilder.Properties<string>().AreUnicode(true).HaveMaxLength(256);
        configurationBuilder.Properties<DateTime>().HaveColumnType("datetime2(0)");
    }

    protected virtual void ApplyContextConfigurations(ModelBuilder modelBuilder)
    {
        var assembly = typeof(TContext).Assembly;

        modelBuilder.ApplyConfigurationsFromAssembly(
            assembly,
            type => type.Namespace is not null &&
                    type.Namespace.StartsWith(GetConfigurationNamespacePrefix(), StringComparison.Ordinal));
    }

    protected abstract string GetConfigurationNamespacePrefix();
}
