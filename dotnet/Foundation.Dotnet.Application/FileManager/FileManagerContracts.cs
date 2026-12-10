using System.Text.RegularExpressions;

namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Versioned, host-composed description of a generic file-management boundary.
/// It intentionally declares policy inputs only; it does not implement transfer,
/// storage, scanning, lifecycle, delivery, or user-interface behaviour.
/// </summary>
public sealed class FileManagerManifest
{
    public const string SupportedSchemaVersion = "v1";

    public string SchemaVersion { get; init; } = string.Empty;

    public string FeatureKey { get; init; } = string.Empty;

    public FileManagerCapability EnabledCapabilities { get; init; }

    public IReadOnlyList<FileManagerRootDescriptor> Roots { get; init; } = [];

    public IReadOnlyList<FileManagerLimitProfile> LimitProfiles { get; init; } = [];

    public IReadOnlyList<FileManagerArchiveProfile> ArchiveProfiles { get; init; } = [];

    public IReadOnlyList<FileManagerPreviewProfile> PreviewProfiles { get; init; } = [];

    public IReadOnlyList<FileManagerContentProfile> ContentProfiles { get; init; } = [];

    public IReadOnlyList<FileManagerRetentionProfile> RetentionProfiles { get; init; } = [];

    public IReadOnlyList<FileManagerEventProfile> EventProfiles { get; init; } = [];

    public FileManagerProviderKeys ProviderKeys { get; init; } = new();

    public FileManagerPresentationDefaults Presentation { get; init; } = new();
}

[Flags]
public enum FileManagerCapability
{
    None = 0,
    BrowseMetadata = 1 << 0,
    ReadDownload = 1 << 1,
    AcquireUpload = 1 << 2,
    CreateFolder = 1 << 3,
    Rename = 1 << 4,
    Copy = 1 << 5,
    Move = 1 << 6,
    Delete = 1 << 7,
    Restore = 1 << 8,
    Share = 1 << 9,
    Archive = 1 << 10,
    Preview = 1 << 11
}

public enum FileManagerRootKind
{
    Personal = 1,
    Organizational = 2,
    Shared = 3,
    Administrative = 4
}

public enum FileManagerOperation
{
    BrowseMetadata = 1,
    ReadDownload = 2,
    AcquireUpload = 3,
    CreateFolder = 4,
    Rename = 5,
    Copy = 6,
    Move = 7,
    Delete = 8,
    Restore = 9,
    Share = 10,
    Archive = 11,
    Preview = 12
}

public sealed record FileManagerRootDescriptor(
    string Key,
    FileManagerRootKind Kind,
    string LimitProfileKey,
    string ArchiveProfileKey,
    string ContentProfileKey,
    string RetentionProfileKey,
    string EventProfileKey,
    string PreviewProfileKey = "");

public sealed class FileManagerProviderKeys
{
    public string EffectiveRoots { get; init; } = string.Empty;

    public string Policy { get; init; } = string.Empty;

    public string ResourceResolver { get; init; } = string.Empty;

    public string Profiles { get; init; } = string.Empty;

    public string InternalShareSubjects { get; init; } = string.Empty;

    /// <summary>
    /// Selects the host-owned source classifier used only after a prospective
    /// creator has received an explicit Share grant.  It classifies an opaque
    /// logical resource as a file or folder; it never exposes a native path.
    /// </summary>
    public string ShareSources { get; init; } = string.Empty;

    /// <summary>
    /// Selects the host-owned opaque source resolver used by the generic
    /// share coordinator only after its source-free Share pre-admission.
    /// This maps a browser opaque identifier to a logical request; it never
    /// receives a path, recipient data, or a permission to bypass the exact
    /// Foundation Share authorization that follows.
    /// </summary>
    public string OpaqueShareSources { get; init; } = string.Empty;

    public string EventRecipients { get; init; } = string.Empty;

    /// <summary>
    /// Selects the one host-owned provider for synchronous logical-resource
    /// operations. The provider must be present at manifest composition; the
    /// Foundation operation gateway never supplies a permissive fallback.
    /// </summary>
    public string Operations { get; init; } = string.Empty;
}

/// <summary>
/// These values are declarative defaults. No preference store or Explorer is
/// created by this contract.
/// </summary>
public sealed class FileManagerPresentationDefaults
{
    public bool ConnectorLinesEnabled { get; init; } = true;

    public FileManagerStatePersistence CurrentFolder { get; init; } = FileManagerStatePersistence.User;

    public FileManagerStatePersistence View { get; init; } = FileManagerStatePersistence.Session;

