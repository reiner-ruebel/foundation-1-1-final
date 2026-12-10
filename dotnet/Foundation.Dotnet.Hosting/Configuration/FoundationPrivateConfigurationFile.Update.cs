using System.Security.AccessControl;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Hosting.Configuration;

public sealed record FoundationPrivateConfigurationUpdateResult(bool Changed, bool RecoveryCopyCreated);

public static partial class FoundationPrivateConfigurationFile
{
    public static FoundationPrivateConfigurationUpdateResult Update(string path, string privateDirectory,
        IEnumerable<string> excludedRoots, Func<string, string> transform) => UpdateCore(path, privateDirectory, excludedRoots, transform, null);

    // The last callback is a deterministic concurrency seam for synthetic tests only.
    internal static FoundationPrivateConfigurationUpdateResult UpdateCore(string path, string privateDirectory,
        IEnumerable<string> excludedRoots, Func<string, string> transform, Action? beforeReplace)
    {
        var recoveryMayExist = false;
        var handles = new List<SafeFileHandle>();
        try
        {
            if (!OperatingSystem.IsWindows()) throw new InvalidOperationException();
            var file = Canonical(path);
            var directory = Canonical(privateDirectory);
            if (!string.Equals(Path.GetDirectoryName(file), directory, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException();
            var excluded = excludedRoots.Select(root => PinDirectory(Canonical(root), false, handles)).ToArray();
            var privatePath = PinDirectory(directory, true, handles);
            if (excluded.Any(root => Within(privatePath, root) || Within(root, privatePath))) throw new InvalidOperationException();
            using var originalHandle = Open(file, false, true, allowDeleteSharing: true);
            Verify(originalHandle, file, false);
            VerifyPrivateAcl(originalHandle);
            VerifyPrivateAcl(handles[^1]);
            using var original = new FileStream(originalHandle, FileAccess.Read);
            var previousBytes = ReadBounded(original);
            var previous = new UTF8Encoding(false, true).GetString(previousBytes);
            var updated = transform(previous);
            var updatedBytes = new UTF8Encoding(false, true).GetBytes(updated);
            if (updatedBytes.Length > MaximumBytes) throw new InvalidOperationException();
            Verify(originalHandle, file, false);
            VerifyPrivateAcl(originalHandle);
            VerifyPrivateAcl(handles[^1]);
            if (previousBytes.AsSpan().SequenceEqual(updatedBytes)) return new(false, false);

            var pending = file + ".pending-" + Guid.NewGuid().ToString("N");
            var backup = file + ".recovery-" + Guid.NewGuid().ToString("N");
            var security = new FileSecurity();
            security.SetSecurityDescriptorBinaryForm(original.GetAccessControl().GetSecurityDescriptorBinaryForm(), AccessControlSections.Access);
            security.SetAccessRuleProtection(true, true);
            using (var output = new FileInfo(pending).Create(FileMode.CreateNew,
                FileSystemRights.ReadData | FileSystemRights.WriteData | FileSystemRights.ReadPermissions,
                FileShare.Read | FileShare.Delete, 4096, FileOptions.WriteThrough, security))
            {
                recoveryMayExist = true;
                Verify(output.SafeFileHandle, pending, false);
                VerifyPrivateAcl(output.SafeFileHandle);
                output.Write(updatedBytes);
                output.Flush(flushToDisk: true);
            }

            // ReplaceFile requires exclusive data access to the replacement. Retain a metadata-only
            // handle to verify its identity/name after rename, then verify its actual bytes as well.
            using var pendingIdentity = CreateFileW(pending, 0x20080, 7, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
            if (pendingIdentity.IsInvalid) throw new InvalidOperationException();
            Verify(pendingIdentity, pending, false);
            VerifyPrivateAcl(pendingIdentity);
            Verify(originalHandle, file, false);
            VerifyPrivateAcl(handles[^1]);
            beforeReplace?.Invoke();
            File.Replace(pending, file, backup, ignoreMetadataErrors: false);
            Verify(pendingIdentity, file, false);
            VerifyPrivateAcl(pendingIdentity);

            using var committedHandle = Open(file, false, true);
            Verify(committedHandle, file, false);
            VerifyPrivateAcl(committedHandle);
            using var committed = new FileStream(committedHandle, FileAccess.Read);
            using var backupHandle = Open(backup, false, true);
            Verify(backupHandle, backup, false);
            VerifyPrivateAcl(backupHandle);
            using var recovery = new FileStream(backupHandle, FileAccess.Read);
            if (!ReadBounded(committed).AsSpan().SequenceEqual(updatedBytes) ||
                !ReadBounded(recovery).AsSpan().SequenceEqual(previousBytes)) throw new InvalidOperationException();
            Verify(originalHandle, backup, false);
            VerifyPrivateAcl(handles[^1]);
            return new(true, true);
        }
        catch
        {
            throw new InvalidOperationException(recoveryMayExist
                ? "Private configuration update rejected; preserve and reconcile private recovery files before retrying or restarting."
                : "Private configuration update rejected; check the document, location and permissions.");
        }
        finally { foreach (var handle in handles) handle.Dispose(); }
    }

    private static byte[] ReadBounded(FileStream stream)
    {
        if (stream.Length > MaximumBytes) throw new InvalidOperationException();
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = stream.Read(buffer)) != 0)
        {
            if (memory.Length + count > MaximumBytes) throw new InvalidOperationException();
            memory.Write(buffer, 0, count);
        }
        return memory.ToArray();
    }
}
