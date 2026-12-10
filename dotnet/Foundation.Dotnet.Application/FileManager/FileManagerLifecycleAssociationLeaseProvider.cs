using System.Collections.Concurrent;

namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Per-association asynchronous coordination with reference-counted entries.
/// Entries exist only while a caller owns or waits for a lease, so completed
/// association keys are not retained in an unbounded cache.
/// </summary>
public sealed class FileManagerLifecycleAssociationLeaseProvider : IFileManagerLifecycleAssociationLeaseProvider
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public async ValueTask<IAsyncDisposable> AcquireAsync(
        string associationKey,
        CancellationToken cancellationToken = default)
    {
        if (!FileManagerIdentifier.IsValid(associationKey))
        {
            throw new ArgumentException("The File Manager association key is invalid.", nameof(associationKey));
        }

        var entry = AddReference(associationKey);
        var acquired = false;
        try
        {
            await entry.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            acquired = true;
            return new Lease(this, associationKey, entry);
        }
        finally
        {
            if (!acquired)
            {
                ReleaseReference(associationKey, entry);
            }
        }
    }

    private Entry AddReference(string associationKey)
    {
        while (true)
        {
            var entry = _entries.GetOrAdd(associationKey, static _ => new Entry());
            lock (entry.Sync)
            {
                if (_entries.TryGetValue(associationKey, out var current) && ReferenceEquals(current, entry))
                {
                    entry.ReferenceCount++;
                    return entry;
                }
            }
        }
    }

    private void Release(string associationKey, Entry entry)
    {
        entry.Gate.Release();
        ReleaseReference(associationKey, entry);
    }

    private void ReleaseReference(string associationKey, Entry entry)
    {
        var dispose = false;
        lock (entry.Sync)
        {
            entry.ReferenceCount--;
            if (entry.ReferenceCount == 0 &&
                _entries.TryRemove(new KeyValuePair<string, Entry>(associationKey, entry)))
            {
                dispose = true;
            }
        }

        if (dispose)
        {
            entry.Gate.Dispose();
        }
    }

    private sealed class Entry
    {
        public object Sync { get; } = new();
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public int ReferenceCount { get; set; }
    }

    private sealed class Lease(
        FileManagerLifecycleAssociationLeaseProvider owner,
        string associationKey,
        Entry entry) : IAsyncDisposable
    {
        private FileManagerLifecycleAssociationLeaseProvider? _owner = owner;

        public ValueTask DisposeAsync()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            owner?.Release(associationKey, entry);
            return ValueTask.CompletedTask;
        }
    }
}
