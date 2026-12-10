using System.Collections.Concurrent;

namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Retains a short-lived association between one already-presented opaque item
/// identifier and its logical resource. The association is scoped to its
/// subject and is never an authorization result, metadata endpoint, browser
/// cache, or durable grant: each consumer must obtain a fresh exact Foundation
/// authorization before doing anything with the resource.
/// </summary>
public interface IFileManagerOpaqueShareSelectionRegistry
{
    void Remember(
        FileManagerSubject subject,
        string opaqueSourceId,
        FileManagerLogicalResourceRequest source,
        FileManagerBrowseItemKind kind = FileManagerBrowseItemKind.File);

    bool TryResolve(FileManagerSubject subject, string opaqueSourceId, out FileManagerLogicalResourceReference? source);

    /// <summary>
    /// Resolves the non-authoritative presentation association, including the
    /// kind that was already authorized for display. Consumers must still
    /// establish a fresh exact Foundation grant before using the resource.
    /// </summary>
    bool TryResolveSelection(
        FileManagerSubject subject,
        string opaqueSourceId,
        out FileManagerOpaqueSelection? selection);

    /// <summary>
    /// Remembers one item that an authorized shared view has already
    /// presented. This is intentionally a short-lived subject/grant-bound
    /// association, not an access decision or a metadata lookup.
    /// </summary>
    void RememberShared(
        FileManagerSubject subject,
        Guid grantId,
        string opaqueItemId,
        FileManagerLogicalResourceRequest resource,
        FileManagerBrowseItemKind kind);

    bool TryResolveShared(
        FileManagerSubject subject,
        Guid grantId,
        string opaqueItemId,
        out FileManagerOpaqueShareSelection? selection);
}

/// <summary>
/// Non-authoritative metadata captured only when an authorized shared view
/// presented an item. Consumers must reauthorize the subject, grant, state,
/// lifetime and exact resource before using this association.
/// </summary>
public sealed record FileManagerOpaqueShareSelection(
    FileManagerLogicalResourceReference Resource,
    FileManagerBrowseItemKind Kind);

/// <summary>
/// Generic name for a subject-bound opaque presentation association. The
/// retained share-specific name remains the compatibility shape used by the
/// shared-workspace flow.
/// </summary>
public sealed record FileManagerOpaqueSelection(
    FileManagerLogicalResourceReference Resource,
    FileManagerBrowseItemKind Kind);

public sealed class FileManagerOpaqueShareSelectionRegistry(TimeProvider? clock = null) : IFileManagerOpaqueShareSelectionRegistry
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    private readonly ConcurrentDictionary<SelectionKey, Entry> _entries = new();
    private readonly ConcurrentDictionary<SharedSelectionKey, SharedEntry> _sharedEntries = new();
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public void Remember(
        FileManagerSubject subject,
        string opaqueSourceId,
        FileManagerLogicalResourceRequest source,
        FileManagerBrowseItemKind kind = FileManagerBrowseItemKind.File)
    {
        if (subject is null || !FileManagerIdentifier.IsValid(subject.Key) ||
            !IsSafeOpaqueSourceId(opaqueSourceId) ||
            !FileManagerLogicalResourceReference.TryNormalize(source, out var normalized) ||
            !Enum.IsDefined(kind))
        {
            return;
        }

        var now = _clock.GetUtcNow();
        _entries[new SelectionKey(subject.Key, opaqueSourceId)] = new Entry(
            new FileManagerOpaqueSelection(normalized!, kind), now.Add(Lifetime));
        RemoveExpired(now);
    }

    public bool TryResolve(FileManagerSubject subject, string opaqueSourceId, out FileManagerLogicalResourceReference? source)
    {
        source = null;
        if (subject is null || !FileManagerIdentifier.IsValid(subject.Key) || !IsSafeOpaqueSourceId(opaqueSourceId))
        {
            return false;
        }

        var key = new SelectionKey(subject.Key, opaqueSourceId);
        if (!_entries.TryGetValue(key, out var entry))
        {
            return false;
        }

        if (entry.ExpiresAtUtc <= _clock.GetUtcNow())
        {
            _entries.TryRemove(key, out _);
            return false;
        }

        source = entry.Selection.Resource;
        return true;
    }

    public bool TryResolveSelection(
        FileManagerSubject subject,
        string opaqueSourceId,
        out FileManagerOpaqueSelection? selection)
    {
        selection = null;
        if (subject is null || !FileManagerIdentifier.IsValid(subject.Key) || !IsSafeOpaqueSourceId(opaqueSourceId))
        {
            return false;
        }

        var key = new SelectionKey(subject.Key, opaqueSourceId);
        if (!_entries.TryGetValue(key, out var entry))
        {
            return false;
        }

        if (entry.ExpiresAtUtc <= _clock.GetUtcNow())
        {
            _entries.TryRemove(key, out _);
            return false;
        }

        selection = entry.Selection;
        return true;
    }

    public void RememberShared(
        FileManagerSubject subject,
        Guid grantId,
        string opaqueItemId,
        FileManagerLogicalResourceRequest resource,
        FileManagerBrowseItemKind kind)
    {
        if (subject is null || !FileManagerIdentifier.IsValid(subject.Key) || grantId == Guid.Empty ||
            !IsSafeOpaqueSourceId(opaqueItemId) ||
            !FileManagerLogicalResourceReference.TryNormalize(resource, out var normalized) ||
            !Enum.IsDefined(kind))
        {
            return;
        }

        var now = _clock.GetUtcNow();
        _sharedEntries[new SharedSelectionKey(subject.Key, grantId, opaqueItemId)] = new SharedEntry(
            new FileManagerOpaqueShareSelection(normalized!, kind), now.Add(Lifetime));
        RemoveExpired(now);
    }

    public bool TryResolveShared(
        FileManagerSubject subject,
        Guid grantId,
        string opaqueItemId,
        out FileManagerOpaqueShareSelection? selection)
    {
        selection = null;
        if (subject is null || !FileManagerIdentifier.IsValid(subject.Key) || grantId == Guid.Empty ||
            !IsSafeOpaqueSourceId(opaqueItemId))
        {
            return false;
        }

        var key = new SharedSelectionKey(subject.Key, grantId, opaqueItemId);
        if (!_sharedEntries.TryGetValue(key, out var entry))
        {
            return false;
        }

        if (entry.ExpiresAtUtc <= _clock.GetUtcNow())
        {
            _sharedEntries.TryRemove(key, out _);
            return false;
        }

        selection = entry.Selection;
        return true;
    }

    private void RemoveExpired(DateTimeOffset now)
    {
        foreach (var (key, entry) in _entries)
        {
            if (entry.ExpiresAtUtc <= now)
            {
                _entries.TryRemove(key, out _);
            }
        }

        foreach (var (key, entry) in _sharedEntries)
        {
            if (entry.ExpiresAtUtc <= now)
            {
                _sharedEntries.TryRemove(key, out _);
            }
        }
    }

    private static bool IsSafeOpaqueSourceId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 256 && value.All(character => !char.IsControl(character));

    private sealed record SelectionKey(string SubjectKey, string OpaqueSourceId);

    private sealed record SharedSelectionKey(string SubjectKey, Guid GrantId, string OpaqueItemId);

    private sealed record Entry(FileManagerOpaqueSelection Selection, DateTimeOffset ExpiresAtUtc);

    private sealed record SharedEntry(FileManagerOpaqueShareSelection Selection, DateTimeOffset ExpiresAtUtc);
}
