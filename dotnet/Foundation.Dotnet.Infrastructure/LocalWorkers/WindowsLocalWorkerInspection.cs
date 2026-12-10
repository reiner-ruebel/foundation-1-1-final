using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text.Json.Serialization;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>Trusted host configuration, never populated from a browser request.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsLocalWorkerInspectionOptions
{
    [JsonIgnore] public string MainName { get; }
    [JsonIgnore] public string CallbackPrefix { get; }
    [JsonIgnore] public SecurityIdentifier CallerSid { get; }
    [JsonIgnore] public SecurityIdentifier WorkerSid { get; }
    [JsonIgnore] public TimeSpan Timeout { get; }
    [JsonIgnore] public bool RequirePeerHandleIsolation { get; }

    public WindowsLocalWorkerInspectionOptions(string mainName, string callbackPrefix,
        SecurityIdentifier callerSid, SecurityIdentifier workerSid, TimeSpan timeout, bool requirePeerHandleIsolation = false)
    {
        if (!ValidLiteral(mainName) || !ValidLiteral(callbackPrefix) || !callbackPrefix.EndsWith('-') ||
            callerSid is null || workerSid is null || timeout <= TimeSpan.Zero || timeout > TimeSpan.FromSeconds(30))
            throw new ArgumentException("local-worker-inspection-options-rejected");
        MainName = mainName; CallbackPrefix = callbackPrefix;
        CallerSid = callerSid; WorkerSid = workerSid; Timeout = timeout;
        RequirePeerHandleIsolation = requirePeerHandleIsolation;
    }

    private static bool ValidLiteral(string? value) => value is { Length: > 0 and <= 128 } &&
        value.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    public override string ToString() => nameof(WindowsLocalWorkerInspectionOptions);
}

/// <summary>Inspection observation only, never an action or bearer permit.</summary>
public sealed record LocalWorkerInspectionResult(bool Succeeded, bool SenderAccountVerified,
    bool DistinctSenderAccountsVerified, string DiagnosticCode, string LastStage,
    bool PeerHandleIsolationVerified = false, string PrimaryTokenDuplicationCheck = "NotChecked",
    [property: JsonIgnore] uint PeerProcessId = 0);

