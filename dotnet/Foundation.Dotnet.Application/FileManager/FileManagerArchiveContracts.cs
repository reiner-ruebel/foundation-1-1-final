using System.Collections.Concurrent;
using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// A host-owned, logical source set for one already-authorized folder archive.
/// It contains neither native paths nor byte streams. Foundation derives every
/// ZIP entry name from the validated logical resources and opens content only
/// through its existing per-file authorization and pickup path.
/// </summary>
public sealed record FileManagerArchiveSourceSet(
    string ArchiveFileName,
    IReadOnlyList<FileManagerLogicalResourceRequest> Sources,
    IReadOnlyList<FileManagerLogicalResourceRequest>? Directories = null);

/// <summary>
/// One non-authoritative logical selection that Foundation resolved from a
/// short-lived, subject-bound presentation association. A host may expand it
/// only after Foundation has authorized Archive for the exact containing
/// folder.
/// </summary>
public sealed record FileManagerArchiveSelection(
    FileManagerLogicalResourceReference Resource,
    FileManagerBrowseItemKind Kind);

/// <summary>
/// The maximum number of expanded files and directories a host may return.
/// Providers should stop at this limit plus one so Foundation can reject an
/// oversized archive without traversing or materializing an unbounded tree.
/// </summary>
public sealed record FileManagerArchiveSourceQuery(int MaxSourceItemCount);

public interface IFileManagerArchiveSourceProvider
{
    Task<FileManagerArchiveSourceSet?> GetSourcesAsync(
        FileManagerAuthorizationGrant folderGrant,
        CancellationToken cancellationToken = default);

    Task<FileManagerArchiveSourceSet?> GetSourcesAsync(
        FileManagerAuthorizationGrant folderGrant,
        FileManagerArchiveSourceQuery query,
        CancellationToken cancellationToken = default) =>
        GetSourcesAsync(folderGrant, cancellationToken);

    Task<FileManagerArchiveSourceSet?> GetSelectionSourcesAsync(
        FileManagerAuthorizationGrant folderGrant,
        IReadOnlyList<FileManagerArchiveSelection> selections,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<FileManagerArchiveSourceSet?>(null);

    Task<FileManagerArchiveSourceSet?> GetSelectionSourcesAsync(
        FileManagerAuthorizationGrant folderGrant,
        IReadOnlyList<FileManagerArchiveSelection> selections,
        FileManagerArchiveSourceQuery query,
        CancellationToken cancellationToken = default) =>
        GetSelectionSourcesAsync(folderGrant, selections, cancellationToken);
}

public sealed record FileManagerArchiveRequest(
    FileManagerSubject Subject,
    FileManagerLogicalResourceRequest Folder);

/// <summary>
/// An opaque, already-presented folder identifier. It is not a grant and is
/// resolved only from the short-lived Foundation selection association after a
/// source-free Archive admission succeeds.
/// </summary>
public sealed record FileManagerOpaqueArchiveRequest(
    FileManagerSubject Subject,
    string OpaqueFolderId);

/// <summary>
/// Opaque identifiers already presented in one ordinary File Manager folder.
/// They are neither paths nor grants. Foundation resolves them from its
/// short-lived subject association and reauthorizes every generated ZIP entry.
/// </summary>
public sealed record FileManagerOpaqueArchiveSelectionRequest(
    FileManagerSubject Subject,
    string OpaqueFolderId,
    IReadOnlyList<string> OpaqueSourceIds);

public enum FileManagerArchiveOutcome
{
    Success = 1,
    Rejected = 2,
    Forbidden = 3,
    Failed = 4
}

/// <summary>
/// Browser-facing success contains only an opaque, subject-bound pickup handle.
/// It is never an artifact ID, path, storage key, bearer URL, or catalog item.
/// </summary>
public sealed record FileManagerArchiveResult(
    FileManagerArchiveOutcome Outcome,
    string? PickupHandle = null)
{
    public static FileManagerArchiveResult Success(string pickupHandle) => new(FileManagerArchiveOutcome.Success, pickupHandle);
    public static FileManagerArchiveResult Rejected() => new(FileManagerArchiveOutcome.Rejected);
    public static FileManagerArchiveResult Forbidden() => new(FileManagerArchiveOutcome.Forbidden);
    public static FileManagerArchiveResult Failed() => new(FileManagerArchiveOutcome.Failed);
}

public enum FileManagerArchivePickupOutcome
{
    Success = 1,
    Forbidden = 2,
    Unavailable = 3
}

public sealed record FileManagerArchivePickupResult(
    FileManagerArchivePickupOutcome Outcome,
    ArtifactStreamResult? Stream = null);

/// <summary>
/// An in-memory, requestor-bound association for one completed temporary
/// archive. It deliberately is not durable and therefore fails closed after a
/// process restart; the artifact itself remains unreadable without this record.
/// </summary>
public sealed record FileManagerArchivePickup(
    string Handle,
    FileManagerSubject Subject,
    FileManagerLogicalResourceReference Folder,
    Guid ArtifactId,
    DateTimeOffset ExpiresAtUtc);

public interface IFileManagerArchivePickupRegistry
{
    FileManagerArchivePickup? Issue(
        FileManagerAuthorizationGrant folderGrant,
        Guid artifactId,
        DateTimeOffset expiresAtUtc);

