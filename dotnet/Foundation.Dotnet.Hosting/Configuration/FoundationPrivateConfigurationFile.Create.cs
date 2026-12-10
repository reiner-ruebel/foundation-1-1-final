using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Hosting.Configuration;

public static partial class FoundationPrivateConfigurationFile
{
    public static void CreateCurrentAccountOnly(string path, string privateDirectory, IEnumerable<string> excludedRoots, string document)
    {
        var handles = new List<SafeFileHandle>();
        try
        {
            if (!OperatingSystem.IsWindows()) throw new InvalidOperationException();
            var bytes = new UTF8Encoding(false, true).GetBytes(document);
            if (bytes.Length > MaximumBytes) throw new InvalidOperationException();
            var file = Canonical(path);
            var directory = Canonical(privateDirectory);
            if (!string.Equals(Path.GetDirectoryName(file), directory, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException();
            var excluded = excludedRoots.Select(root => PinDirectory(Canonical(root), false, handles)).ToArray();
            var privatePath = PinDirectory(directory, true, handles);
            if (excluded.Any(root => Within(privatePath, root) || Within(root, privatePath))) throw new InvalidOperationException();
            var account = WindowsIdentity.GetCurrent().User!;
            VerifyCurrentAccount(handles[^1], account);
            var security = new FileSecurity();
            security.SetOwner(account);
            security.SetAccessRuleProtection(true, false);
            security.AddAccessRule(new FileSystemAccessRule(account, FileSystemRights.FullControl, AccessControlType.Allow));
            using var output = new FileInfo(file).Create(FileMode.CreateNew,
                FileSystemRights.ReadData | FileSystemRights.WriteData | FileSystemRights.ReadPermissions,
                FileShare.None, 4096, FileOptions.WriteThrough, security);
            Verify(output.SafeFileHandle, file, false);
            VerifyCurrentAccount(output.SafeFileHandle, account);
            output.Write(bytes);
            output.Flush(flushToDisk: true);
            output.Position = 0;
            if (!ReadBounded(output).AsSpan().SequenceEqual(bytes)) throw new InvalidOperationException();
            Verify(output.SafeFileHandle, file, false);
            VerifyCurrentAccount(output.SafeFileHandle, account);
            VerifyCurrentAccount(handles[^1], account);
        }
        catch { throw new InvalidOperationException("Private configuration creation rejected; preserve any private output and reconcile before retrying."); }
        finally { foreach (var handle in handles) handle.Dispose(); }
    }

    private static void VerifyCurrentAccount(SafeFileHandle handle, SecurityIdentifier account)
    {
        VerifyPrivateAcl(handle);
        if (GetSecurityInfo(handle, 1, 0x5, out _, out _, out _, out _, out var descriptor) != 0) throw new InvalidOperationException();
        try
        {
            var bytes = new byte[GetSecurityDescriptorLength(descriptor)];
            System.Runtime.InteropServices.Marshal.Copy(descriptor, bytes, 0, bytes.Length);
            var security = new RawSecurityDescriptor(bytes, 0);
            if (security.Owner != account) throw new InvalidOperationException();
            var allowed = 0;
            foreach (GenericAce ace in security.DiscretionaryAcl!)
            {
                if (ace is not QualifiedAce entry || entry.AceQualifier != AceQualifier.AccessAllowed ||
                    entry.SecurityIdentifier != account || entry.IsCallback) throw new InvalidOperationException();
                if ((entry.AceFlags & AceFlags.InheritOnly) == 0) allowed |= entry.AccessMask;
            }
            if ((allowed & (int)FileSystemRights.FullControl) != (int)FileSystemRights.FullControl) throw new InvalidOperationException();
        }
        finally { LocalFree(descriptor); }
    }
}