    public FileManagerStatePersistence Panes { get; init; } = FileManagerStatePersistence.Session;

    public FileManagerStatePersistence Expansion { get; init; } = FileManagerStatePersistence.Session;

    public FileManagerStatePersistence SortFilter { get; init; } = FileManagerStatePersistence.Session;

    public FileManagerStatePersistence Selection { get; init; } = FileManagerStatePersistence.Session;

    public FileManagerFolderActivation FolderActivation { get; init; } = FileManagerFolderActivation.SingleClickWithEnterEquivalent;
}

public enum FileManagerStatePersistence
{
    Session = 1,
    User = 2
}

public enum FileManagerFolderActivation
{
    SingleClickWithEnterEquivalent = 1
}

public sealed record FileManagerLimitProfile(
    string Key,
    int MaxItemCount,
    long MaxAggregateBytes);

public sealed record FileManagerArchiveProfile(
    string Key,
    int MaxSourceItemCount,
    long MaxSourceAggregateBytes,
    TimeSpan ExpiresAfter)
{
    public int? MaxSelectionItemCount { get; init; }

    /// <summary>
    /// Maximum number of distinct top-level items a caller may select. Hosts
    /// that do not declare it retain the original source-count behavior.
    /// Expanded files and directories remain bounded independently by
    /// <see cref="MaxSourceItemCount"/>.
    /// </summary>
    public int EffectiveMaxSelectionItemCount => MaxSelectionItemCount ?? MaxSourceItemCount;
}

public enum FileManagerContentAvailability
{
    StagedAfterConfiguredChecks = 1
}

public enum FileManagerXlsxEvidence
{
    ZipContainerAndSignature = 1
}

public enum FileManagerScannerUnavailableHandling
{
    DuplicateSuppressedSafeEvidence = 1
}

public sealed record FileManagerContentProfile(
    string Key,
    FileManagerContentAvailability Availability,
    FileManagerXlsxEvidence XlsxEvidence,
    FileManagerScannerUnavailableHandling ScannerUnavailableHandling);

public sealed record FileManagerRetentionProfile(
    string Key,
    IReadOnlyList<FileManagerOperation> FutureUndoableOperations,
    TimeSpan? UndoDuration,
    TimeSpan? AutomaticPurgeAfter);

public enum FileManagerEventEvidenceField
{
    Uploader = 1,
    RecipientOrDistributionReference = 2,
    OccurredAt = 3,
    CoreTypeAndSize = 4
}

public sealed record FileManagerEventProfile(
    string Key,
    IReadOnlyList<FileManagerEventEvidenceField> EvidenceFields,
    string ContentKey,
    int ContentVersion,
    bool AtLeastOnce,
    bool DuplicateTolerant);

public sealed record FileManagerSubject(string Key);

/// <summary>
/// The descriptor key selects the declared root kind and profiles. The root key
/// is an opaque assigned instance key and never a native storage location.
/// </summary>
public sealed record FileManagerEffectiveRoot(
    string DescriptorKey,
    string RootKey,
    FileManagerRootKind Kind);

public sealed record FileManagerLogicalResourceRequest(
    string RootKey,
    IReadOnlyList<string> Segments);

public sealed record FileManagerLogicalResourceReference(
    string RootKey,
    IReadOnlyList<string> Segments)
{
    public static bool TryNormalize(
        FileManagerLogicalResourceRequest? request,
        out FileManagerLogicalResourceReference? reference)
    {
        reference = null;
        if (request is null || !FileManagerIdentifier.IsValid(request.RootKey) || request.Segments is null)
        {
            return false;
        }

        var normalized = new List<string>(request.Segments.Count);
        foreach (var segment in request.Segments)
        {
            if (!FileManagerLogicalSegment.IsValid(segment))
            {
                return false;
            }

            normalized.Add(segment);
        }

        reference = new FileManagerLogicalResourceReference(request.RootKey, normalized);
        return true;
    }

    public FileManagerLogicalResourceReference Parent()
    {
        if (Segments.Count == 0)
        {
            return this;
        }

        return new FileManagerLogicalResourceReference(RootKey, Segments.Take(Segments.Count - 1).ToArray());
    }
}

public sealed record FileManagerAuthorizationRequest(
    FileManagerSubject Subject,
    FileManagerLogicalResourceRequest Resource,
    FileManagerOperation Operation);

public sealed record FileManagerPolicyRequest(
    FileManagerSubject Subject,
    FileManagerEffectiveRoot EffectiveRoot,
    FileManagerLogicalResourceReference Scope,
    FileManagerOperation Operation);

