using System.Runtime.Versioning;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>Trusted local host options for ordinary content, never caller authority.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsHeldInputFileOptions
{
    internal string Path { get; }
    internal long MaximumBytes { get; }
    internal Action<IReadOnlyList<WindowsHeldAncestor>> ValidateAncestors { get; }

    public WindowsHeldInputFileOptions(string path, long maximumBytes,
        Action<IReadOnlyList<WindowsHeldAncestor>> validateAncestors)
    {
        if (!WindowsHeldFileNative.CanonicalPath(path) || maximumBytes is < 1 or > 16L * 1024 * 1024 * 1024 ||
            validateAncestors is null) throw WindowsHeldInputFile.Rejected();
        Path = path; MaximumBytes = maximumBytes; ValidateAncestors = validateAncestors;
    }
    public override string ToString() => nameof(WindowsHeldInputFileOptions);
}

/// <summary>
/// Same-held-object ordinary input stream. No protected-record ACL, content hash,
/// source policy or authority is implied. Host validation remains mandatory.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsHeldInputFile : Stream
{
    private readonly FileStream file;
    private readonly List<SafeFileHandle> parents;
    private readonly long expectedLength;
    private readonly object gate = new();
    private bool disposed, faulted;

    private WindowsHeldInputFile(FileStream file, List<SafeFileHandle> parents, long length)
    { this.file = file; this.parents = parents; expectedLength = length; }

    public static WindowsHeldInputFile OpenRead(WindowsHeldInputFileOptions options)
    {
        var parents = new List<SafeFileHandle>();
        SafeFileHandle? leaf = null;
        FileStream? file = null;
        try
        {
            if (options is null || !OperatingSystem.IsWindows() ||
                new DriveInfo(System.IO.Path.GetPathRoot(options.Path)!).DriveType != DriveType.Fixed) throw Rejected();
            var paths = new Stack<string>();
            for (string? path = System.IO.Path.GetDirectoryName(options.Path); path is not null;
                 path = System.IO.Path.GetDirectoryName(path)) paths.Push(path);
            var observations = new List<WindowsHeldAncestor>();
            while (paths.TryPop(out string? path))
            {
                var handle = WindowsHeldFileNative.CreateFileW(path, 0x200A0, 1, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
                parents.Add(handle);
                WindowsHeldFileNative.ReadInformation(handle, directory: true);
                observations.Add(WindowsHeldFileNative.ReadAncestor(path, handle,
                    WindowsHeldFileNative.ReadSecurity(handle)));
            }
            if (observations.Count == 0 || observations.Any(item => item.VolumeId != observations[0].VolumeId ||
                item.VolumeSerialNumber != observations[0].VolumeSerialNumber ||
                item.FileSystem != observations[0].FileSystem)) throw Rejected();
            options.ValidateAncestors(observations.AsReadOnly());
            leaf = WindowsHeldFileNative.CreateFileW(options.Path, 0x80000000, 1, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            var information = WindowsHeldFileNative.ReadInformation(leaf, directory: false);
            long length = ((long)information.FileSizeHigh << 32) | information.FileSizeLow;
            if (WindowsHeldFileNative.GetFileType(leaf) != 1 || information.NumberOfLinks != 1 ||
                information.VolumeSerialNumber != observations[0].VolumeSerialNumber ||
                length < 1 || length > options.MaximumBytes) throw Rejected();
            file = new FileStream(leaf, FileAccess.Read, 65536, isAsync: false);
            leaf = null;
            if (file.Length != length) throw Rejected();
            var result = new WindowsHeldInputFile(file, parents, length);
            file = null;
            return result;
        }
        catch
        {
            try { leaf?.Dispose(); } catch { }
            try { file?.Dispose(); } catch { }
            foreach (var parent in parents.AsEnumerable().Reverse())
                try { parent.Dispose(); } catch { }
            throw Rejected();
        }
    }

    [JsonIgnore] public override bool CanRead => !disposed && !faulted;
    [JsonIgnore] public override bool CanSeek => !disposed && !faulted;
    [JsonIgnore] public override bool CanWrite => false;
    [JsonIgnore] public override bool CanTimeout => false;
    [JsonIgnore] public override int ReadTimeout { get => throw Rejected(); set => throw Rejected(); }
    [JsonIgnore] public override int WriteTimeout { get => throw Rejected(); set => throw Rejected(); }
    [JsonIgnore] public override long Length { get { lock (gate) { EnsureReady(); return expectedLength; } } }
    [JsonIgnore] public override long Position
    {
        get { lock (gate) { EnsureReady(); try { return file.Position; } catch { faulted = true; throw Rejected(); } } }
        set => Seek(value, SeekOrigin.Begin);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        lock (gate)
        {
            EnsureReady();
            try { return file.Read(buffer, offset, count); }
            catch { faulted = true; throw Rejected(); }
        }
    }
    public override int Read(Span<byte> buffer)
    {
        lock (gate)
        {
            EnsureReady();
            try { return file.Read(buffer); }
            catch { faulted = true; throw Rejected(); }
        }
    }
    public override long Seek(long offset, SeekOrigin origin)
    {
        lock (gate)
        {
            EnsureReady();
            try
            {
                long position = file.Seek(offset, origin);
                if (position < 0 || position > expectedLength) throw Rejected();
                return position;
            }
            catch { faulted = true; throw Rejected(); }
        }
    }
    public override void Flush() { lock (gate) { EnsureReady(); } }
    public override void SetLength(long value) => throw Rejected();
    public override void Write(byte[] buffer, int offset, int count) => throw Rejected();
    public override void Write(ReadOnlySpan<byte> buffer) => throw Rejected();

    private void EnsureReady()
    {
        if (disposed || faulted) throw Rejected();
        try { if (file.Length != expectedLength) throw Rejected(); }
        catch { faulted = true; throw Rejected(); }
    }
    internal static InvalidOperationException Rejected() => new("held-input-file-rejected");
    protected override void Dispose(bool disposing)
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            bool closeUnverified = false;
            try { file.Dispose(); } catch { closeUnverified = true; }
            foreach (var parent in parents.AsEnumerable().Reverse())
                try { parent.Dispose(); } catch { closeUnverified = true; }
            base.Dispose(disposing);
            if (closeUnverified) throw new IOException("held-input-file-close-unverified");
        }
    }
    public override string ToString() => nameof(WindowsHeldInputFile);
}
