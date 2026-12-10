using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>
/// Correlation only, never authentication or a mutation permit. An exclusively
/// owning channel must authenticate the last-read native token, successfully
/// revert and close both connections after any refusal. No public DI consumer.
/// </summary>
internal sealed class LocalWorkerHandshake
{
    internal const int PayloadBytes = 128;
    private enum Phase { ApiNew, ApiAwaitChallenge, ApiAwaitReady, WorkerAwaitHello, WorkerAwaitEcho, Ready, Refused }
    private readonly TimeProvider clock;
    private readonly long started;
    private readonly TimeSpan lifetime;
    private readonly bool api;
    private Phase phase;
    private byte[] session = [], apiChallenge = [], workerChallenge = [], suffix = [];

    private LocalWorkerHandshake(bool api, TimeSpan lifetime, TimeProvider? clock)
    {
        if (lifetime <= TimeSpan.Zero || lifetime > TimeSpan.FromSeconds(30)) throw Rejected();
        this.api = api;
        this.lifetime = lifetime;
        this.clock = clock ?? TimeProvider.System;
        started = this.clock.GetTimestamp();
        phase = api ? Phase.ApiNew : Phase.WorkerAwaitHello;
        if (api)
        {
            session = RandomNonzero(16);
            apiChallenge = RandomNonzero(32);
            suffix = RandomNonzero(32);
            workerChallenge = new byte[32];
        }
    }

    internal static LocalWorkerHandshake CreateApi(TimeSpan lifetime, TimeProvider? clock = null) => new(true, lifetime, clock);
    internal static LocalWorkerHandshake CreateWorker(TimeSpan lifetime, TimeProvider? clock = null) => new(false, lifetime, clock);
    internal bool IsReady => phase == Phase.Ready && Remaining > TimeSpan.Zero;

    internal TimeSpan Remaining
    {
        get
        {
            if (phase == Phase.Refused) throw Rejected();
            TimeSpan elapsed = clock.GetElapsedTime(started);
            if (elapsed < TimeSpan.Zero || elapsed >= lifetime) throw Refuse();
            return lifetime - elapsed;
        }
    }

    // Only a canonical suffix is exposed to the owning native adapter; it
    // reconstructs a compiled fixed local prefix, never accepts a remote path.
    internal string CallbackSuffixHex
    {
        get
        {
            _ = Remaining;
            if (!api && phase is not (Phase.WorkerAwaitEcho or Phase.Ready)) throw Refuse();
            return Convert.ToHexStringLower(suffix);
        }
    }

    internal byte[] CreateHello()
    {
        Require(Phase.ApiNew);
        byte[] result = Frame(1, 1, 0);
        phase = Phase.ApiAwaitChallenge;
        return result;
    }

    internal byte[] AcceptHello(ReadOnlySpan<byte> hello)
    {
        Require(Phase.WorkerAwaitHello);
        if (!HeaderMatches(hello, 1, 1, 0) || IsZero(hello.Slice(16, 16)) ||
            IsZero(hello.Slice(32, 32)) || !IsZero(hello.Slice(64, 32)) || IsZero(hello.Slice(96, 32)))
            throw Refuse();
        session = hello.Slice(16, 16).ToArray();
        apiChallenge = hello.Slice(32, 32).ToArray();
        suffix = hello.Slice(96, 32).ToArray();
        workerChallenge = RandomNonzero(32);
        byte[] result = Frame(2, 2, 0);
        phase = Phase.WorkerAwaitEcho;
        return result;
    }

    internal byte[] AcceptWorkerChallenge(ReadOnlySpan<byte> challenge)
    {
        Require(Phase.ApiAwaitChallenge);
        if (!HeaderMatches(challenge, 2, 2, 0) || IsZero(challenge.Slice(64, 32))) throw Refuse();
        byte[] expected = Frame(2, 2, 0);
        challenge.Slice(64, 32).CopyTo(expected.AsSpan(64, 32));
        if (!CryptographicOperations.FixedTimeEquals(challenge, expected)) throw Refuse();
        workerChallenge = challenge.Slice(64, 32).ToArray();
        byte[] result = Frame(3, 1, 1);
        phase = Phase.ApiAwaitReady;
        return result;
    }

    internal byte[] AcceptEcho(ReadOnlySpan<byte> echo)
    {
        Require(Phase.WorkerAwaitEcho);
        if (!CryptographicOperations.FixedTimeEquals(echo, Frame(3, 1, 1))) throw Refuse();
        byte[] result = Frame(4, 2, 1);
        phase = Phase.Ready;
        return result;
    }

    internal void AcceptReady(ReadOnlySpan<byte> ready)
    {
        Require(Phase.ApiAwaitReady);
        if (!CryptographicOperations.FixedTimeEquals(ready, Frame(4, 2, 1))) throw Refuse();
        phase = Phase.Ready;
    }

    private void Require(Phase required)
    {
        _ = Remaining;
        if (phase != required) throw Refuse();
    }

    private byte[] Frame(byte kind, byte direction, ulong sequence)
    {
        byte[] result = new byte[PayloadBytes];
        "FWC1"u8.CopyTo(result);
        result[4] = kind;
        result[5] = direction;
        BinaryPrimitives.WriteUInt64BigEndian(result.AsSpan(8, 8), sequence);
        session.CopyTo(result, 16);
        apiChallenge.CopyTo(result, 32);
        workerChallenge.CopyTo(result, 64);
        suffix.CopyTo(result, 96);
        return result;
    }

    private static bool HeaderMatches(ReadOnlySpan<byte> frame, byte kind, byte direction, ulong sequence) =>
        frame.Length == PayloadBytes && frame[..4].SequenceEqual("FWC1"u8) && frame[4] == kind &&
        frame[5] == direction && frame[6] == 0 && frame[7] == 0 &&
        BinaryPrimitives.ReadUInt64BigEndian(frame.Slice(8, 8)) == sequence;

    private static bool IsZero(ReadOnlySpan<byte> value) => value.IndexOfAnyExcept((byte)0) < 0;

    private static byte[] RandomNonzero(int length)
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(length);
        if (IsZero(bytes)) throw Rejected();
        return bytes;
    }

    private IOException Refuse()
    {
        phase = Phase.Refused;
        return Rejected();
    }

    private static IOException Rejected() => new("local-worker-handshake-rejected");
    public override string ToString() => nameof(LocalWorkerHandshake);
}
