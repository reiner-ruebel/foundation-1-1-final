using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>Mechanical helpers; component boundaries redact their failures.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsHeldFileNative
{
    internal static bool CanonicalPath(string? path)
    {
        try
        {
            if (path is null || path.Length is < 4 or > 512 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
                path.Contains('/') || path[3..].Contains(':') || !Path.IsPathFullyQualified(path) ||
                Path.GetFullPath(path) != path || Path.TrimEndingDirectorySeparator(path) != path) return false;
            foreach (string component in path[3..].Split('\\'))
            {
                if (component.Length == 0 || component.EndsWith('.') || component.EndsWith(' ') ||
                    component.Any(c => c < 32 || "<>\"|?*".Contains(c))) return false;
                string name = component.Split('.')[0].ToUpperInvariant();
                if (name is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                    (name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal) || name.StartsWith("LPT", StringComparison.Ordinal)) &&
                        (name[3] is >= '1' and <= '9' or '\u00B9' or '\u00B2' or '\u00B3'))) return false;
            }
            return true;
        }
        catch { return false; }
    }

    internal static FileInformation ReadInformation(SafeFileHandle handle, bool directory)
    {
        if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var value) ||
            (value.Attributes & 0x410) != (directory ? 0x10u : 0u)) throw new InvalidOperationException("held-file-security-rejected");
        return value;
    }

    internal static RawSecurityDescriptor ReadSecurity(SafeFileHandle handle)
    {
        IntPtr descriptor = IntPtr.Zero;
        try
        {
            if (GetSecurityInfo(handle, 1, 5, out _, out _, out _, out _, out descriptor) != 0 || descriptor == IntPtr.Zero)
                throw new InvalidOperationException("held-file-security-rejected");
            uint length = GetSecurityDescriptorLength(descriptor);
            if (length is < 20 or > 65536) throw new InvalidOperationException("held-file-security-rejected");
            byte[] bytes = new byte[(int)length]; Marshal.Copy(descriptor, bytes, 0, bytes.Length);
            return new(bytes, 0);
        }
        finally { if (descriptor != IntPtr.Zero) LocalFree(descriptor); }
    }

    internal static WindowsHeldAncestor ReadAncestor(string path, SafeFileHandle handle, RawSecurityDescriptor security)
    {
        var finalPath = new StringBuilder(1024);
        uint length = GetFinalPathNameByHandleW(handle, finalPath, (uint)finalPath.Capacity, 1); // VOLUME_NAME_GUID
        string value = finalPath.ToString();
        var fileSystem = new StringBuilder(32);
        if (length == 0 || length >= finalPath.Capacity || !value.StartsWith(@"\\?\Volume{", StringComparison.Ordinal) ||
            value.Length < 49 || value[47] != '}' || value[48] != '\\' ||
            !Guid.TryParseExact(value.Substring(11, 36), "D", out var volume) || volume == Guid.Empty ||
            !GetVolumeInformationByHandleW(handle, IntPtr.Zero, 0, out uint serial, out _, out _, fileSystem,
                (uint)fileSystem.Capacity) || fileSystem.Length == 0)
            throw new InvalidOperationException("held-file-volume-rejected");
        return new(path, security, volume, serial, fileSystem.ToString());
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FileInformation
    {
        internal uint Attributes;
        internal System.Runtime.InteropServices.ComTypes.FILETIME CreationTime, LastAccessTime, LastWriteTime;
        internal uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation value);
    [DllImport("kernel32.dll", SetLastError = true)]
    internal static extern uint GetFileType(SafeFileHandle file);
    [DllImport("advapi32.dll")]
    private static extern uint GetSecurityInfo(SafeFileHandle file, uint objectType, uint securityInformation,
        out IntPtr owner, out IntPtr group, out IntPtr dacl, out IntPtr sacl, out IntPtr descriptor);
    [DllImport("advapi32.dll")]
    private static extern uint GetSecurityDescriptorLength(IntPtr descriptor);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint length, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumeInformationByHandleW(SafeFileHandle file, IntPtr volumeName, uint volumeNameLength,
        out uint serial, out uint maximumComponentLength, out uint flags, StringBuilder fileSystemName, uint fileSystemNameLength);
}