public sealed record FileManagerPolicyDecision(
    FileManagerLogicalResourceReference Scope,
    bool IsAllowed,
    bool IsInheritable);

public sealed record FileManagerAuthorizationGrant(
    FileManagerSubject Subject,
    FileManagerEffectiveRoot EffectiveRoot,
    FileManagerLogicalResourceReference Resource,
    FileManagerOperation Operation,
    FileManagerRootDescriptor RootDescriptor);

public enum FileManagerDenialCode
{
    None = 0,
    InvalidRequest = 1,
    UnknownOperation = 2,
    CapabilityDisabled = 3,
    RootNotAssigned = 4,
    MissingProfile = 5,
    MissingPolicy = 6,
    ExplicitDeny = 7,
    NoExplicitAllow = 8,
    ProviderMismatch = 9,
    ResourceMismatch = 10
}

public sealed record FileManagerAuthorizationResult(
    FileManagerAuthorizationGrant? Grant,
    FileManagerDenialCode DenialCode)
{
    public bool IsAllowed => Grant is not null;

    public static FileManagerAuthorizationResult Deny(FileManagerDenialCode code) => new(null, code);
}

public sealed record FileManagerResolvedResource(
    string RootKey,
    string ResourceKey,
    string OpaqueLocationKey);

public sealed record FileManagerAuthorizedResourceResult(
    FileManagerAuthorizationResult Authorization,
    FileManagerResolvedResource? Resource)
{
    public bool IsAllowed => Authorization.IsAllowed && Resource is not null;
}

public sealed record FileManagerProfileLookupRequest(
    FileManagerRootDescriptor Root,
    FileManagerOperation Operation);

public sealed record FileManagerProfileLookupResult(string ProfileKey);

/// <summary>
/// Result of a single exact internal-recipient reference resolution.  Hosts
/// must never implement this as a directory/list/search operation.  A null
/// subject deliberately has the same creator-facing outcome as a resolved
/// target; Foundation retains no permissive fallback.
/// </summary>
public sealed record FileManagerInternalShareSubjectResolution(string? SubjectKey);

/// <summary>Legacy non-enumerating subject shape retained only for manifest
/// compatibility. New sharing flows call <see cref="IFileManagerInternalShareSubjectProvider.ResolveExactAsync"/>.</summary>
public sealed record FileManagerInternalShareSubject(string SubjectKey);

public sealed record FileManagerInternalShareSubjectLookup(
    FileManagerSubject Grantor,
    string SubmittedReference);

public enum FileManagerShareSourceKind
{
    File = 1,
    Folder = 2
}

public sealed record FileManagerShareSource(FileManagerShareSourceKind Kind);

public sealed record FileManagerOpaqueShareSourceLookup(
    FileManagerSubject Grantor,
    string OpaqueSourceId);

public sealed record FileManagerEventRecipient(string RecipientReference);

/// <summary>
/// Bounded policy input for one post-lifecycle File Manager event. It carries
/// neither a logical resource, host association, nor delivery address.
/// </summary>
public sealed record FileManagerLifecycleEventRecipientRequest(
    FileManagerSubject Subject,
    string EventProfileKey,
    FileManagerLifecycleIntent Intent);

/// <summary>
/// Bounded policy input for one successful upload. It carries only the
/// Foundation-authorized grant and accepted server-owned batch summary; a
/// recipient provider must still resolve current host policy itself.
/// </summary>
public sealed record FileManagerUploadCompletedEventRecipientRequest(
    FileManagerUploadCompletedEvent Upload,
    string EventProfileKey);

public interface IFileManagerManifestProvider
{
    FileManagerManifest GetManifest();
}

public interface IFileManagerEffectiveRootProvider
{
    string ProviderKey { get; }

    Task<IReadOnlyList<FileManagerEffectiveRoot>> GetEffectiveRootsAsync(
        FileManagerSubject subject,
        CancellationToken cancellationToken = default);
}

public interface IFileManagerPolicyProvider
{
    string ProviderKey { get; }

    Task<FileManagerPolicyDecision?> GetPolicyAsync(
        FileManagerPolicyRequest request,
        CancellationToken cancellationToken = default);
}

public interface IFileManagerResourceResolver
{
    string ProviderKey { get; }

    Task<FileManagerResolvedResource?> ResolveAsync(
        FileManagerAuthorizationGrant grant,
        CancellationToken cancellationToken = default);
}

public interface IFileManagerProfileProvider
{
    string ProviderKey { get; }

    Task<FileManagerProfileLookupResult?> GetProfileAsync(
        FileManagerProfileLookupRequest request,
        CancellationToken cancellationToken = default);
}

