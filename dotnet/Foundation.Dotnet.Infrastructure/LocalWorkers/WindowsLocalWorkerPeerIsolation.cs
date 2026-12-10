using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>
/// Read-only individual access probes between authenticated Challenge and Echo.
/// PID correlates the held callback client; it never authenticates an account.
/// Denial is an observation at this instant, not permanent isolation.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsLocalWorkerPeerIsolation
{
    // Individually test create-thread, VM-operation/write, duplicate-handle,
    // create-process(parent), set-quota/information, WRITE_DAC and WRITE_OWNER.
    private static readonly uint[] DangerousProcessRights = [0x2, 0x8, 0x20, 0x40, 0x80, 0x100, 0x200, 0x40000, 0x80000];
    internal sealed record Observation(uint ProcessId, string PrimaryTokenCheck);

    internal static Observation RequireDenied(SafePipeHandle callback)
    {
        uint pid = ClientPid(callback);
        foreach (uint access in DangerousProcessRights)
        {
            using var handle = Native.OpenProcess(access, false, pid);
            int error = Marshal.GetLastPInvokeError();
            if (!handle.IsInvalid || error != 5) throw Rejected();
        }
        string mechanism;
        using (var process = Native.OpenProcess(0x1000, false, pid))
        {
            int error = Marshal.GetLastPInvokeError();
            if (process.IsInvalid)
            {
                if (error != 5) throw Rejected();
                mechanism = "ProcessQueryPrerequisiteDenied";
            }
            else
            {
                bool opened = Native.OpenProcessToken(process, 2, out var token);
                error = Marshal.GetLastPInvokeError();
                using (token)
                    if (opened || error != 5) throw Rejected();
                mechanism = "TokenDuplicateAccessDenied";
            }
        }
        RequireSamePeer(callback, pid);
        return new(pid, mechanism);
    }

    internal static void RequireSamePeer(SafePipeHandle callback, uint expected)
    {
        if (expected == 0 || ClientPid(callback) != expected) throw Rejected();
    }

    private static uint ClientPid(SafePipeHandle callback)
    {
        if (!Native.GetNamedPipeClientProcessId(callback, out uint pid) || pid == 0) throw Rejected();
        return pid;
    }

    private static IOException Rejected() => new("local-worker-peer-isolation-unverified");
    private static class Native
    {
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);
        [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        internal static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);
        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
    }
}
