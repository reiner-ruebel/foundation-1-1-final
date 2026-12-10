using System.Security.Cryptography;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

/// <summary>
/// Read-only, bounded content. Expectations become verified only at genuine EOF.
/// A consumer must finish reading before using the object in a downstream effect;
/// bytes delivered before a later failure cannot be recalled.
/// </summary>
public sealed class OpaqueArtifactReadStream : Stream
{
    private const int MaximumReadBytes = 65536;
    private readonly Stream inner;
    private readonly long expectedLength;
    private readonly string expectedHash;
    private readonly IncrementalHash hash;
    private readonly byte[] eofProbe = new byte[1];
    private long consumed;
    private int reading;
    private int disposed;
    private bool failed;

    public bool IntegrityVerified { get; private set; }
    public override bool CanRead => Volatile.Read(ref disposed) == 0;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => expectedLength;
    public override long Position { get => consumed; set => throw new NotSupportedException(); }

    public OpaqueArtifactReadStream(Stream inner, long expectedLength, string expectedSha256)
    {
        ArgumentNullException.ThrowIfNull(inner);
        if (!inner.CanRead || expectedLength < 0 ||
            !Application.Artifacts.ArtifactOpaqueContentBinding.IsValidSha256(expectedSha256))
            throw new ArgumentException("Opaque content expectations are invalid.");
        this.inner = inner;
        this.expectedLength = expectedLength;
        expectedHash = expectedSha256;
        hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (failed) throw Rejected();
        if (buffer.IsEmpty) return 0; // A zero-size read is not EOF evidence.
        if (Interlocked.CompareExchange(ref reading, 1, 0) != 0)
            throw new InvalidOperationException("Concurrent opaque content reads are unavailable.");
        try
        {
            if (IntegrityVerified) return 0;
            if (consumed == expectedLength)
            {
                if (await inner.ReadAsync(eofProbe.AsMemory(), cancellationToken).ConfigureAwait(false) != 0 ||
                    !string.Equals(Convert.ToHexString(hash.GetHashAndReset()), expectedHash, StringComparison.Ordinal))
                    throw Rejected();
                IntegrityVerified = true;
                return 0;
            }
            var maximum = (int)Math.Min(Math.Min(buffer.Length, MaximumReadBytes), expectedLength - consumed);
            var read = await inner.ReadAsync(buffer[..maximum], cancellationToken).ConfigureAwait(false);
            if (read <= 0 || read > maximum) throw Rejected();
            hash.AppendData(buffer.Span[..read]);
            consumed += read;
            return read;
        }
        catch (OperationCanceledException) { failed = true; throw; }
        catch { failed = true; throw Rejected(); }
        finally { Volatile.Write(ref reading, 0); }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
    public override int Read(Span<byte> buffer)
    {
        var chunk = new byte[Math.Min(buffer.Length, MaximumReadBytes)];
        var read = Read(chunk, 0, chunk.Length);
        chunk.AsSpan(0, read).CopyTo(buffer);
        return read;
    }
    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref disposed, 1) == 0)
        {
            try { inner.Dispose(); }
            finally { hash.Dispose(); }
        }
        base.Dispose(disposing);
    }
    public override async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) == 0)
        {
            try { await inner.DisposeAsync().ConfigureAwait(false); }
            finally { hash.Dispose(); }
        }
        GC.SuppressFinalize(this);
    }
    private static InvalidDataException Rejected() => new("Opaque artifact content failed verification.");
}
