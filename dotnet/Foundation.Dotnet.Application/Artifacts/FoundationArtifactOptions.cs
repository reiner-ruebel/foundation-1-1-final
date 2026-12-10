namespace Foundation.Dotnet.Application.Artifacts;

public sealed class FoundationArtifactOptions
{
    public const string SectionName = "Foundation:Artifacts";

    public bool Enabled { get; set; } = true;

    public ArtifactStorageKind DefaultStorageKind { get; set; } = ArtifactStorageKind.Database;

    public string FileStorageRootPath { get; set; } = "artifacts";

    public int MaxDatabaseContentBytes { get; set; } = 1048576;

    public List<string> AllowedFileExtensions { get; set; } =
    [
        ".json",
        ".csv",
        ".txt",
        ".md",
        ".html",
        ".png",
        ".svg",
        ".pdf",
        ".xlsx",
        ".zip"
    ];

    public string DefaultRetentionCategory { get; set; } = "Operational";
}
