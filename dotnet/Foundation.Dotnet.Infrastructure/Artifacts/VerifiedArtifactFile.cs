using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

/// <summary>Opens a managed file for verified, bounded-memory delivery.</summary>
public static class VerifiedArtifactFile
{
    public static IDisposable HoldDirectory(string fullPath)
    {
        var held = new DirectoryHandles();
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var canonical = WindowsRetainedArtifactObjectStore.CanonicalLocalPath(fullPath);
                WindowsRetainedArtifactObjectStore.HoldCorridors(canonical, held.Handles, createLast: false);
            }
            else
            {
                for (var directory = new DirectoryInfo(fullPath); directory is not null; directory = directory.Parent)
                {
                    if (!directory.Exists || directory.LinkTarget is not null)
                        throw new IOException("Expected a plain managed directory.");
                }
            }
            return held;
        }
        catch
        {
            held.Dispose();
            throw;
        }
    }

    public static async Task<FileStream> OpenAsync(string root, string relativePath, long length, string digest,
        CancellationToken cancellationToken)
    {
        if (Path.IsPathRooted(relativePath) || length < 0 || digest.Length != 64)
            throw new InvalidDataException("Invalid managed artifact descriptor.");
        var folder = Path.GetFullPath(root);
        var path = Path.GetFullPath(relativePath, folder);
        if (!string.Equals(Path.GetRelativePath(folder, path), relativePath, StringComparison.Ordinal) ||
            relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || relativePath == "..")
            throw new InvalidDataException("Invalid managed artifact path.");

        using var parents = HoldDirectory(Path.GetDirectoryName(path)!);
        FileStream stream;
        if (OperatingSystem.IsWindows())
        {
            var handle = WindowsRetainedArtifactObjectStore.NativeOpen(path, 0x80000000, 1, directory: false);
            try { stream = new FileStream(handle, FileAccess.Read, 131072, isAsync: false); }
            catch { handle.Dispose(); throw; }
        }
        else
        {
            if (new FileInfo(path).LinkTarget is not null) throw new IOException("Expected a plain managed file.");
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, FileOptions.SequentialScan);
        }
        try
        {
            if (stream.Length != length ||
                !string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken)), digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The stored workbook differs from the registered content.");
            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    private sealed class DirectoryHandles : IDisposable
    {
        public List<SafeFileHandle> Handles { get; } = [];
        public void Dispose()
        {
            for (var i = Handles.Count - 1; i >= 0; i--) Handles[i].Dispose();
        }
    }
}
