using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Serialization;
using Foundation.Dotnet.Application.LocalWorkers;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>Trusted host configuration only; never populated from a command.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsJournalFileOptions
{
    [JsonIgnore] public string RootPath { get; }
    [JsonIgnore] public SecurityIdentifier RootOwner { get; }
    [JsonIgnore] public SecurityIdentifier Writer { get; }
    [JsonIgnore] internal Action<string, RawSecurityDescriptor>? ValidateAncestor { get; }
    [JsonIgnore] internal Action<IReadOnlyList<WindowsHeldAncestor>>? ValidateHeldAncestors { get; }

    public WindowsJournalFileOptions(string rootPath, SecurityIdentifier rootOwner, SecurityIdentifier writer,
        Action<string, RawSecurityDescriptor> validateAncestor)
        : this(rootPath, rootOwner, writer, validateAncestor, null) { }

    public static WindowsJournalFileOptions ForHeldAncestors(string rootPath, SecurityIdentifier rootOwner,
        SecurityIdentifier writer, Action<IReadOnlyList<WindowsHeldAncestor>> validateHeldAncestors) =>
        new(rootPath, rootOwner, writer, null, validateHeldAncestors);

    private WindowsJournalFileOptions(string rootPath, SecurityIdentifier rootOwner, SecurityIdentifier writer,
        Action<string, RawSecurityDescriptor>? validateAncestor,
        Action<IReadOnlyList<WindowsHeldAncestor>>? validateHeldAncestors)
    {
        if (rootOwner is null || writer is null || (validateAncestor is null) == (validateHeldAncestors is null) ||
            !WindowsHeldFileNative.CanonicalPath(rootPath) ||
            writer.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
            writer.IsWellKnown(WellKnownSidType.LocalSystemSid)) throw WindowsJournalFile.Rejected();
        RootPath = rootPath; RootOwner = rootOwner; Writer = writer; ValidateAncestor = validateAncestor;
        ValidateHeldAncestors = validateHeldAncestors;
    }
    public override string ToString() => nameof(WindowsJournalFileOptions);
}

