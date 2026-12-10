using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

/// <summary>
/// Opt-in host-owned local storage for retained, untrusted artifact objects.
/// No deletion, publication, pickup, authorization, scanning or durable ledger.
/// A trusted host supplies a fixed root; clients supply only an object ID.
/// </summary>
public sealed class WindowsRetainedArtifactObjectStore
{
    private readonly string root;
    private readonly long maximumBytes;
    private readonly int maximumObjects;

    public WindowsRetainedArtifactObjectStore(string fixedRoot, long maximumBytes, int maximumObjects)
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess ||
            maximumBytes <= 0 || maximumObjects is < 1 or > 1024)
            throw Rejected();
        root = CanonicalLocalPath(fixedRoot);
        this.maximumBytes = maximumBytes;
        this.maximumObjects = maximumObjects;
    }

    /// <summary>
    /// Call only after the host has fenced authority/resources and reserved its effect.
    /// Any exception may leave a fresh directory/file; never retry this object ID.
    /// </summary>
    public RetainedArtifactObject CreateNew(Guid objectId)
    {
        if (objectId == Guid.Empty) throw Rejected();
        var holds = new List<SafeFileHandle>();
        FileStream? writer = null;
        try
        {
            HoldCorridors(root, holds, createLast: true);
            // Data-read access and no sharing make this an actual cross-process lock;
            // attributes-only access would not participate in Windows share exclusion.
            var writerLock = CreateFileW(Path.Combine(root, ".writer-lock"), 0x80000000, 0,
                IntPtr.Zero, 4, 0x00200000, IntPtr.Zero);
            if (writerLock.IsInvalid) { writerLock.Dispose(); throw Rejected(); }
            try
            {
                if (Identity(writerLock, false).Bytes != 0) throw Rejected();
                holds.Add(writerLock);
            }
            catch { writerLock.Dispose(); throw; }
            var entries = Directory.GetFileSystemEntries(root)
                .Where(path => Path.GetFileName(path) != ".writer-lock").ToArray();
            if (entries.Length >= maximumObjects) throw Rejected();
            foreach (var path in entries)
            {
                if (!Guid.TryParseExact(Path.GetFileName(path), "N", out var id) || id == Guid.Empty ||
                    Path.GetFileName(path) != id.ToString("N")) throw Rejected();
                using var directory = HoldDirectory(path);
                var children = Directory.GetFileSystemEntries(path);
                if (children.Length > 1 || children.Length == 1 && Path.GetFileName(children[0]) != "content.bin")
                    throw Rejected();
                if (children.Length == 1)
                {
                    using var file = NativeOpen(children[0], 0x80, 3, false);
                    var observed = Identity(file, false);
                    if (observed.Bytes > maximumBytes) throw Rejected();
                }
            }
            var cohort = Path.Combine(root, objectId.ToString("N"));
            if (!CreateDirectoryW(cohort, IntPtr.Zero)) throw Rejected();
            holds.Add(HoldDirectory(cohort));
            var content = Path.Combine(cohort, "content.bin");
            writer = new FileStream(content, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 65_536,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var identity = Identity(writer.SafeFileHandle, false);
            var result = new RetainedArtifactObject(objectId, maximumBytes, writer, identity, holds);
            writer = null;
            holds = [];
            return result;
        }
        catch
        {
            try { writer?.Dispose(); }
            catch { /* Closing a failed writer must not prevent corridor closure. */ }
            finally { foreach (var hold in holds.AsEnumerable().Reverse()) hold.Dispose(); }
            throw Rejected();
        }
    }

    public override string ToString() => nameof(WindowsRetainedArtifactObjectStore);

    /// <summary>Read-only absence observation under plain held parents. Not a
    /// reservation or proof that another producer has stopped; the host fences
    /// admission separately. Access errors, links and any existing node refuse.</summary>
    public void RequireObjectAbsent(Guid objectId)
    {
        if (objectId == Guid.Empty) throw Rejected();
        var holds = new List<SafeFileHandle>();
        try
        {
            HoldCorridors(Path.GetDirectoryName(root)!, holds, false, requireDirectoryRead: true);
            var directory = CreateFileW(root, 0x81, 1, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            if (directory.IsInvalid)
            {
                int error = Marshal.GetLastPInvokeError(); directory.Dispose();
                if (error is 2 or 3) return;
                throw Rejected();
            }
            holds.Add(directory); Identity(directory, true);
            using var cohort = CreateFileW(Path.Combine(root, objectId.ToString("N")), 0x80, 1, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            int cohortError = Marshal.GetLastPInvokeError();
            if (!cohort.IsInvalid || cohortError is not (2 or 3)) throw Rejected();
        }
        finally { foreach (var handle in holds.AsEnumerable().Reverse()) handle.Dispose(); }
    }

    /// <summary>
    /// Reopens an existing untrusted object under continuously held plain corridors.
    /// The host must first establish current owner, artifact, authority and resources.
    /// No creation, authorization, scanner claim, publication or deletion occurs.
    /// </summary>
    public async Task<RetainedArtifactReadObject> OpenReadAsync(Guid objectId, long expectedBytes,
        string expectedSha256, CancellationToken cancellationToken = default)
    {
        if (objectId == Guid.Empty || expectedBytes < 1 || expectedBytes > maximumBytes ||
            expectedSha256 is not { Length: 64 } ||
            expectedSha256.Any(c => c is not (>= '0' and <= '9' or >= 'A' and <= 'F')))
            throw Rejected();
        var holds = new List<SafeFileHandle>();
        FileStream? reader = null;
        RetainedArtifactReadObject? owned = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Only the selected cohort is enumerated. Traverse participates in
            // Windows sharing checks (FILE_EXECUTE), preserving write/delete
            // exclusion without demanding LIST_DIRECTORY on higher ancestors.
            HoldCorridors(root, holds, createLast: false, requireDirectoryTraverse: true);
            string cohort = Path.Combine(root, objectId.ToString("N"));
            holds.Add(HoldDirectory(cohort, requireDirectoryRead: true));
            var children = Directory.GetFileSystemEntries(cohort);
            if (children.Length != 1 || Path.GetFileName(children[0]) != "content.bin") throw Rejected();
            var native = NativeOpen(children[0], 0x80000000, 1, false);
            try { reader = new FileStream(native, FileAccess.Read, 65_536, isAsync: false); }
            catch { native.Dispose(); throw; }
            var identity = Identity(reader.SafeFileHandle, false);
            if (identity.Bytes != expectedBytes) throw Rejected();
            owned = new RetainedArtifactReadObject(objectId, children[0], reader, identity, holds, expectedSha256);
            reader = null; holds = [];
            await owned.VerifyAsync(cancellationToken);
            return owned;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { throw Rejected(); }
        finally
        {
            if (owned is not null && !owned.InitialVerificationCompleted) owned.Dispose();
            try { reader?.Dispose(); }
            finally { foreach (var hold in holds.AsEnumerable().Reverse()) hold.Dispose(); }
        }
    }

    internal static string CanonicalLocalPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 240 || path.Length < 4 ||
            !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
            path.Contains('/') || path[3..].Contains(':') ||
            path.Split('\\').Skip(1).Any(part => part.Length == 0 || part is "." or ".." ||
                part.EndsWith('.') || part.EndsWith(' ')) ||
            Path.GetFullPath(path) != path || new DriveInfo(path[..3]).DriveType != DriveType.Fixed)
            throw Rejected();
        return path;
    }

    internal static void HoldCorridors(string path, List<SafeFileHandle> holds, bool createLast, bool requireDirectoryRead = false,
        bool requireDirectoryTraverse = false)
    {
        if(requireDirectoryRead && requireDirectoryTraverse)throw Rejected();
        var drive = path[..3];
        holds.Add(HoldDirectory(drive, requireDirectoryRead, requireDirectoryTraverse));
        string current = drive;
        var segments = path[3..].Split('\\');
        for (int index = 0; index < segments.Length; index++)
        {
            current = Path.Combine(current, segments[index]);
            var handle = CreateFileW(current, DirectoryAccess(requireDirectoryRead,requireDirectoryTraverse), 1, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastPInvokeError(); handle.Dispose();
                if (!createLast || index != segments.Length - 1 || error is not (2 or 3) ||
                    !CreateDirectoryW(current, IntPtr.Zero)) throw Rejected();
                handle = HoldDirectory(current, requireDirectoryRead, requireDirectoryTraverse);
            }
            try { Identity(handle, true); holds.Add(handle); }
            catch { handle.Dispose(); throw; }
        }
    }

    private static uint DirectoryAccess(bool read,bool traverse)=>read?0x81U:traverse?0xa0U:0x80U;
    private static SafeFileHandle HoldDirectory(string path, bool requireDirectoryRead = false, bool requireDirectoryTraverse = false) =>
        NativeOpen(path, DirectoryAccess(requireDirectoryRead,requireDirectoryTraverse), 1, true);
    internal static SafeFileHandle NativeOpen(string path, uint access, uint share, bool directory, bool requireSingleLink = true)
    {
        var handle = CreateFileW(path, access, share, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        if (handle.IsInvalid) { handle.Dispose(); throw Rejected(); }
        try { Identity(handle, directory, requireSingleLink); return handle; }
        catch { handle.Dispose(); throw; }
    }

    internal sealed record FileIdentity(uint Volume, ulong Id, long Bytes, uint Links);
    internal static FileIdentity Identity(SafeFileHandle handle, bool directory, bool requireSingleLink = true)
    {
        if (!GetFileInformationByHandle(handle, out var info) ||
            (info.Attributes & (uint)FileAttributes.ReparsePoint) != 0 ||
            ((info.Attributes & (uint)FileAttributes.Directory) != 0) != directory ||
            !directory && (info.Links < 1 || requireSingleLink && info.Links != 1)) throw Rejected();
        return new(info.Volume, ((ulong)info.IndexHigh << 32) | info.IndexLow,
            checked((long)(((ulong)info.SizeHigh << 32) | info.SizeLow)), info.Links);
    }

    internal static InvalidOperationException Rejected() => new("retained-artifact-object-rejected");

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
        IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateDirectoryW(string path, IntPtr security);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
}

/// <summary>One held read owner; all objects remain on disposal. The host owns admission.</summary>
public sealed class RetainedArtifactReadObject : IDisposable, IAsyncDisposable
{
    public Guid ObjectId { get; }
    [JsonIgnore] public Stream Content { get; }
    [JsonIgnore] public string PrivatePath { get; }
    public long Length => original.Bytes;
    public string Sha256 { get; }
    internal bool InitialVerificationCompleted { get; private set; }
    private readonly FileStream reader;
    private readonly WindowsRetainedArtifactObjectStore.FileIdentity original;
    private readonly List<SafeFileHandle> corridors;
    private readonly bool requireSingleLink;
    private int closed;

    internal RetainedArtifactReadObject(Guid id, string path, FileStream reader,
        WindowsRetainedArtifactObjectStore.FileIdentity identity, List<SafeFileHandle> corridors, string sha256, bool requireSingleLink = true)
    {
        ObjectId = id; PrivatePath = path; this.reader = reader; original = identity;
        this.corridors = corridors; Sha256 = sha256; this.requireSingleLink = requireSingleLink; Content = new BorrowedRead(reader);
    }

    /// <summary>Revalidate the same held file and reset its read position; do not reopen by path.</summary>
    public async Task VerifyAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Volatile.Read(ref closed) != 0) throw WindowsRetainedArtifactObjectStore.Rejected();
            var before = WindowsRetainedArtifactObjectStore.Identity(reader.SafeFileHandle, false, requireSingleLink);
            if (before != original) throw WindowsRetainedArtifactObjectStore.Rejected();
            reader.Position = 0;
            string hash = Convert.ToHexString(await SHA256.HashDataAsync(reader, cancellationToken));
            var after = WindowsRetainedArtifactObjectStore.Identity(reader.SafeFileHandle, false, requireSingleLink);
            if (after != original || reader.Position != original.Bytes || hash != Sha256)
                throw WindowsRetainedArtifactObjectStore.Rejected();
            reader.Position = 0; cancellationToken.ThrowIfCancellationRequested();
            InitialVerificationCompleted = true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch { throw WindowsRetainedArtifactObjectStore.Rejected(); }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        try { reader.Dispose(); }
        finally { foreach (var hold in corridors.AsEnumerable().Reverse()) hold.Dispose(); }
    }
    public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    public override string ToString() => nameof(RetainedArtifactReadObject);

    private sealed class BorrowedRead(FileStream source) : Stream
    {
        public override bool CanRead => source.CanRead;
        public override bool CanSeek => source.CanSeek;
        public override bool CanWrite => false;
        public override long Length => source.Length;
        public override long Position { get => source.Position; set => source.Position = value; }
        public override int Read(byte[] buffer, int offset, int count) => source.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => source.Read(buffer);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) => source.ReadAsync(buffer, offset, count, token);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) => source.ReadAsync(buffer, token);
        public override long Seek(long offset, SeekOrigin origin) => source.Seek(offset, origin);
        public override void Flush() { }
        public override void SetLength(long length) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { }
        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Private owning handle. Disposal retains all physical bytes.</summary>
