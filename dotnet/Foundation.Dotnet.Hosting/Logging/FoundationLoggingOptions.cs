using System.ComponentModel.DataAnnotations;

namespace Foundation.Dotnet.Hosting.Logging;

internal sealed class FoundationLoggingOptions
{
    public const string SectionName = "Foundation:Logging";

    [Required]
    public string Path { get; set; } = "artifacts/logs";

    [Range(1, 3650)]
    public int RetainedFileCountLimit { get; set; } = 14;
}
