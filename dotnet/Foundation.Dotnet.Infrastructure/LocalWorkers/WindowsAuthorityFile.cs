using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>Trusted host options, never deserialized from a caller command.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsAuthorityFileOptions
{
    [JsonIgnore] internal string Path { get; }
    [JsonIgnore] internal SecurityIdentifier Owner { get; }
    [JsonIgnore] internal SecurityIdentifier Reader { get; }
    [JsonIgnore] internal Action<string, RawSecurityDescriptor>? ValidateAncestor { get; }
    [JsonIgnore] internal Action<IReadOnlyList<WindowsHeldAncestor>>? ValidateHeldAncestors { get; }

    public WindowsAuthorityFileOptions(string path, SecurityIdentifier owner, SecurityIdentifier reader,
        Action<string, RawSecurityDescriptor> validateAncestor)
        : this(path, owner, reader, validateAncestor, null) { }

    public static WindowsAuthorityFileOptions ForHeldAncestors(string path, SecurityIdentifier owner,
        SecurityIdentifier reader, Action<IReadOnlyList<WindowsHeldAncestor>> validateHeldAncestors) =>
        new(path, owner, reader, null, validateHeldAncestors);

    private WindowsAuthorityFileOptions(string path, SecurityIdentifier owner, SecurityIdentifier reader,
        Action<string, RawSecurityDescriptor>? validateAncestor,
        Action<IReadOnlyList<WindowsHeldAncestor>>? validateHeldAncestors)
    {
        if (!WindowsHeldFileNative.CanonicalPath(path) || owner is null || reader is null ||
            (validateAncestor is null) == (validateHeldAncestors is null) ||
            reader.IsWellKnown(WellKnownSidType.LocalSystemSid) || reader.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid))
            throw WindowsAuthorityFile.Rejected();
        Path = path; Owner = owner; Reader = reader; ValidateAncestor = validateAncestor;
        ValidateHeldAncestors = validateHeldAncestors;
    }
    public override string ToString() => nameof(WindowsAuthorityFileOptions);
}

/// <summary>
/// Bounded same-held-object read only. Host parsing and ancestor trust remain
/// mandatory; returned bytes are not authority or a permanent security guarantee.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsAuthorityFile : IDisposable
{
    public const int MaximumBytes = 8192;
    private readonly FileStream file;
    private readonly List<SafeFileHandle> parents;
    private readonly long expectedLength;
    private readonly object gate = new();
    private bool disposed, faulted;
    private WindowsAuthorityFile(FileStream file, List<SafeFileHandle> parents, long length)
    { this.file = file; this.parents = parents; expectedLength = length; }

    public static WindowsAuthorityFile OpenRead(WindowsAuthorityFileOptions options)
    {
        var parents = new List<SafeFileHandle>();
        SafeFileHandle? leaf = null;
        FileStream? file = null;
        try
        {
            if (options is null || !OperatingSystem.IsWindows()) throw Rejected();
            WindowsLocalWorkerPipeNative.RequireOwnIdentity(options.Reader);
            if (new DriveInfo(System.IO.Path.GetPathRoot(options.Path)!).DriveType != DriveType.Fixed) throw Rejected();
            var paths = new Stack<string>();
            for (string? path = System.IO.Path.GetDirectoryName(options.Path); path is not null; path = System.IO.Path.GetDirectoryName(path))
                paths.Push(path);
            uint rootVolume = 0;
            var observations = new List<WindowsHeldAncestor>();
            while (paths.TryPop(out string? path))
            {
                var handle = WindowsHeldFileNative.CreateFileW(path, 0x200A0, 1, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
                parents.Add(handle);
                rootVolume = WindowsHeldFileNative.ReadInformation(handle, directory: true).VolumeSerialNumber;
                var security = WindowsHeldFileNative.ReadSecurity(handle);
                if (options.ValidateHeldAncestors is not null)
                    observations.Add(WindowsHeldFileNative.ReadAncestor(path, handle, security));
                else options.ValidateAncestor!(path, security);
            }
            // Combined root/retained-child policy completes before any leaf IO.
            options.ValidateHeldAncestors?.Invoke(observations.AsReadOnly());
            leaf = WindowsHeldFileNative.CreateFileW(options.Path, 0x80000000, 1, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            var information = WindowsHeldFileNative.ReadInformation(leaf, directory: false);
            long length = ((long)information.FileSizeHigh << 32) | information.FileSizeLow;
            if (WindowsHeldFileNative.GetFileType(leaf) != 1 || information.NumberOfLinks != 1 ||
                information.VolumeSerialNumber != rootVolume || length is < 1 or > MaximumBytes) throw Rejected();
            ValidateAcl(WindowsHeldFileNative.ReadSecurity(leaf), options.Owner, options.Reader);
            file = new FileStream(leaf, FileAccess.Read, 4096, isAsync: false);
            leaf = null;
            if (file.Length != length) throw Rejected();
            var result = new WindowsAuthorityFile(file, parents, length);
            file = null;
            return result;
        }
        catch
        {
            leaf?.Dispose();
            try { file?.Dispose(); } catch { /* Never retry or expose native errors. */ }
            for (int i = parents.Count - 1; i >= 0; i--) parents[i].Dispose();
            throw Rejected();
        }
    }

    public byte[] ReadBytes()
    {
        lock (gate)
        {
            if (disposed || faulted) throw Rejected();
            try
            {
                if (file.Length != expectedLength) throw Rejected();
                byte[] result = new byte[(int)expectedLength];
                file.Position = 0;
                file.ReadExactly(result);
                if (file.Length != expectedLength) throw Rejected();
                return result;
            }
            catch { faulted = true; throw Rejected(); }
        }
    }

    internal static void ValidateAcl(RawSecurityDescriptor descriptor, SecurityIdentifier owner, SecurityIdentifier reader)
    {
        if (descriptor.Owner != owner || descriptor.DiscretionaryAcl is not { Count: 3 } acl ||
            !descriptor.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclPresent) ||
            !descriptor.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclProtected)) throw Rejected();
        var required = new Dictionary<string, int>(StringComparer.Ordinal)
        { ["S-1-5-18"] = 0x1F01FF, ["S-1-5-32-544"] = 0x1F01FF, [reader.Value] = 0x120089 };
        if (required.Count != 3) throw Rejected();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (GenericAce item in acl)
            if (item is not CommonAce ace || ace.IsCallback || ace.OpaqueLength != 0 || ace.AceQualifier != AceQualifier.AccessAllowed ||
                ace.AceFlags != AceFlags.None || !required.TryGetValue(ace.SecurityIdentifier.Value, out int mask) ||
                ace.AccessMask != mask || !seen.Add(ace.SecurityIdentifier.Value)) throw Rejected();
    }

    internal static InvalidOperationException Rejected() => new("authority-file-security-rejected");
    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            bool closeUnverified = false;
            try { file.Dispose(); }
            catch { closeUnverified = true; }
            finally { for (int i = parents.Count - 1; i >= 0; i--) parents[i].Dispose(); }
            if (closeUnverified) throw new IOException("authority-file-close-unverified");
        }
    }
    public override string ToString() => nameof(WindowsAuthorityFile);
}
