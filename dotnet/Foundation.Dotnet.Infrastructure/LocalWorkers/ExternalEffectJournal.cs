using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.LocalWorkers;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>
/// Append-only external-effect state on a host-held exclusive file. The host
/// proves path/ACL/owner, immutable unit plan, target quiescence and actual result.
/// Flush(true) requests disk flushing; no power-loss or rollback protection is
/// claimed. Uncertain writes fault this instance without repairing any bytes.
/// Ownership of the stream transfers only after successful CreateNew/OpenExisting.
/// </summary>
public sealed class ExternalEffectJournal : IDisposable
{
    public const long MaximumJournalBytes = 32L * 1024 * 1024;
    private const int HeaderLength = 100, MaximumKeyBytes = 256;
    private const int FixedBodyLength = 105, DigestLength = 32;
    private readonly object gate = new();
    private readonly Stream stream;
    private readonly Action flushDurable;
    private readonly TimeProvider clock;
    private readonly ExternalEffectJournalBinding binding;
    private readonly long maximumBytes;
    private readonly HashSet<string> completedKeys = new(StringComparer.Ordinal);
    private byte[] previousDigest = [];
    private ExternalEffectJournalSnapshot state = new(0, 0, null, null, Guid.Empty, 0);
    private long verifiedLength;
    private bool faulted, disposed;

    private ExternalEffectJournal(Stream stream, Action flushDurable, ExternalEffectJournalBinding binding,
        TimeProvider clock, long maximumBytes)
    {
        ArgumentNullException.ThrowIfNull(stream); ArgumentNullException.ThrowIfNull(flushDurable);
        ArgumentNullException.ThrowIfNull(binding); ArgumentNullException.ThrowIfNull(clock);
        binding.EnsureValid();
        if (!stream.CanRead || !stream.CanWrite || !stream.CanSeek || maximumBytes < HeaderLength ||
            maximumBytes > MaximumJournalBytes) throw Rejected();
        this.stream = stream; this.flushDurable = flushDurable; this.binding = binding;
        this.clock = clock; this.maximumBytes = maximumBytes;
    }

    public static ExternalEffectJournal CreateNew(FileStream verifiedExclusiveFile,
        ExternalEffectJournalBinding binding) => CreateNew(verifiedExclusiveFile,
            () => verifiedExclusiveFile.Flush(flushToDisk: true), binding, TimeProvider.System, MaximumJournalBytes);

    public static ExternalEffectJournal OpenExisting(FileStream verifiedExclusiveFile,
        ExternalEffectJournalBinding binding) => OpenExisting(verifiedExclusiveFile,
            () => verifiedExclusiveFile.Flush(flushToDisk: true), binding, TimeProvider.System, MaximumJournalBytes);

    internal static ExternalEffectJournal CreateNew(Stream stream, Action flushDurable,
        ExternalEffectJournalBinding binding, TimeProvider clock, long maximumBytes)
    {
        var journal = new ExternalEffectJournal(stream, flushDurable, binding, clock, maximumBytes);
        try { if (stream.Length != 0 || stream.Position != 0) throw Rejected(); }
        catch { throw Rejected(); }
        byte[] header = journal.Header();
        journal.WriteDurable(header);
        journal.previousDigest = header[^DigestLength..];
        return journal;
    }

    internal static ExternalEffectJournal OpenExisting(Stream stream, Action flushDurable,
        ExternalEffectJournalBinding binding, TimeProvider clock, long maximumBytes)
    {
        var journal = new ExternalEffectJournal(stream, flushDurable, binding, clock, maximumBytes);
        try { journal.ReadExisting(); }
        catch { throw Rejected(); }
        return journal;
    }

    public bool IsFaulted { get { lock (gate) return faulted; } }
    public ExternalEffectJournalSnapshot Snapshot { get { lock (gate) { RequireUsable(); return state; } } }

    public ExternalEffectPending Begin(BackgroundOperationLeasePermit permit, long unitOrdinal)
    {
        lock (gate)
        {
            RequireUsable();
            if (permit is null || permit.Step is null) throw Rejected();
            try { permit.Step.EnsureValid(); }
            catch (ArgumentException) { throw Rejected(); }
            if (permit.OperationId != binding.OperationId || permit.Step.CohortId != binding.CohortId ||
                permit.IntentSha256 != binding.IntentSha256 || permit.LeaseIdentity == Guid.Empty ||
                permit.LeaseAttempt < 1 || permit.EffectKey != $"operation:{binding.OperationId:N}:{permit.Step.EffectName}" ||
                permit.Step.ExpectedStateRevision != state.Revision || state.Pending is not null ||
                unitOrdinal != state.NextUnitOrdinal || unitOrdinal < 0 || unitOrdinal == long.MaxValue ||
                state.Revision > long.MaxValue - 2 || completedKeys.Contains(permit.EffectKey) ||
                (state.RetryEffectKey is not null && state.RetryEffectKey != permit.EffectKey) ||
                !ValidNextLease(permit.LeaseIdentity, permit.LeaseAttempt)) throw Rejected();
            RequireLivePermit(permit);
            var pending = new ExternalEffectPending(state.Revision + 1, unitOrdinal, permit.EffectKey,
                permit.LeaseIdentity, permit.LeaseAttempt);
            byte[] record = Encode(1, pending.BeginRevision, pending, new byte[DigestLength]);
            // No other append is allowed while pending, so reserve its exact
            // same-size outcome frame before accepting a begin.
            if (record.Length > (maximumBytes - verifiedLength) / 2) throw Rejected();
            Append(record);
            state = state with {Revision = pending.BeginRevision, Pending = pending,
                HighestLeaseIdentity = pending.LeaseIdentity, HighestLeaseAttempt = pending.LeaseAttempt};
            // If flushing used the remaining lifetime, retain the known pending
            // record and refuse the effect. The host must reconcile NotApplied.
            RequireLivePermit(permit);
            return pending;
        }
    }

