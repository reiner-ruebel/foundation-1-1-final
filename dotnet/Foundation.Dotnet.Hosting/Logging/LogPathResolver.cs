using Microsoft.Extensions.Hosting;

namespace Foundation.Dotnet.Hosting.Logging;

internal static class LogPathResolver
{
    public static string ResolveLogFilePath(
        IHostEnvironment environment,
        FoundationLoggingOptions options,
        string appName)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(appName);

        var configuredBasePath = string.IsNullOrWhiteSpace(options.Path)
            ? "artifacts/logs"
            : options.Path.Trim();

        var logsRoot = ResolveLogsRoot(environment.ContentRootPath, configuredBasePath);
        var appFolder = ToKebabCase(appName);

        var finalDirectory = Path.Combine(logsRoot, appFolder);
        Directory.CreateDirectory(finalDirectory);

        return Path.Combine(finalDirectory, "log-.cjson");
    }

    private static string ResolveLogsRoot(string contentRootPath, string configuredBasePath)
    {
        if (Path.IsPathRooted(configuredBasePath))
        {
            return configuredBasePath;
        }

        var solutionRoot = TryFindSolutionRoot(contentRootPath);
        var baseRoot = solutionRoot ?? contentRootPath;

        return Path.Combine(baseRoot, configuredBasePath);
    }

    private static string? TryFindSolutionRoot(string startPath)
    {
        if (string.IsNullOrWhiteSpace(startPath) || !Directory.Exists(startPath))
        {
            return null;
        }

        var current = new DirectoryInfo(startPath);

        while (current is not null)
        {
            var hasSolutionFile =
                current.EnumerateFiles("*.sln", SearchOption.TopDirectoryOnly).Any() ||
                current.EnumerateFiles("*.slnx", SearchOption.TopDirectoryOnly).Any();

            if (hasSolutionFile)
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        return null;
    }

    private static string ToKebabCase(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        var chars = new List<char>(value.Length + 8);

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];

            if (c is '.' or '_' or ' ')
            {
                if (chars.Count == 0 || chars[^1] != '-')
                {
                    chars.Add('-');
                }

                continue;
            }

            if (char.IsUpper(c))
            {
                var needsDash =
                    i > 0 &&
                    chars.Count > 0 &&
                    chars[^1] != '-' &&
                    (char.IsLower(value[i - 1]) || char.IsDigit(value[i - 1]));

                if (needsDash)
                {
                    chars.Add('-');
                }

                chars.Add(char.ToLowerInvariant(c));
                continue;
            }

            chars.Add(char.ToLowerInvariant(c));
        }

        return new string([.. chars]);
    }
}
