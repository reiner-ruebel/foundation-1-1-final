using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

[SupportedOSPlatform("windows")]
internal static class WindowsLocalWorkerPipeNative
{
    private const int AllAccess = 0x001F01FF;
    private const uint ClientAccess = 0x00120083, Overlapped = 0x40000000, IdentificationSqos = 0x00110000;

    internal static void RequireOwnIdentity(SecurityIdentifier expected)
    {
        if (!NoThreadToken()) throw Rejected();
        using var identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        if (identity.User?.Equals(expected) != true) throw Rejected();
    }

    internal static NamedPipeServerStream CreateServer(string name, SecurityIdentifier owner, SecurityIdentifier client)
    {
        RequireOwnIdentity(owner);
        byte[] bytes = Descriptor(owner, client);
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var attributes = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(), Descriptor = pin.AddrOfPinnedObject(), Inherit = 0
            };
            var handle = Native.CreateNamedPipeW(@"\\.\pipe\" + name, 3 | Overlapped | 0x00080000,
                8, 1, 4096, 4096, 100, ref attributes);
            if (handle.IsInvalid) { handle.Dispose(); throw Rejected(); }
            try { return new NamedPipeServerStream(PipeDirection.InOut, true, false, handle); }
            catch { handle.Dispose(); throw; }
        }
        finally { pin.Free(); }
    }

    internal static async Task<NamedPipeClientStream> ConnectAsync(string name, SecurityIdentifier owner,
        SecurityIdentifier client, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RequireOwnIdentity(client);
            var handle = Native.CreateFileW(@"\\.\pipe\" + name, ClientAccess, 0, IntPtr.Zero, 3,
                Overlapped | IdentificationSqos, IntPtr.Zero);
            int error = Marshal.GetLastPInvokeError();
            if (handle.IsInvalid)
            {
                handle.Dispose();
                // Retry only absence/busy before any exchange; no partially sent
                // handshake or effect is ever retried on a new connection.
                if (error is not (2 or 231)) throw Rejected();
                await Task.Delay(25, cancellationToken);
                continue;
            }
            try
            {
                VerifyDescriptor(handle, owner, client);
                cancellationToken.ThrowIfCancellationRequested();
                return new NamedPipeClientStream(PipeDirection.InOut, true, true, handle);
            }
            catch { handle.Dispose(); throw; }
        }
    }

    // A connected object's owner/ACL is supplementary provenance only. Sender
    // account authentication is the separate last-read token check below.
    private static void VerifyDescriptor(SafePipeHandle handle, SecurityIdentifier owner, SecurityIdentifier client)
    {
        uint code = Native.GetSecurityInfo(handle, 6, 1 | 4, out _, out _, out _, out _, out var descriptor);
        try
        {
            if (code != 0 || descriptor == IntPtr.Zero) throw Rejected();
            uint length = Native.GetSecurityDescriptorLength(descriptor);
            if (length is < 20 or > 4096) throw Rejected();
            byte[] bytes = new byte[length];
            Marshal.Copy(descriptor, bytes, 0, bytes.Length);
            var actual = new RawSecurityDescriptor(bytes, 0);
            var expected = new RawSecurityDescriptor(Descriptor(owner, client), 0);
            if (actual.Owner?.Equals(owner) != true ||
                !actual.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclProtected) ||
                actual.DiscretionaryAcl is null || expected.DiscretionaryAcl is null ||
                actual.DiscretionaryAcl.BinaryLength != expected.DiscretionaryAcl.BinaryLength) throw Rejected();
            byte[] a = new byte[actual.DiscretionaryAcl.BinaryLength], b = new byte[expected.DiscretionaryAcl.BinaryLength];
            actual.DiscretionaryAcl.GetBinaryForm(a, 0); expected.DiscretionaryAcl.GetBinaryForm(b, 0);
            if (!a.AsSpan().SequenceEqual(b)) throw Rejected();
        }
        finally { if (descriptor != IntPtr.Zero) Native.LocalFree(descriptor); }
    }

    internal static void RequireSender(SafePipeHandle server, SecurityIdentifier expected)
    {
        if (!NoThreadToken() || !Native.ImpersonateNamedPipeClient(server)) throw Rejected();
        try
        {
            if (!Native.OpenThreadToken(Native.GetCurrentThread(), 8, true, out var token))
            { token.Dispose(); throw Rejected(); }
            using (token)
            {
                if (ReadInt(token, 8) != 2 || ReadInt(token, 9) != 1 || !ReadUser(token).Equals(expected))
                    throw Rejected();
            }
        }
        finally
        {
            // No asynchronous/application work under identification. Microsoft
            // requires process shutdown if reversion fails; normal Exit requests
            // no FailFast dump. No continuation or effect may follow this failure.
            if (!Native.RevertToSelf()) Environment.Exit(2);
        }
        if (!NoThreadToken()) throw Rejected();
    }

    private static bool NoThreadToken()
    {
        bool opened = Native.OpenThreadToken(Native.GetCurrentThread(), 8, true, out var token);
        int error = Marshal.GetLastPInvokeError();
        using (token) return !opened && error == 1008;
    }

    private static SecurityIdentifier ReadUser(SafeAccessTokenHandle token)
    {
        Native.GetTokenInformation(token, 1, IntPtr.Zero, 0, out int size);
        if (Marshal.GetLastPInvokeError() != 122 || size is < 8 or > 4096) throw Rejected();
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!Native.GetTokenInformation(token, 1, buffer, size, out int read) || read != size) throw Rejected();
            return new SecurityIdentifier(Marshal.ReadIntPtr(buffer));
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static int ReadInt(SafeAccessTokenHandle token, int tokenClass)
    {
        IntPtr buffer = Marshal.AllocHGlobal(4);
        try
        {
            if (!Native.GetTokenInformation(token, tokenClass, buffer, 4, out int read) || read != 4) throw Rejected();
            return Marshal.ReadInt32(buffer);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static byte[] Descriptor(SecurityIdentifier owner, SecurityIdentifier client)
    {
        var acl = new RawAcl(GenericAcl.AclRevision, 4);
        acl.InsertAce(0, new CommonAce(AceFlags.None, AceQualifier.AccessDenied, AllAccess,
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null), false, null));
        acl.InsertAce(1, new CommonAce(AceFlags.None, AceQualifier.AccessDenied, AllAccess,
            new SecurityIdentifier(WellKnownSidType.AnonymousSid, null), false, null));
        acl.InsertAce(2, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, AllAccess, owner, false, null));
        acl.InsertAce(3, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, (int)ClientAccess, client, false, null));
        var descriptor = new RawSecurityDescriptor(ControlFlags.DiscretionaryAclPresent |
            ControlFlags.DiscretionaryAclProtected, owner, null, null, acl);
        byte[] bytes = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(bytes, 0);
        return bytes;
    }

    private static IOException Rejected() => new("local-worker-peer-rejected");
    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes { public int Length; public IntPtr Descriptor; public int Inherit; }

    private static class Native
    {
        [DllImport("kernel32.dll", ExactSpelling = true)] internal static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        internal static extern SafePipeHandle CreateNamedPipeW(string name, uint mode, uint pipeMode, uint instances,
            uint output, uint input, uint timeout, ref SecurityAttributes attributes);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        internal static extern SafePipeHandle CreateFileW(string name, uint access, uint sharing, IntPtr attributes,
            uint disposition, uint flags, IntPtr template);
        [DllImport("advapi32.dll", ExactSpelling = true)]
        internal static extern uint GetSecurityInfo(SafePipeHandle handle, int objectType, uint info,
            out IntPtr owner, out IntPtr group, out IntPtr dacl, out IntPtr sacl, out IntPtr descriptor);
        [DllImport("advapi32.dll", ExactSpelling = true)] internal static extern uint GetSecurityDescriptorLength(IntPtr descriptor);
        [DllImport("kernel32.dll", ExactSpelling = true)] internal static extern IntPtr LocalFree(IntPtr memory);
        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool ImpersonateNamedPipeClient(SafePipeHandle pipe);
        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool RevertToSelf();
        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenThreadToken(IntPtr thread, uint access, [MarshalAs(UnmanagedType.Bool)] bool self,
            out SafeAccessTokenHandle token);
        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetTokenInformation(SafeAccessTokenHandle token, int tokenClass,
            IntPtr data, int size, out int returned);
    }
}
