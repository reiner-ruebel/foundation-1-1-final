using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

/// <summary>
/// Host-owned plain local file read, continuously held through path-based readers.
/// No trust, signature, authorization, publication, scanning or deletion claim.
/// Supports OS-managed hardlinks: the same-file handle denies writes/deletion through
/// every alias and revalidation includes the observed link count. Artifact object
/// reads still independently require exactly one link.
/// </summary>
public sealed class WindowsHeldReadFile : IDisposable, IAsyncDisposable
{
    private readonly RetainedArtifactReadObject owner;
    private WindowsHeldReadFile(RetainedArtifactReadObject owner) => this.owner = owner;
    [JsonIgnore] public Stream Content => owner.Content;
    public long Length => owner.Length;
    public string Sha256 => owner.Sha256;
    public Task VerifyAsync(CancellationToken token = default) => owner.VerifyAsync(token);

    public static async Task<WindowsHeldReadFile> OpenAsync(string fixedPath, long maximumBytes,
        CancellationToken token = default)
        => await OpenCoreAsync(fixedPath, maximumBytes, allowEmpty: false, token);

    /// <summary>Explicit host-owned inventory read which also retains empty files.
    /// Existing non-empty input/artifact contracts remain unchanged.</summary>
    public static async Task<WindowsHeldReadFile> OpenAllowEmptyAsync(string fixedPath, long maximumBytes,
        CancellationToken token = default)
        => await OpenCoreAsync(fixedPath, maximumBytes, allowEmpty: true, token);

    private static async Task<WindowsHeldReadFile> OpenCoreAsync(string fixedPath, long maximumBytes,
        bool allowEmpty, CancellationToken token)
    {
        var holds = new List<SafeFileHandle>(); FileStream? reader = null; RetainedArtifactReadObject? owned = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess || maximumBytes is < 1 or > 128 * 1024 * 1024)
                throw WindowsRetainedArtifactObjectStore.Rejected();
            string path = WindowsRetainedArtifactObjectStore.CanonicalLocalPath(fixedPath);
            WindowsRetainedArtifactObjectStore.HoldCorridors(Path.GetDirectoryName(path)!, holds, createLast: false, requireDirectoryRead: true);
            var native = WindowsRetainedArtifactObjectStore.NativeOpen(path, 0x80000000, 1, false, requireSingleLink: false);
            try { reader = new FileStream(native, FileAccess.Read, 65_536, isAsync: false); }
            catch { native.Dispose(); throw; }
            var identity = WindowsRetainedArtifactObjectStore.Identity(reader.SafeFileHandle, false, requireSingleLink: false);
            if (identity.Bytes < (allowEmpty ? 0 : 1) || identity.Bytes > maximumBytes) throw WindowsRetainedArtifactObjectStore.Rejected();
            string hash = Convert.ToHexString(await SHA256.HashDataAsync(reader, token));
            owned = new RetainedArtifactReadObject(Guid.NewGuid(), path, reader, identity, holds, hash, requireSingleLink: false);
            reader = null; holds = [];
            await owned.VerifyAsync(token);
            return new(owned);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { throw WindowsRetainedArtifactObjectStore.Rejected(); }
        finally
        {
            if (owned is not null && !owned.InitialVerificationCompleted) owned.Dispose();
            try { reader?.Dispose(); }
            finally { foreach (var hold in holds.AsEnumerable().Reverse()) hold.Dispose(); }
        }
    }
    public void Dispose() => owner.Dispose();
    public ValueTask DisposeAsync() => owner.DisposeAsync();
    public override string ToString() => nameof(WindowsHeldReadFile);
}