public sealed class RetainedArtifactObject : IAsyncDisposable
{
    public Guid ObjectId { get; }
    [JsonIgnore] public Stream Destination { get; }
    private readonly WindowsRetainedArtifactObjectStore.FileIdentity original;
    private readonly List<SafeFileHandle> corridors;
    private readonly FileStream writer;
    private readonly BoundedDestination destination;
    private int sealStarted;
    private int closed;

    internal RetainedArtifactObject(Guid id, long cap, FileStream writer,
        WindowsRetainedArtifactObjectStore.FileIdentity original, List<SafeFileHandle> corridors)
    {
        ObjectId = id; this.writer = writer; this.original = original; this.corridors = corridors;
        Destination = destination = new BoundedDestination(writer, cap);
    }

    /// <summary>
    /// Freeze and drain writes, flush and hash the same continuously held file.
    /// No close/reopen or path-following gap. Hold through metadata persistence.
    /// A later consumer must independently revalidate again; no permanent immutability.
    /// </summary>
    public async Task<RetainedArtifactObjectObservation> SealAsync(CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref closed) != 0 || Interlocked.CompareExchange(ref sealStarted, 1, 0) != 0)
            throw WindowsRetainedArtifactObjectStore.Rejected();
        bool frozen = false;
        try
        {
            await destination.FreezeAsync(cancellationToken); frozen = true;
            await writer.FlushAsync(cancellationToken);
            writer.Flush(true);
            var before = WindowsRetainedArtifactObjectStore.Identity(writer.SafeFileHandle, false);
            if (before.Volume != original.Volume || before.Id != original.Id) throw WindowsRetainedArtifactObjectStore.Rejected();
            writer.Position = 0;
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(writer, cancellationToken));
            var after = WindowsRetainedArtifactObjectStore.Identity(writer.SafeFileHandle, false);
            if (after != before || writer.Position != before.Bytes) throw WindowsRetainedArtifactObjectStore.Rejected();
            return new(ObjectId, before.Bytes, hash);
        }
        catch (OperationCanceledException) { throw; }
        catch { throw WindowsRetainedArtifactObjectStore.Rejected(); }
        finally { if (frozen) destination.ReleaseFreeze(); }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        try
        {
            await destination.FreezeAsync(CancellationToken.None);
            try { await writer.DisposeAsync(); }
            finally { destination.ReleaseFreeze(); }
        }
        catch { throw WindowsRetainedArtifactObjectStore.Rejected(); }
        finally
        {
            foreach (var hold in corridors.AsEnumerable().Reverse()) hold.Dispose();
        }
    }
    public override string ToString() => nameof(RetainedArtifactObject);

    private sealed class BoundedDestination(FileStream file, long cap) : Stream
    {
        private readonly SemaphoreSlim gate = new(1, 1);
        private volatile bool frozen;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => !frozen && file.CanWrite;
        public override long Length => file.Length;
        public override long Position { get => file.Position; set => throw new NotSupportedException(); }
        public override void Flush()
        {
            gate.Wait(); try { Check(0); file.Flush(); } finally { gate.Release(); }
        }
        public override async Task FlushAsync(CancellationToken token)
        {
            await gate.WaitAsync(token); try { Check(0); await file.FlushAsync(token); } finally { gate.Release(); }
        }
        public override void Write(byte[] buffer, int offset, int count)
        {
            gate.Wait(); try { Check(count); file.Write(buffer, offset, count); } finally { gate.Release(); }
        }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        {
            await gate.WaitAsync(token);
            try { Check(buffer.Length); await file.WriteAsync(buffer, token); }
            finally { gate.Release(); }
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
            WriteAsync(buffer.AsMemory(offset, count), token).AsTask();
        private void Check(int count)
        {
            if (frozen || count < 0 || file.Position > cap - count) throw WindowsRetainedArtifactObjectStore.Rejected();
        }
        internal async Task FreezeAsync(CancellationToken token)
        {
            frozen = true;
            await gate.WaitAsync(token);
        }
        internal void ReleaseFreeze() => gate.Release();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        // The owning object controls closure; borrowed destination disposal does not delete or close it.
        protected override void Dispose(bool disposing) { }
        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

public sealed record RetainedArtifactObjectObservation(Guid ObjectId, long Length, string Sha256);