public interface IFileManagerInternalShareSubjectProvider
{
    string ProviderKey { get; }

    Task<IReadOnlyList<FileManagerInternalShareSubject>> GetSubjectsAsync(
        FileManagerSubject subject,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves one already-known username/email input behind the host
    /// boundary.  It must not enumerate, suggest, or return a profile.
    /// </summary>
    Task<FileManagerInternalShareSubjectResolution> ResolveExactAsync(
        FileManagerInternalShareSubjectLookup request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new FileManagerInternalShareSubjectResolution(null));
}

public interface IFileManagerShareSourceProvider
{
    string ProviderKey { get; }

    Task<FileManagerShareSource?> GetSourceAsync(
        FileManagerAuthorizationGrant shareGrant,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Maps one browser opaque source identifier only inside Foundation's
/// authorization-first share flow. It is not a browse, directory or source
/// metadata endpoint and must return no value for malformed/unavailable IDs.
/// </summary>
public interface IFileManagerOpaqueShareSourceProvider
{
    string ProviderKey { get; }

    Task<FileManagerLogicalResourceRequest?> ResolveAsync(
        FileManagerOpaqueShareSourceLookup request,
        CancellationToken cancellationToken = default);
}

public interface IFileManagerEventRecipientProvider
{
    string ProviderKey { get; }

    /// <summary>
    /// Resolves only opaque recipient references for the selected generic
    /// event profile. Hosts that have not yet specialized their empty policy
    /// can retain the subject-only implementation below.
    /// </summary>
    Task<IReadOnlyList<FileManagerEventRecipient>> GetRecipientsAsync(
        FileManagerLifecycleEventRecipientRequest request,
        CancellationToken cancellationToken = default) =>
        GetRecipientsAsync(request.Subject, cancellationToken);

    Task<IReadOnlyList<FileManagerEventRecipient>> GetRecipientsAsync(
        FileManagerUploadCompletedEventRecipientRequest request,
        CancellationToken cancellationToken = default) =>
        GetRecipientsAsync(request.Upload.FolderGrant.Subject, cancellationToken);

    Task<IReadOnlyList<FileManagerEventRecipient>> GetRecipientsAsync(
        FileManagerSubject subject,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Executes a terminal synchronous File Manager operation after Foundation has
/// validated every logical reference and established every required grant.
/// Implementations receive no native path, storage object, host role, or
/// client-computed location.
/// </summary>
public interface IFileManagerOperationProvider
{
    string ProviderKey { get; }

    Task<FileManagerOperationProviderResult> ExecuteAsync(
        FileManagerOperationProviderRequest request,
        CancellationToken cancellationToken = default);
}

public interface IFileManagerManifestRegistry
{
    FileManagerManifest Manifest { get; }

    FileManagerRootDescriptor GetRootDescriptor(string key);

    IFileManagerEffectiveRootProvider EffectiveRoots { get; }

    IFileManagerPolicyProvider Policy { get; }

    IFileManagerResourceResolver ResourceResolver { get; }

    IFileManagerProfileProvider Profiles { get; }

    IFileManagerInternalShareSubjectProvider InternalShareSubjects { get; }

    IFileManagerShareSourceProvider ShareSources { get; }

    IFileManagerOpaqueShareSourceProvider OpaqueShareSources => MissingFileManagerOpaqueShareSourceProvider.Instance;

    IFileManagerEventRecipientProvider EventRecipients { get; }

    IFileManagerOperationProvider Operations { get; }
}

public sealed class MissingFileManagerOpaqueShareSourceProvider : IFileManagerOpaqueShareSourceProvider
{
    public static readonly MissingFileManagerOpaqueShareSourceProvider Instance = new();
    private MissingFileManagerOpaqueShareSourceProvider() { }
    public string ProviderKey => string.Empty;
    public Task<FileManagerLogicalResourceRequest?> ResolveAsync(FileManagerOpaqueShareSourceLookup request, CancellationToken cancellationToken = default) =>
        Task.FromResult<FileManagerLogicalResourceRequest?>(null);
}

public static class FileManagerIdentifier
{
    private static readonly Regex Pattern = new("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool IsValid(string? value) => value is not null && Pattern.IsMatch(value);
}

public static class FileManagerLogicalSegment
{
    public static bool IsValid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 128 || value is "." or "..")
        {
            return false;
        }

        if (value.StartsWith('/') || value.StartsWith('\\') ||
            value.Contains('/') || value.Contains('\\') || value.Contains(':') || value.Contains('%'))
        {
            return false;
        }

        return value.All(character => !char.IsControl(character));
    }
}
