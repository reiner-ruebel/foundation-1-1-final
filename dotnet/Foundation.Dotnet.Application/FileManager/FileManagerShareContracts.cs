namespace Foundation.Dotnet.Application.FileManager;

/// <summary>Generic authenticated File Manager sharing.  There are no links,
/// bearer tokens, delivery channels, paths, or host-role concepts here.</summary>
public enum FileManagerShareAccessMode
{
    ReadOnly = 1,
    Full = 2
}

public enum FileManagerShareState
{
    Open = 1,
    Confirmed = 2,
    Declined = 3,
    Parked = 4,
    Revoked = 5,
    Expired = 6
}

public enum FileManagerShareEventCode
{
    Requested = 1,
    ResolutionAttempted = 2,
    Accepted = 3,
    Declined = 4,
    ReceiptConsentRecorded = 5,
    Parked = 6,
    Reopened = 7,
    Revoked = 8,
    Expired = 9,
    SharedAccessDenied = 10,
    SharedContentUsed = 11
}

public sealed record FileManagerShareGrant(
    Guid Id,
    FileManagerLogicalResourceReference Source,
    FileManagerShareSourceKind SourceKind,
    string GrantorSubjectKey,
    string? GranteeSubjectKey,
    string SubmittedReference,
    FileManagerShareAccessMode Mode,
    FileManagerShareState State,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    bool ReceiptConsentGranted,
    DateTimeOffset UpdatedAtUtc);

public sealed record FileManagerShareEvent(
    Guid Id,
    Guid GrantId,
    FileManagerShareEventCode Code,
    DateTimeOffset OccurredAtUtc,
    string? ActorSubjectKey = null);

public sealed record FileManagerShareCreateRequest(
    FileManagerSubject Grantor,
    FileManagerLogicalResourceRequest Source,
    string SubmittedRecipientReference,
    FileManagerShareAccessMode Mode);

public sealed record FileManagerOpaqueShareCreateRequest(
    FileManagerSubject Grantor,
    string OpaqueSourceId,
    string SubmittedRecipientReference,
    FileManagerShareAccessMode Mode);

/// <summary>
/// A fresh Foundation decision that an already-presented opaque selection is
/// shareable at this moment. It is intentionally not persisted or returned to
/// a browser, and callers must still reauthorize immediately before any
/// source classification or durable mutation.
/// </summary>
public sealed record FileManagerShareSourceAdmission(FileManagerLogicalResourceReference Source);

public sealed record FileManagerShareTransitionRequest(
    FileManagerSubject Subject,
    Guid GrantId,
    bool? ReceiptConsent = null);

public enum FileManagerShareSubmissionOutcome
{
    Submitted = 1,
    Rejected = 2,
    Forbidden = 3,
    Failed = 4
}

/// <summary>
/// A successful submission deliberately returns no grant/recipient identifier:
/// valid and unresolved exact inputs have the same bounded browser outcome.
/// </summary>
public sealed record FileManagerShareSubmissionResult(FileManagerShareSubmissionOutcome Outcome)
{
    public static FileManagerShareSubmissionResult Submitted() => new(FileManagerShareSubmissionOutcome.Submitted);
    public static FileManagerShareSubmissionResult Rejected() => new(FileManagerShareSubmissionOutcome.Rejected);
    public static FileManagerShareSubmissionResult Forbidden() => new(FileManagerShareSubmissionOutcome.Forbidden);
    public static FileManagerShareSubmissionResult Failed() => new(FileManagerShareSubmissionOutcome.Failed);
}

/// <summary>
/// A post-persistence, recipient-safe observation of one resolved open share.
/// It deliberately omits the submitted reference, grantor, source, access
/// mode, and every browser or storage detail.
/// </summary>
public sealed record FileManagerPendingShareNotificationCandidate(
    string ResolvedRecipientSubjectKey,
    Guid GrantId,
    DateTimeOffset ExpiresAtUtc);

