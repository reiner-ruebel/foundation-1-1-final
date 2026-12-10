using Foundation.Dotnet.Application.Audit;

namespace Foundation.Dotnet.Hosting.Audit;

public static class FoundationAuditPathMatcher
{
    public static bool ShouldAudit(string? path, FoundationAuditOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Enabled)
        {
            return false;
        }

        var normalized = string.IsNullOrWhiteSpace(path) ? "/" : path;

        if (MatchesAnyPrefix(normalized, options.ExcludedPaths))
        {
            return false;
        }

        if (options.IncludedPaths.Count > 0 && !MatchesAnyPrefix(normalized, options.IncludedPaths))
        {
            return false;
        }

        return true;
    }

    private static bool MatchesAnyPrefix(
        string path,
        IEnumerable<string> prefixes) =>
        prefixes
            .Where(prefix => !string.IsNullOrWhiteSpace(prefix))
            .Any(prefix => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}
