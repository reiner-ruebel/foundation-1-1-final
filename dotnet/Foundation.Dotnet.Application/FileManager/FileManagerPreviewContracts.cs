namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// A small, host-selected set of byte-verified preview formats. The profile
/// does not name an application, browser route, renderer, or storage engine.
/// </summary>
public enum FileManagerPreviewFormat
{
    Png = 1,
    Jpeg = 2
}

public sealed record FileManagerPreviewProfile(
    string Key,
    long MaxBytes,
    IReadOnlyList<FileManagerPreviewFormat> Formats);

public sealed record FileManagerPreviewRequest(
    FileManagerSubject Subject,
    FileManagerLogicalResourceRequest File);

public enum FileManagerPreviewOutcome
{
    Success = 1,
    Unavailable = 2
}

/// <summary>
/// Contains only replay-safe, bounded bytes and a media type derived from
/// those bytes. It intentionally carries no artifact, storage, path, or
/// authorization information.
/// </summary>
public sealed record FileManagerPreviewContent(
    string FileName,
    string MediaType,
    byte[] Bytes);

public sealed record FileManagerPreviewResult(
    FileManagerPreviewOutcome Outcome,
    FileManagerPreviewContent? Content)
{
    public static FileManagerPreviewResult Unavailable() => new(FileManagerPreviewOutcome.Unavailable, null);
}