/// <summary>
/// Optional host composition seam for an auxiliary pending-share notice. A
/// failure must not change or compensate the already persisted share grant.
/// </summary>
public interface IFileManagerPendingShareNotificationPublisher
{
    Task PublishAsync(
        FileManagerPendingShareNotificationCandidate candidate,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// A post-persistence, privacy-safe observation that one recipient accepted a
/// share and consented to a receipt for the original grantor. It omits the
/// recipient, source, access mode, and every browser or storage detail.
/// </summary>
public sealed record FileManagerAcceptedShareNotificationCandidate(
    string OriginalGrantorSubjectKey,
    Guid GrantId,
    DateTimeOffset ExpiresAtUtc);

/// <summary>
/// Optional host composition seam for an auxiliary acceptance receipt. A
/// failure must not change or compensate the committed share transition.
/// </summary>
public interface IFileManagerAcceptedShareNotificationPublisher
{
    Task PublishAsync(
        FileManagerAcceptedShareNotificationCandidate candidate,
        CancellationToken cancellationToken = default);
}

public sealed record FileManagerShareTransitionResult(
    bool IsAllowed,
    FileManagerShareState? State);

public sealed record FileManagerShareAccessRequest(
    FileManagerSubject Subject,
    Guid GrantId,
    IReadOnlyList<string> RelativeSegments,
    FileManagerOperation Operation);

public sealed record FileManagerShareAccessResult(
    bool IsAllowed,
    FileManagerLogicalResourceReference? Source = null,
    FileManagerShareSourceKind? SourceKind = null,
    FileManagerShareState? State = null,
    string? GrantorSubjectKey = null,
    FileManagerShareAccessMode? Mode = null);

public sealed record FileManagerShareCreatorPresentation(
    Guid Id,
    string SubmittedReference,
    FileManagerShareSourceKind SourceKind,
    FileManagerLogicalResourceReference Source,
    FileManagerShareAccessMode Mode,
    FileManagerShareState State,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string? ReceiptSubjectKey);

/// <summary>
/// Trusted host projection for a recipient's own grants. The logical source is
/// retained only so the host can resolve a current leaf display name; browser
/// responses must not expose the source reference, its segments, or its path.
/// </summary>
public sealed record FileManagerShareRecipientPresentation(
    Guid Id,
    FileManagerShareSourceKind SourceKind,
    FileManagerLogicalResourceReference Source,
    FileManagerShareAccessMode Mode,
    FileManagerShareState State,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string GrantorSubjectKey);

/// <summary>
/// Read-only participant projection used to advance presentation-only history
/// clearance. An effective expiry is represented at its actual expiry instant
/// without persisting a grant transition or event.
/// </summary>
public sealed record FileManagerShareHistoryCandidate(
    Guid Id,
    FileManagerShareState State,
    DateTimeOffset ChangedAtUtc);

public sealed record FileManagerShareOperatorEventPresentation(
    Guid GrantId,
    FileManagerShareEventCode Code,
    DateTimeOffset OccurredAtUtc,
    string? ActorSubjectKey);

/// <summary>Durable authority for grants and bounded events.  Event records
/// intentionally contain neither raw recipient input nor source/path/storage
/// data; input stays on the grant for the creator-only presentation.</summary>
public interface IFileManagerShareStore
{
    Task AddAsync(FileManagerShareGrant grant, IReadOnlyList<FileManagerShareEvent> events, CancellationToken cancellationToken = default);
    Task<FileManagerShareGrant?> FindAsync(Guid id, CancellationToken cancellationToken = default);
    Task UpdateAsync(FileManagerShareGrant grant, IReadOnlyList<FileManagerShareEvent> events, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FileManagerShareGrant>> ListForCreatorAsync(string creatorSubjectKey, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FileManagerShareGrant>> ListForCreatorAsync(string creatorSubjectKey, FileManagerLogicalResourceReference source, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FileManagerShareGrant>> ListForRecipientAsync(string recipientSubjectKey, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FileManagerShareEvent>> ListEventsAsync(int take, CancellationToken cancellationToken = default);
}

public interface IFileManagerShareOperatorAuthorizer
{
    Task<bool> CanReadEventsAsync(FileManagerSubject subject, CancellationToken cancellationToken = default);
}