/// <summary>
/// Holds plain ancestor handles and one exclusive journal file. Same-handle ACL
/// observations do not freeze security against trusted administrators/writers.
/// Host policy establishes ancestor trust; no default policy or registration.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsJournalFile : IDisposable
{
    [JsonIgnore] public ExternalEffectJournal Journal { get; }
    private readonly List<SafeFileHandle> parents;
    private readonly object gate = new();
    private bool disposed;
    private WindowsJournalFile(ExternalEffectJournal journal, List<SafeFileHandle> parents) { Journal = journal; this.parents = parents; }

    public static WindowsJournalFile CreateNew(WindowsJournalFileOptions options, Guid journalId,
        ExternalEffectJournalBinding binding) => Open(options, journalId, binding, true);
    public static WindowsJournalFile OpenExisting(WindowsJournalFileOptions options, Guid journalId,
        ExternalEffectJournalBinding binding) => Open(options, journalId, binding, false);

    private static WindowsJournalFile Open(WindowsJournalFileOptions options, Guid id, ExternalEffectJournalBinding binding, bool create)
    {
        var parents = new List<SafeFileHandle>();
        SafeFileHandle? leaf = null;
        FileStream? file = null;
        try
        {
            if (options is null || binding is null || id == Guid.Empty || binding.CohortId != id || !OperatingSystem.IsWindows()) throw Rejected();
            binding.EnsureValid();
            WindowsLocalWorkerPipeNative.RequireOwnIdentity(options.Writer);
            string drive = Path.GetPathRoot(options.RootPath)!;
            if (new DriveInfo(drive).DriveType != DriveType.Fixed) throw Rejected();
            var paths = new Stack<string>();
            for (string? path = options.RootPath; path is not null; path = Path.GetDirectoryName(path)) paths.Push(path);
            uint rootVolume = 0;
            var observations = new List<WindowsHeldAncestor>();
            while (paths.TryPop(out string? path))
            {
                // FILE_TRAVERSE participates in the sharing check. Attribute/
                // control-only opens do not; listing permission is unnecessary.
                var handle = WindowsHeldFileNative.CreateFileW(path, 0x200A0, 1, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
                parents.Add(handle);
                var information = WindowsHeldFileNative.ReadInformation(handle, directory: true);
                var security = WindowsHeldFileNative.ReadSecurity(handle);
                if (path == options.RootPath)
                {
                    ValidateAcl(security, options.RootOwner, options.Writer, directory: true);
                    rootVolume = information.VolumeSerialNumber;
                }
                if (options.ValidateHeldAncestors is not null)
                    observations.Add(WindowsHeldFileNative.ReadAncestor(path, handle, security));
                else options.ValidateAncestor!(path, security);
            }
            options.ValidateHeldAncestors?.Invoke(observations.AsReadOnly());
            string target = Path.Combine(options.RootPath, "effect-" + id.ToString("N") + ".journal");
            // GENERIC_READ/WRITE, share NONE, CREATE_NEW/OPEN_EXISTING,
            // WRITE_THROUGH/OPEN_REPARSE_POINT/BACKUP_SEMANTICS. Never truncate.
            leaf = WindowsHeldFileNative.CreateFileW(target, 0xC0000000, 0, IntPtr.Zero, create ? 1u : 3u, 0x82200000, IntPtr.Zero);
            var fileInfo = WindowsHeldFileNative.ReadInformation(leaf, directory: false);
            if (WindowsHeldFileNative.GetFileType(leaf) != 1 || fileInfo.NumberOfLinks != 1 || fileInfo.VolumeSerialNumber != rootVolume) throw Rejected();
            ValidateAcl(WindowsHeldFileNative.ReadSecurity(leaf), options.Writer, options.Writer, directory: false);
            file = new FileStream(leaf, FileAccess.ReadWrite, 4096, isAsync: false);
            leaf = null; // Stream owns the same verified handle from this point.
            var journal = create ? ExternalEffectJournal.CreateNew(file, binding) : ExternalEffectJournal.OpenExisting(file, binding);
            file = null; // Journal owns the stream; this outer lease retains ancestors.
            return new(journal, parents);
        }
        catch
        {
            // Preserve any freshly created leaf; partial state needs inspection.
            leaf?.Dispose();
            try { file?.Dispose(); } catch { /* Fixed refusal below; never retry close. */ }
            for (int i = parents.Count - 1; i >= 0; i--) parents[i].Dispose();
            throw Rejected();
        }
    }

    internal static void ValidateAcl(RawSecurityDescriptor descriptor, SecurityIdentifier owner,
        SecurityIdentifier writer, bool directory)
    {
        if (descriptor.Owner != owner || descriptor.DiscretionaryAcl is not { Count: 3 } acl ||
            !descriptor.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclPresent) ||
            descriptor.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclProtected) != directory) throw Rejected();
        var required = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["S-1-5-18"] = 0x1F01FF, ["S-1-5-32-544"] = 0x1F01FF, [writer.Value] = 0x1301BF
        };
        if (required.Count != 3) throw Rejected();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var flags = directory ? AceFlags.ObjectInherit | AceFlags.ContainerInherit : AceFlags.Inherited;
        foreach (GenericAce item in acl)
            if (item is not CommonAce ace || ace.IsCallback || ace.OpaqueLength != 0 || ace.AceQualifier != AceQualifier.AccessAllowed ||
                ace.AceFlags != flags || !required.TryGetValue(ace.SecurityIdentifier.Value, out int mask) ||
                ace.AccessMask != mask || !seen.Add(ace.SecurityIdentifier.Value)) throw Rejected();
    }

    internal static InvalidOperationException Rejected() => new("journal-file-security-rejected");
    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            bool closeUnverified = false;
            try { Journal.Dispose(); }
            catch { closeUnverified = true; }
            finally { for (int i = parents.Count - 1; i >= 0; i--) parents[i].Dispose(); }
            if (closeUnverified) throw new IOException("journal-file-close-unverified");
        }
    }
    public override string ToString() => nameof(WindowsJournalFile);

}
