using System.IO.Pipes;
using System.Runtime.Versioning;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>
/// One bounded application exchange after the existing two-channel identity handshake.
/// This is transport only: the host owns authorization, intent validation and durable effects.
/// A failed exchange is never resent. Status reconciliation is a separate host request.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsLocalWorkerExchange
{
    public static async Task<byte[]> CallAsync(WindowsLocalWorkerInspectionOptions options,
        ReadOnlyMemory<byte> request, CancellationToken cancellationToken = default)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(options.Timeout);
        WindowsLocalWorkerPipeNative.RequireOwnIdentity(options.CallerSid);
        var handshake = LocalWorkerHandshake.CreateApi(options.Timeout);
        using var callback = WindowsLocalWorkerPipeNative.CreateServer(options.CallbackPrefix + handshake.CallbackSuffixHex, options.CallerSid, options.WorkerSid);
        using var main = await WindowsLocalWorkerPipeNative.ConnectAsync(options.MainName, options.WorkerSid, options.CallerSid, budget.Token);
        await LocalWorkerFrameCodec.WriteAsync(main, handshake.CreateHello(), handshake.Remaining, budget.Token);
        await callback.WaitForConnectionAsync(budget.Token);
        byte[] challenge = await LocalWorkerFrameCodec.ReadAsync(callback, handshake.Remaining, budget.Token);
        WindowsLocalWorkerPipeNative.RequireSender(callback.SafePipeHandle, options.WorkerSid);
        WindowsLocalWorkerPeerIsolation.Observation? isolation = options.RequirePeerHandleIsolation
            ? WindowsLocalWorkerPeerIsolation.RequireDenied(callback.SafePipeHandle) : null;
        await LocalWorkerFrameCodec.WriteAsync(main, handshake.AcceptWorkerChallenge(challenge), handshake.Remaining, budget.Token);
        byte[] ready = await LocalWorkerFrameCodec.ReadAsync(callback, handshake.Remaining, budget.Token);
        WindowsLocalWorkerPipeNative.RequireSender(callback.SafePipeHandle, options.WorkerSid);
        handshake.AcceptReady(ready);
        if (!handshake.IsReady) throw new IOException("local-worker-exchange-rejected");
        if (isolation is not null) WindowsLocalWorkerPeerIsolation.RequireSamePeer(callback.SafePipeHandle, isolation.ProcessId);
        await LocalWorkerFrameCodec.WriteAsync(main, request, handshake.Remaining, budget.Token);
        byte[] reply = await LocalWorkerFrameCodec.ReadAsync(callback, handshake.Remaining, budget.Token);
        WindowsLocalWorkerPipeNative.RequireSender(callback.SafePipeHandle, options.WorkerSid);
        if (isolation is not null) WindowsLocalWorkerPeerIsolation.RequireSamePeer(callback.SafePipeHandle, isolation.ProcessId);
        return reply;
    }

    public static async Task ReceiveOneAsync(WindowsLocalWorkerInspectionOptions options,
        Func<byte[], CancellationToken, Task<byte[]>> handle, CancellationToken cancellationToken = default)
    {
        WindowsLocalWorkerPipeNative.RequireOwnIdentity(options.WorkerSid);
        using var main = WindowsLocalWorkerPipeNative.CreateServer(options.MainName, options.WorkerSid, options.CallerSid);
        // Idle listening is service lifetime, not the short connected-exchange deadline.
        await main.WaitForConnectionAsync(cancellationToken);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(options.Timeout);
        var handshake = LocalWorkerHandshake.CreateWorker(options.Timeout);
        byte[] hello = await LocalWorkerFrameCodec.ReadAsync(main, handshake.Remaining, budget.Token);
        WindowsLocalWorkerPipeNative.RequireSender(main.SafePipeHandle, options.CallerSid);
        byte[] challenge = handshake.AcceptHello(hello);
        using var callback = await WindowsLocalWorkerPipeNative.ConnectAsync(options.CallbackPrefix + handshake.CallbackSuffixHex, options.CallerSid, options.WorkerSid, budget.Token);
        await LocalWorkerFrameCodec.WriteAsync(callback, challenge, handshake.Remaining, budget.Token);
        byte[] echo = await LocalWorkerFrameCodec.ReadAsync(main, handshake.Remaining, budget.Token);
        WindowsLocalWorkerPipeNative.RequireSender(main.SafePipeHandle, options.CallerSid);
        await LocalWorkerFrameCodec.WriteAsync(callback, handshake.AcceptEcho(echo), handshake.Remaining, budget.Token);
        if (!handshake.IsReady) throw new IOException("local-worker-exchange-rejected");
        byte[] request = await LocalWorkerFrameCodec.ReadAsync(main, handshake.Remaining, budget.Token);
        WindowsLocalWorkerPipeNative.RequireSender(main.SafePipeHandle, options.CallerSid);
        byte[] reply = await handle(request, budget.Token);
        WindowsLocalWorkerPipeNative.RequireOwnIdentity(options.WorkerSid);
        await LocalWorkerFrameCodec.WriteAsync(callback, reply, handshake.Remaining, budget.Token);
    }
}
