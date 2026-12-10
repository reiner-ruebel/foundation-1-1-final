using Foundation.Dotnet.Application.Delivery;
using Microsoft.Extensions.Hosting;

namespace Foundation.Dotnet.Infrastructure.Delivery;

internal static class FoundationFileDeliveryGuards
{
    private static readonly string[] DefaultAllowedEnvironments = ["Development", "Test"];

    public static void EnsureEnvironmentAllowsFileDelivery(
        FoundationDeliveryOptions options,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);

        if (environment.IsProduction())
        {
            throw new InvalidOperationException(
                "Foundation file delivery is not available in Production.");
        }

        var allowedEnvironmentNames = options.FileDeliveryAllowedEnvironments?
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .ToArray();

        if (allowedEnvironmentNames is null || allowedEnvironmentNames.Length == 0)
        {
            allowedEnvironmentNames = DefaultAllowedEnvironments;
        }

        if (allowedEnvironmentNames.Any(name =>
            environment.EnvironmentName.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        throw new InvalidOperationException(
            $"Foundation file delivery is not available in the {environment.EnvironmentName} environment.");
    }

    public static string ResolveOutboxPath(
        string configuredPath,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            throw new InvalidOperationException("Foundation:Delivery:FileOutboxPath must be configured.");
        }

        var path = configuredPath.Trim();
        return Path.IsPathRooted(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(path, environment.ContentRootPath);
    }

    public static void EnsureOutboxIsOutsideWebRoot(string outboxPath)
    {
        var directory = new DirectoryInfo(outboxPath);
        while (directory is not null)
        {
            if (directory.Name.Equals("wwwroot", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Foundation file delivery outbox must not be inside wwwroot.");
            }

            directory = directory.Parent;
        }
    }
}