    FileManagerArchivePickup? Resolve(FileManagerSubject subject, string handle);

    bool CanOpen(FileManagerSubject subject, string handle, Guid artifactId);
}

public sealed class FileManagerArchivePickupRegistry(TimeProvider? clock = null) : IFileManagerArchivePickupRegistry
{
    private const string HandlePrefix = "fmz-";
    private readonly ConcurrentDictionary<string, FileManagerArchivePickup> _pickups = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public FileManagerArchivePickup? Issue(
        FileManagerAuthorizationGrant folderGrant,
        Guid artifactId,
        DateTimeOffset expiresAtUtc)
    {
        if (folderGrant is null || folderGrant.Operation != FileManagerOperation.Archive ||
            folderGrant.EffectiveRoot.Kind == FileManagerRootKind.Shared || artifactId == Guid.Empty ||
            !FileManagerIdentifier.IsValid(folderGrant.Subject.Key) ||
            !FileManagerLogicalResourceReference.TryNormalize(
                new FileManagerLogicalResourceRequest(folderGrant.Resource.RootKey, folderGrant.Resource.Segments), out var folder) ||
            expiresAtUtc <= _clock.GetUtcNow())
        {
            return null;
        }

        RemoveExpired();
        var pickup = new FileManagerArchivePickup(
            $"{HandlePrefix}{Guid.NewGuid():N}",
            folderGrant.Subject,
            folder!,
            artifactId,
            expiresAtUtc);
        _pickups[pickup.Handle] = pickup;
        return pickup;
    }

    public FileManagerArchivePickup? Resolve(FileManagerSubject subject, string handle)
    {
        if (!IsSafeRequest(subject, handle) || !_pickups.TryGetValue(handle, out var pickup))
        {
            return null;
        }

        if (pickup.ExpiresAtUtc <= _clock.GetUtcNow())
        {
            _pickups.TryRemove(handle, out _);
            return null;
        }

        return string.Equals(pickup.Subject.Key, subject.Key, StringComparison.Ordinal)
            ? pickup
            : null;
    }

    public bool CanOpen(FileManagerSubject subject, string handle, Guid artifactId) =>
        artifactId != Guid.Empty && Resolve(subject, handle) is { } pickup && pickup.ArtifactId == artifactId;

    private void RemoveExpired()
    {
        var now = _clock.GetUtcNow();
        foreach (var (handle, pickup) in _pickups)
        {
            if (pickup.ExpiresAtUtc <= now)
            {
                _pickups.TryRemove(handle, out _);
            }
        }
    }

    private static bool IsSafeRequest(FileManagerSubject? subject, string? handle) =>
        subject is not null && FileManagerIdentifier.IsValid(subject.Key) &&
        !string.IsNullOrWhiteSpace(handle) && handle.StartsWith(HandlePrefix, StringComparison.Ordinal) &&
        handle.Length == HandlePrefix.Length + 32 &&
        handle.Skip(HandlePrefix.Length).All(static character => char.IsAsciiHexDigit(character));
}