    public void ReconcileVerified(ExternalEffectReconciliation evidence)
    {
        lock (gate)
        {
            RequireUsable();
            if (evidence is null || evidence.Pending is null || evidence.Pending != state.Pending ||
                !evidence.InvocationQuiescent || !Enum.IsDefined(evidence.Outcome) ||
                !ExternalEffectJournalBinding.ValidSha256(evidence.EvidenceSha256) ||
                state.Revision == long.MaxValue) throw Rejected();
            byte kind = evidence.Outcome == ExternalEffectVerifiedOutcome.Completed ? (byte)2 : (byte)3;
            byte[] record = Encode(kind, state.Revision + 1, evidence.Pending, Convert.FromHexString(evidence.EvidenceSha256));
            if (record.Length > maximumBytes - verifiedLength) throw Rejected();
            Append(record);
            ApplyOutcome(evidence.Pending, kind, state.Revision + 1);
        }
    }

    private void RequireLivePermit(BackgroundOperationLeasePermit permit)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        if (permit.IssuedAtUtc.Kind != DateTimeKind.Utc || permit.ExpiresAtUtc.Kind != DateTimeKind.Utc ||
            permit.IssuedAtUtc > now || permit.ExpiresAtUtc <= now || permit.ExpiresAtUtc <= permit.IssuedAtUtc ||
            permit.ExpiresAtUtc - permit.IssuedAtUtc > permit.Step.Lifetime) throw Rejected();
    }

    private bool ValidNextLease(Guid identity, int attempt) => attempt >= state.HighestLeaseAttempt &&
        (state.HighestLeaseAttempt == 0 || (attempt == state.HighestLeaseAttempt
            ? identity == state.HighestLeaseIdentity : identity != state.HighestLeaseIdentity));

    private byte[] Header()
    {
        byte[] header = new byte[HeaderLength];
        "FEJ1"u8.CopyTo(header);
        binding.OperationId.TryWriteBytes(header.AsSpan(4, 16), bigEndian: true, out _);
        binding.CohortId.TryWriteBytes(header.AsSpan(20, 16), bigEndian: true, out _);
        Convert.FromHexString(binding.IntentSha256).CopyTo(header, 36);
        SHA256.HashData(header.AsSpan(0, 68)).CopyTo(header, 68);
        return header;
    }

    private byte[] Encode(byte kind, long revision, ExternalEffectPending pending, byte[] evidence)
    {
        byte[] key = KeyBytes(pending.EffectKey);
        int bodyLength = FixedBodyLength + key.Length;
        byte[] record = new byte[4 + bodyLength + DigestLength];
        BinaryPrimitives.WriteInt32BigEndian(record, bodyLength + DigestLength);
        previousDigest.CopyTo(record, 4);
        BinaryPrimitives.WriteInt64BigEndian(record.AsSpan(36, 8), revision);
        record[44] = kind;
        BinaryPrimitives.WriteInt64BigEndian(record.AsSpan(45, 8), pending.UnitOrdinal);
        pending.LeaseIdentity.TryWriteBytes(record.AsSpan(53, 16), bigEndian: true, out _);
        BinaryPrimitives.WriteInt32BigEndian(record.AsSpan(69, 4), pending.LeaseAttempt);
        BinaryPrimitives.WriteInt32BigEndian(record.AsSpan(73, 4), key.Length);
        key.CopyTo(record, 77);
        evidence.CopyTo(record, 77 + key.Length);
        SHA256.HashData(record.AsSpan(4, bodyLength)).CopyTo(record, 4 + bodyLength);
        return record;
    }

    private static byte[] KeyBytes(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length > MaximumKeyBytes ||
            key.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ':' and not '.' and not '_' and not '-')) throw Rejected();
        return Encoding.ASCII.GetBytes(key);
    }

    private void ReadExisting()
    {
        if (stream.Length < HeaderLength || stream.Length > maximumBytes) throw Rejected();
        stream.Position = 0;
        byte[] header = new byte[HeaderLength]; stream.ReadExactly(header);
        if (!header.AsSpan().SequenceEqual(Header())) throw Rejected();
        previousDigest = header[^DigestLength..];
        Span<byte> size = stackalloc byte[4];
        while (stream.Position < stream.Length)
        {
            stream.ReadExactly(size);
            int length = BinaryPrimitives.ReadInt32BigEndian(size);
            if (length <= FixedBodyLength + DigestLength || length > FixedBodyLength + MaximumKeyBytes + DigestLength ||
                length > stream.Length - stream.Position) throw Rejected();
            byte[] record = new byte[length]; stream.ReadExactly(record);
            int bodyLength = length - DigestLength;
            if (!record.AsSpan(0, DigestLength).SequenceEqual(previousDigest) ||
                !SHA256.HashData(record.AsSpan(0, bodyLength)).AsSpan().SequenceEqual(record.AsSpan(bodyLength))) throw Rejected();
            long revision = BinaryPrimitives.ReadInt64BigEndian(record.AsSpan(32, 8));
            byte kind = record[40];
            long ordinal = BinaryPrimitives.ReadInt64BigEndian(record.AsSpan(41, 8));
            var lease = new Guid(record.AsSpan(49, 16), bigEndian: true);
            int attempt = BinaryPrimitives.ReadInt32BigEndian(record.AsSpan(65, 4));
            int keyLength = BinaryPrimitives.ReadInt32BigEndian(record.AsSpan(69, 4));
            if (keyLength <= 0 || keyLength > MaximumKeyBytes || bodyLength != FixedBodyLength + keyLength ||
                state.Revision == long.MaxValue || revision != state.Revision + 1) throw Rejected();
            var keySpan = record.AsSpan(73, keyLength);
            if (keySpan.ContainsAnyInRange((byte)128, byte.MaxValue)) throw Rejected();
            string key = Encoding.ASCII.GetString(keySpan); KeyBytes(key);
            string prefix = $"operation:{binding.OperationId:N}:";
            if (!key.StartsWith(prefix, StringComparison.Ordinal) || key.Length == prefix.Length ||
                key[prefix.Length..].Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '.' and not '_' and not '-') ||
                key.Length - prefix.Length > 128) throw Rejected();
            var evidence = record.AsSpan(73 + keyLength, DigestLength);
            if (kind == 1)
            {
                if (state.Pending is not null || ordinal < 0 || ordinal != state.NextUnitOrdinal || ordinal == long.MaxValue ||
                    revision == long.MaxValue || lease == Guid.Empty || attempt < 1 || !ValidNextLease(lease, attempt) ||
                    completedKeys.Contains(key) || (state.RetryEffectKey is not null && state.RetryEffectKey != key) ||
                    evidence.ContainsAnyExcept((byte)0) ||
                    4 + length > maximumBytes - stream.Position) throw Rejected();
                state = state with {Revision = revision, Pending = new(revision, ordinal, key, lease, attempt),
                    HighestLeaseIdentity = lease, HighestLeaseAttempt = attempt};
            }
            else if (kind is 2 or 3)
            {
                var pending = state.Pending;
                if (pending is null || pending.UnitOrdinal != ordinal || pending.EffectKey != key ||
                    pending.LeaseIdentity != lease || pending.LeaseAttempt != attempt) throw Rejected();
                ApplyOutcome(pending, kind, revision);
            }
            else throw Rejected();
            previousDigest = record[^DigestLength..];
        }
        verifiedLength = stream.Length;
    }

    private void ApplyOutcome(ExternalEffectPending pending, byte kind, long revision)
    {
        if (kind == 2) completedKeys.Add(pending.EffectKey);
        state = state with {Revision = revision, Pending = null,
            NextUnitOrdinal = kind == 2 ? checked(pending.UnitOrdinal + 1) : pending.UnitOrdinal,
            RetryEffectKey = kind == 3 ? pending.EffectKey : null};
    }

    private void Append(byte[] record)
    {
        WriteDurable(record);
        previousDigest = record[^DigestLength..];
    }

    private void WriteDurable(byte[] bytes)
    {
        try
        {
            long expectedLength = checked(stream.Length + bytes.Length);
            stream.Position = stream.Length;
            stream.Write(bytes);
            flushDurable();
            if (stream.Length != expectedLength) throw Rejected();
            verifiedLength = expectedLength;
        }
        catch
        {
            faulted = true;
            throw new IOException("effect-journal-write-unverified");
        }
    }

    private void RequireUsable()
    {
        if (disposed || faulted) throw Rejected();
        try
        {
            if (stream.Length != verifiedLength) throw Rejected();
        }
        catch
        {
            faulted = true;
            throw new IOException("effect-journal-readback-unverified");
        }
    }
    private static InvalidOperationException Rejected() => new("effect-journal-rejected");
    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            try { stream.Dispose(); }
            catch
            {
                faulted = true;
                throw new IOException("effect-journal-close-unverified");
            }
        }
    }
    public override string ToString() => nameof(ExternalEffectJournal);
}
