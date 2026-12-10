using Foundation.Dotnet.Application.FileManager;

namespace Foundation.Dotnet.Infrastructure.FileManager;

public sealed class FileManagerShareGrantEntity
{
    public Guid Id { get; set; }
    public string SourceRootKey { get; set; } = string.Empty;
    public string SourceSegmentsJson { get; set; } = "[]";
    public FileManagerShareSourceKind SourceKind { get; set; }
    public string GrantorSubjectKey { get; set; } = string.Empty;
    public string? GranteeSubjectKey { get; set; }
    public string SubmittedReference { get; set; } = string.Empty;
    public FileManagerShareAccessMode Mode { get; set; }
    public FileManagerShareState State { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public bool ReceiptConsentGranted { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<FileManagerShareEventEntity> Events { get; set; } = [];
}

public sealed class FileManagerShareEventEntity
{
    public Guid Id { get; set; }
    public Guid GrantId { get; set; }
    public FileManagerShareEventCode Code { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public string? ActorSubjectKey { get; set; }
    public FileManagerShareGrantEntity? Grant { get; set; }
}