/// <summary>
/// One-shot two-channel inspection. No stream, permanent readiness or action
/// handler escapes. Generic same-account fixtures do not establish role separation;
/// a protected application host must bind its actual distinct approved identities.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsLocalWorkerInspection
{
    public static async Task<LocalWorkerInspectionResult> RunCallerAsync(
        WindowsLocalWorkerInspectionOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        CancellationTokenSource? budget = null;
        NamedPipeServerStream? callback = null;
        NamedPipeClientStream? main = null;
        string stage = "Initialize";
        try
        {
            budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(options.Timeout);
            var handshake = LocalWorkerHandshake.CreateApi(options.Timeout);
            stage = "OwnIdentity";
            WindowsLocalWorkerPipeNative.RequireOwnIdentity(options.CallerSid);
            budget.Token.ThrowIfCancellationRequested();
            stage = "CallbackCreate";
            string callbackName = options.CallbackPrefix + handshake.CallbackSuffixHex;
            callback = WindowsLocalWorkerPipeNative.CreateServer(callbackName, options.CallerSid, options.WorkerSid);
            stage = "MainConnect";
            main = await WindowsLocalWorkerPipeNative.ConnectAsync(options.MainName, options.WorkerSid,
                options.CallerSid, budget.Token);
            stage = "HelloWrite";
            await LocalWorkerFrameCodec.WriteAsync(main, handshake.CreateHello(), handshake.Remaining, budget.Token);
            stage = "CallbackAccept";
            await callback.WaitForConnectionAsync(budget.Token);
            stage = "ChallengeRead";
            byte[] challenge = await LocalWorkerFrameCodec.ReadAsync(callback, handshake.Remaining, budget.Token);
            WindowsLocalWorkerPipeNative.RequireSender(callback.SafePipeHandle, options.WorkerSid);
            byte[] echo = handshake.AcceptWorkerChallenge(challenge);
            WindowsLocalWorkerPeerIsolation.Observation? isolation = null;
            if (options.RequirePeerHandleIsolation)
            {
                stage = "PeerIsolation";
                budget.Token.ThrowIfCancellationRequested();
                isolation = WindowsLocalWorkerPeerIsolation.RequireDenied(callback.SafePipeHandle);
                budget.Token.ThrowIfCancellationRequested();
            }
            stage = "EchoWrite";
            await LocalWorkerFrameCodec.WriteAsync(main, echo, handshake.Remaining, budget.Token);
            stage = "ReadyRead";
            byte[] ready = await LocalWorkerFrameCodec.ReadAsync(callback, handshake.Remaining, budget.Token);
            WindowsLocalWorkerPipeNative.RequireSender(callback.SafePipeHandle, options.WorkerSid);
            handshake.AcceptReady(ready);
            if (isolation is not null)
            {
                stage = "PeerIsolationCorrelation";
                WindowsLocalWorkerPeerIsolation.RequireSamePeer(callback.SafePipeHandle, isolation.ProcessId);
            }
            if (!handshake.IsReady) throw new IOException("local-worker-inspection-rejected");
            budget.Token.ThrowIfCancellationRequested();
            return Success(options, isolation);
        }
        catch { return Failure(stage, cancellationToken, budget?.IsCancellationRequested == true); }
        finally { Close(main); Close(callback); budget?.Dispose(); }
    }

    public static async Task<LocalWorkerInspectionResult> RunWorkerAsync(
        WindowsLocalWorkerInspectionOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        CancellationTokenSource? budget = null;
        NamedPipeServerStream? main = null;
        NamedPipeClientStream? callback = null;
        string stage = "Initialize";
        try
        {
            budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(options.Timeout);
            var handshake = LocalWorkerHandshake.CreateWorker(options.Timeout);
            stage = "OwnIdentity";
            WindowsLocalWorkerPipeNative.RequireOwnIdentity(options.WorkerSid);
            budget.Token.ThrowIfCancellationRequested();
            stage = "MainCreate";
            main = WindowsLocalWorkerPipeNative.CreateServer(options.MainName, options.WorkerSid, options.CallerSid);
            stage = "MainAccept";
            await main.WaitForConnectionAsync(budget.Token);
            stage = "HelloRead";
            byte[] hello = await LocalWorkerFrameCodec.ReadAsync(main, handshake.Remaining, budget.Token);
            WindowsLocalWorkerPipeNative.RequireSender(main.SafePipeHandle, options.CallerSid);
            byte[] challenge = handshake.AcceptHello(hello);
            stage = "CallbackConnect";
            callback = await WindowsLocalWorkerPipeNative.ConnectAsync(options.CallbackPrefix + handshake.CallbackSuffixHex,
                options.CallerSid, options.WorkerSid, budget.Token);
            stage = "ChallengeWrite";
            await LocalWorkerFrameCodec.WriteAsync(callback, challenge, handshake.Remaining, budget.Token);
            stage = "EchoRead";
            byte[] echo = await LocalWorkerFrameCodec.ReadAsync(main, handshake.Remaining, budget.Token);
            WindowsLocalWorkerPipeNative.RequireSender(main.SafePipeHandle, options.CallerSid);
            byte[] ready = handshake.AcceptEcho(echo);
            stage = "ReadyWrite";
            await LocalWorkerFrameCodec.WriteAsync(callback, ready, handshake.Remaining, budget.Token);
            if (!handshake.IsReady) throw new IOException("local-worker-inspection-rejected");
            budget.Token.ThrowIfCancellationRequested();
            return Success(options);
        }
        catch { return Failure(stage, cancellationToken, budget?.IsCancellationRequested == true); }
        finally { Close(callback); Close(main); budget?.Dispose(); }
    }

    private static LocalWorkerInspectionResult Success(WindowsLocalWorkerInspectionOptions options,
        WindowsLocalWorkerPeerIsolation.Observation? isolation = null) =>
        new(true, true, !options.CallerSid.Equals(options.WorkerSid), "local-worker-inspection-verified", "Completed",
            isolation is not null, isolation?.PrimaryTokenCheck ?? "NotChecked", isolation?.ProcessId ?? 0);

    private static LocalWorkerInspectionResult Failure(string stage, CancellationToken caller, bool budgetCancelled) =>
        new(false, false, false, caller.IsCancellationRequested ? "local-worker-inspection-cancelled" :
            budgetCancelled ? "local-worker-inspection-timeout" : "local-worker-inspection-rejected", stage);

    private static void Close(IDisposable? stream)
    {
        try { stream?.Dispose(); }
        catch { /* No private native exception escapes the owning inspection method. */ }
    }
}
