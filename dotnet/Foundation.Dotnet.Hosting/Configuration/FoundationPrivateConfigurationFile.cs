using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Hosting.Configuration;

/// <summary>Reads a bounded Windows host-private file without following links or returning filesystem details.</summary>
[SupportedOSPlatform("windows")]
public static partial class FoundationPrivateConfigurationFile
{
    public const int MaximumBytes = 2 * 1024 * 1024;

    public static string Read(string path, string privateDirectory, IEnumerable<string> excludedRoots)
    {
        try
        {
            if (!OperatingSystem.IsWindows()) throw new InvalidOperationException();
            var file = Canonical(path);
            var directory = Canonical(privateDirectory);
            if (!string.Equals(Path.GetDirectoryName(file), directory, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException();
            // Pin every ancestor against renames. Open each component itself, never its reparse target.
            var handles = new List<SafeFileHandle>();
            try
            {
                // Missing or aliased exclusions are invalid too: lexical spellings alone cannot prove isolation.
                var excludedPaths = excludedRoots.Select(path => PinDirectory(Canonical(path), false, handles)).ToArray();
                var privatePath = PinDirectory(directory, true, handles);
                foreach (var excluded in excludedPaths)
                    if (Within(privatePath, excluded) || Within(excluded, privatePath)) throw new InvalidOperationException();
                using var fileHandle = Open(file, directory: false, privateAcl: true);
                Verify(fileHandle, file, directory: false);
                VerifyPrivateAcl(fileHandle);
                using var stream = new FileStream(fileHandle, FileAccess.Read);
                if (stream.Length > MaximumBytes) throw new InvalidOperationException();
                var bytes = new byte[MaximumBytes + 1];
                var count = 0;
                while (count < bytes.Length)
                {
                    var read = stream.Read(bytes, count, bytes.Length - count);
                    if (read == 0) break;
                    count += read;
                }
                if (count > MaximumBytes) throw new InvalidOperationException();
                Verify(fileHandle, file, directory: false);
                VerifyPrivateAcl(fileHandle);
                VerifyPrivateAcl(handles[^1]);
                return new UTF8Encoding(false, true).GetString(bytes, 0, count).TrimStart('\uFEFF');
            }
            finally { foreach (var handle in handles) handle.Dispose(); }
        }
        catch { throw new InvalidOperationException("Private configuration file rejected; check its location, permissions and size."); }
    }

    private static string Canonical(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length < 3 || !char.IsAsciiLetter(path[0]) ||
            path[1] != ':' || path[2] != '\\' || path[3..].Contains(':') || path.Contains('/') ||
            path[3..].Split('\\').Any(part => part is "." or ".." || part.EndsWith('.') || part.EndsWith(' '))) throw new InvalidOperationException();
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private static bool Within(string path, string root) => path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private static string PinDirectory(string directory, bool privateAcl, List<SafeFileHandle> handles)
    {
        var ancestors = new Stack<string>();
        for (var current = directory; current is not null; current = Path.GetDirectoryName(current)) ancestors.Push(current);
        var final = "";
        while (ancestors.TryPop(out var ancestor))
        {
            var isPrivateRoot = privateAcl && ancestor.Equals(directory, StringComparison.OrdinalIgnoreCase);
            var handle = Open(ancestor, directory: true, isPrivateRoot);
            handles.Add(handle);
            final = Verify(handle, ancestor, directory: true);
            if (isPrivateRoot) VerifyPrivateAcl(handle);
        }
        return final;
    }

    private static SafeFileHandle Open(string path, bool directory, bool privateAcl, bool allowDeleteSharing = false)
    {
        const uint readControl = 0x20000, readAttributes = 0x80, genericRead = 0x80000000;
        var handle = CreateFileW(path, (directory ? readAttributes : genericRead) | (privateAcl ? readControl : 0),
            (directory && !privateAcl ? 3u : 1u) | (allowDeleteSharing ? 4u : 0u), IntPtr.Zero, 3, 0x00200000u | (directory ? 0x02000000u : 0), IntPtr.Zero);
        if (handle.IsInvalid) { handle.Dispose(); throw new InvalidOperationException(); }
        return handle;
    }

    private static string Verify(SafeFileHandle handle, string expected, bool directory)
    {
        if (!GetFileInformationByHandle(handle, out var info) || (info.Attributes & 0x400) != 0 ||
            ((info.Attributes & 0x10) != 0) != directory || (!directory && info.Links != 1)) throw new InvalidOperationException();
        var name = new StringBuilder(32768);
        var length = GetFinalPathNameByHandleW(handle, name, (uint)name.Capacity, 0);
        if (length == 0 || length >= name.Capacity) throw new InvalidOperationException();
        var final = name.ToString();
        if (!final.StartsWith("\\\\?\\", StringComparison.Ordinal)) throw new InvalidOperationException();
        var resolved = Canonical(final[4..]);
        if (!resolved.Equals(expected, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException();
        return resolved;
    }

    private static void VerifyPrivateAcl(SafeFileHandle handle)
    {
        if (GetSecurityInfo(handle, 1, 0x5, out _, out _, out _, out _, out var descriptor) != 0) throw new InvalidOperationException();
        try
        {
            var bytes = new byte[GetSecurityDescriptorLength(descriptor)];
            Marshal.Copy(descriptor, bytes, 0, bytes.Length);
            var acl = new RawSecurityDescriptor(bytes, 0);
            if ((acl.ControlFlags & ControlFlags.DiscretionaryAclProtected) == 0 || acl.DiscretionaryAcl is null) throw new InvalidOperationException();
            string[] broadSids = ["S-1-1-0", "S-1-5-11", "S-1-5-32-545", "S-1-5-7", "S-1-5-32-546"];
            if (acl.Owner is null || broadSids.Contains(acl.Owner.Value)) throw new InvalidOperationException();
            foreach (GenericAce ace in acl.DiscretionaryAcl)
            {
                if ((ace.AceFlags & AceFlags.Inherited) != 0) throw new InvalidOperationException();
                if (ace is not QualifiedAce qualified) throw new InvalidOperationException();
                if (qualified.AceQualifier == AceQualifier.AccessAllowed && qualified.AccessMask != 0 &&
                    broadSids.Contains(qualified.SecurityIdentifier.Value)) throw new InvalidOperationException();
            }
        }
        finally { LocalFree(descriptor); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint length, uint flags);
    [DllImport("advapi32.dll")]
    private static extern uint GetSecurityInfo(SafeFileHandle handle, uint type, uint requested, out IntPtr owner, out IntPtr group, out IntPtr dacl, out IntPtr sacl, out IntPtr descriptor);
    [DllImport("advapi32.dll")]
    private static extern uint GetSecurityDescriptorLength(IntPtr descriptor);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}
