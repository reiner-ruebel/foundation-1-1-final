namespace Foundation.Dotnet.Application.Artifacts;

public enum ArtifactType
{
    Json = 1,
    Table = 2,
    Csv = 3,
    Excel = 4,
    Markdown = 5,
    Html = 6,
    Png = 7,
    Svg = 8,
    Pdf = 9,
    Text = 10,
    Binary = 11,
    Log = 12,
    Report = 13,
    Other = 99
}

public enum ArtifactStorageKind
{
    Database = 1,
    FilePath = 2,
    ExternalUrl = 3,
    Opaque = 4
}

public enum ArtifactStatus
{
    Created = 1,
    Available = 2,
    Failed = 3,
    Deleted = 4,
    Expired = 5,
    Recycled = 6
}
