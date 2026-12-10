using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Application-owned declared-content and scanner-fallback decisions. Limits
/// deliberately remain manifest-derived inside the coordinator.
/// </summary>
public sealed record FileManagerContentPolicy(
    IReadOnlyList<string> AllowedExtensions,
    IReadOnlyList<string> AllowedContentTypes,
    bool AllowUnavailableScanner,
    bool AllowFaultedScanner);

public sealed record FileManagerContentPolicyRequest(
    FileManagerAuthorizationGrant FolderGrant,
    FileManagerContentProfile ContentProfile);

public interface IFileManagerContentPolicyProvider
{
    Task<FileManagerContentPolicy?> GetPolicyAsync(
        FileManagerContentPolicyRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Supplies the existing generic artifact storage threshold. A content host
/// cannot replace storage behaviour or select a local transfer engine.
/// </summary>
public interface IFileManagerContentStoragePolicy
{
    long DatabaseStorageMaxBytes { get; }
}

public sealed record FileManagerContentInput(
    string FileName,
    string? DeclaredContentType,
    long? DeclaredLength,
    Stream Content);

public sealed record FileManagerContentAcquisitionRequest(
    FileManagerSubject Subject,
    FileManagerLogicalResourceRequest Folder,
    IReadOnlyList<FileManagerContentInput> Items);

/// <summary>
/// A pre-receive request that intentionally contains no content or
/// client-selected transfer limits. It exists only for a source host to set
/// its bounded receive limits after the logical folder is authorized.
/// </summary>
public sealed record FileManagerContentAcquisitionAdmissionRequest(
    FileManagerSubject Subject,
    FileManagerLogicalResourceRequest Folder);

/// <summary>
/// A host-supplied acquisition grant that Foundation has just evaluated in a
/// separate authorized context. This permits generic staged acquisition to be
/// reused for a consented internal share without treating the host's ordinary
/// root policy as authoritative for that share.
/// </summary>
public sealed record FileManagerAuthorizedContentAcquisitionAdmissionRequest(
    FileManagerAuthorizationGrant FolderGrant);

/// <summary>
/// The manifest-derived receive limits for one authorized acquisition. This
/// is not an acquisition grant and must not be reused to skip later
/// authorization or staged-content enforcement.
/// </summary>
public sealed record FileManagerContentReceiveProfile(
    int MaxItemCount,
    long MaxAggregateBytes);

public enum FileManagerContentAcquisitionAdmissionOutcome
{
    Allowed = 1,
    Forbidden = 2,
    Unavailable = 3
}

public sealed record FileManagerContentAcquisitionAdmissionResult(
    FileManagerContentAcquisitionAdmissionOutcome Outcome,
    FileManagerContentReceiveProfile? ReceiveProfile);

public sealed record FileManagerContentArtifact(
    Guid ArtifactId,
    string FileName,
    string? DeclaredContentType);

public sealed record FileManagerContentBindingRequest(
    FileManagerAuthorizationGrant FolderGrant,
    IReadOnlyList<FileManagerContentArtifact> Artifacts);

public sealed record FileManagerContentBindingResult(
    bool Succeeded,
    IReadOnlyList<FileManagerLogicalResourceReference> Resources)
{
    public static FileManagerContentBindingResult Failed() => new(false, []);
}

/// <summary>
/// Holds only an artifact identifier and a host-owned opaque association used
/// by the artifact authorizer. It never carries storage information.
/// </summary>
public sealed record FileManagerContentReference(
    Guid ArtifactId,
    ArtifactPickupAuthorizationContext PickupAuthorization);

public interface IFileManagerContentBindingProvider
{
    Task<FileManagerContentBindingResult> BindAsync(
        FileManagerContentBindingRequest request,
        CancellationToken cancellationToken = default);

    Task<FileManagerContentReference?> ResolveAsync(
        FileManagerAuthorizationGrant fileGrant,
        CancellationToken cancellationToken = default);
}

public enum FileManagerContentAcquisitionOutcome
{
    Success = 1,
    Forbidden = 2,
    Rejected = 3,
    Failed = 4
}

/// <summary>
/// The evidence code is deliberately bounded and present at most once for a
/// successful batch. Hosts should not render it as a repeated user warning.
/// </summary>
public sealed record FileManagerContentAcquisitionResult(
    FileManagerContentAcquisitionOutcome Outcome,
    int BoundItemCount,
    string? SafeEvidenceCode = null,
    Guid? UploadCompletedEventId = null,
    FileManagerUploadCompletedEventPolicyResult? UploadCompletedEventPolicy = null);

/// <summary>
/// Server-owned, post-terminal evidence for one accepted File Manager upload
/// batch. It is not a browser request or response and never carries a native
/// path, storage location, recipient address, or browser-selected batch ID.
/// </summary>
public sealed record FileManagerUploadCompletedEvent(
    Guid EventId,
    FileManagerAuthorizationGrant FolderGrant,
    int AcceptedItemCount,
    IReadOnlyList<FileManagerUploadCompletedItem> AcceptedItems);

/// <summary>
/// Bounded item metadata produced after artifact acquisition and exact host
/// binding. The leaf name is an accepted artifact value, never a path.
/// </summary>
public sealed record FileManagerUploadCompletedItem(
    Guid ArtifactId,
    string LeafName,
    string? ContentType,
    long? ContentLength);

public enum FileManagerUploadCompletedEventPolicyOutcome
{
    NoRecipients = 1,
    NoDelivery = 2
}

/// <summary>
/// The first upload event ticket stops at policy admission. Inbox and email
/// channels are deliberately composed by later tickets.
/// </summary>
public sealed record FileManagerUploadCompletedEventPolicyResult(
    FileManagerUploadCompletedEventPolicyOutcome Outcome);

public interface IFileManagerUploadCompletedEventPolicyCoordinator
{
    Task<FileManagerUploadCompletedEventPolicyResult> EvaluateAsync(
        FileManagerUploadCompletedEvent upload,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Host composition seam for an authenticated inbox. The generic Foundation
/// coordinator supplies only a validated event and opaque recipient references;
/// hosts must not turn this into a mail or browser-response path.
/// </summary>
public interface IFileManagerUploadCompletedInboxPublisher
{
    Task PublishAsync(
        FileManagerUploadCompletedEvent upload,
        IReadOnlyList<FileManagerEventRecipient> recipients,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Continues staged acquisition from a current Foundation authorization grant.
/// The coordinator still validates the declared batch, content policy,
/// artifact acquisition result, and exact host binding before it succeeds.
/// </summary>
public sealed record FileManagerAuthorizedContentAcquisitionRequest(
    FileManagerAuthorizationGrant FolderGrant,
    IReadOnlyList<FileManagerContentInput> Items);

public sealed record FileManagerContentPickupRequest(
    FileManagerSubject Subject,
    FileManagerLogicalResourceRequest File);

/// <summary>
/// A host-owned authorization grant that has already been freshly evaluated by
/// a Foundation authorization coordinator.  This is intentionally separate
/// from the ordinary logical-file request so another Foundation-owned access
/// context (for example a consented internal share) can reuse the exact
/// catalog-to-artifact pickup seam without pretending that it is the host's
/// ordinary root policy.
/// </summary>
public sealed record FileManagerAuthorizedContentPickupRequest(
    FileManagerAuthorizationGrant FileGrant,
    ArtifactPickupAuthorizationContext? PickupAuthorization = null);

public enum FileManagerContentPickupOutcome
{
    Success = 1,
    Forbidden = 2,
    Unavailable = 3
}

public sealed record FileManagerContentPickupResult(
    FileManagerContentPickupOutcome Outcome,
    ArtifactStreamResult? Stream);
