using System.IO.Compression;
using System.Security.Cryptography;

namespace Foundation.Dotnet.Infrastructure.Archives;

public sealed record StreamingZipLimits(long ArchiveBytes, int Members, int DirectoryBytes, int NameBytes,
    long EntryBytes, long ExpandedBytes);

public sealed record StreamingZipMember(string Name, bool IsDirectory, long CompressedBytes,
    long ExpandedBytes, uint Crc32);

/// <summary>Declared layout metadata only; no decoded-content, source-identity or safety verdict.</summary>
public sealed record StreamingZipInspection(long ArchiveBytes, long DeclaredExpandedBytes,
    IReadOnlyList<StreamingZipMember> Members);

/// <summary>Count, SHA256 and CRC32 of the decoded member copied successfully; not an archive identity.</summary>
public sealed record StreamingZipCopyResult(long DecodedBytes, string DecodedSha256, uint DecodedCrc32);

/// <summary>
/// Strict classic-ZIP inspection and one-member streaming, with caller-owned streams left open.
/// Caller must hold an immutable source and an isolated destination, retain every failed partial
/// destination unaccepted, and provide resource admission. No extraction, cleanup or safety policy.
/// ZIP64 is unsupported, so format sizes remain below4GiB despite larger technical expansion caps.
/// Cancellation is cooperative; this API provides no uncooperative-I/O quiescence guarantee.
/// </summary>
public static class StreamingZipPayloadReader
{
    public static StreamingZipInspection Inspect(Stream source, StreamingZipLimits limits, CancellationToken ct = default)
    {
        try
        {
            ValidateLimits(limits, ct);
            var members = ClassicZipDirectoryReader.Inspect(source, limits, ct);
            var metadata = Array.AsReadOnly(members.Select(value => new StreamingZipMember(value.Name,
                value.Name.EndsWith('/'), value.Compressed, value.Expanded, value.Crc)).ToArray());
            var result = new StreamingZipInspection(source.Length, members.Sum(value => (long)value.Expanded), metadata);
            ct.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        catch { throw ClassicZipDirectoryReader.Rejected(); }
    }

    /// <summary>
    /// Reinspects current layout and copies the exact ordinal named non-directory member.
    /// CRC/decoded-length/EOF failures may occur after writes. Never publishes or removes output.
    /// Streams must not alias; direct identity is checked, underlying aliasing is caller-owned.
    /// </summary>
    public static StreamingZipCopyResult CopyMemberTo(Stream source, StreamingZipLimits limits,
        string memberName, Stream destination, CancellationToken ct = default)
    {
        try
        {
            ValidateLimits(limits, ct);
            var result = CopyCore(source, limits, memberName, destination, ct);
            // Decoder/archive disposal must finish before success and its last cancellation check.
            ct.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        catch { throw ClassicZipDirectoryReader.Rejected(); }
    }

    private static StreamingZipCopyResult CopyCore(Stream source, StreamingZipLimits limits,
        string memberName, Stream destination, CancellationToken ct)
    {
        if (ReferenceEquals(source, destination) || !destination.CanWrite) throw ClassicZipDirectoryReader.Rejected();
        long length = source.Length;
        var members = ClassicZipDirectoryReader.Inspect(source, limits, ct);
        int selected = members.FindIndex(value => string.Equals(value.Name, memberName, StringComparison.Ordinal));
        if (selected < 0 || members[selected].Name.EndsWith('/')) throw ClassicZipDirectoryReader.Rejected();
        // Enforce cancellation and bounded source read requests during the native decoder as well.
        using var bounded = new BorrowedZipStream(source, length, ct);
        using var archive = new ZipArchive(bounded, ZipArchiveMode.Read, leaveOpen: true,
            entryNameEncoding: ClassicZipDirectoryReader.Utf8);
        if (archive.Entries.Count != members.Count) throw ClassicZipDirectoryReader.Rejected();
        for (int index = 0; index < members.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            ClassicZipDirectoryReader.RequireEntry(archive.Entries[index], members[index]);
        }
        ClassicZipMember member = members[selected];
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using Stream decoded = archive.Entries[selected].Open();
        var buffer = new byte[65536];
        long copied = 0;
        uint crc = uint.MaxValue;
        while (copied < member.Expanded)
        {
            ct.ThrowIfCancellationRequested();
            int requested = checked((int)Math.Min(buffer.Length, member.Expanded - copied));
            int count = decoded.Read(buffer, 0, requested);
            if (count <= 0 || count > requested) throw ClassicZipDirectoryReader.Rejected();
            ct.ThrowIfCancellationRequested();
            destination.Write(buffer, 0, count);
            copied = checked(copied + count);
            ct.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, count);
            crc = ZipCrc32.Append(crc, buffer.AsSpan(0, count), ct);
        }
        ct.ThrowIfCancellationRequested();
        if (decoded.Read(buffer, 0, 1) != 0 || ~crc != member.Crc || source.Length != length)
            throw ClassicZipDirectoryReader.Rejected();
        ct.ThrowIfCancellationRequested();
        string sha = Convert.ToHexString(hash.GetHashAndReset());
        ct.ThrowIfCancellationRequested();
        return new(copied, sha, ~crc);
    }

    private static void ValidateLimits(StreamingZipLimits limits, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (limits.ArchiveBytes is <= 0 or > 2L * 1024 * 1024 * 1024 ||
            limits.Members is <= 0 or > 4096 || limits.DirectoryBytes is <= 0 or > 4 * 1024 * 1024 ||
            limits.NameBytes is <= 0 or > 4096 || limits.EntryBytes is <= 0 or > 8L * 1024 * 1024 * 1024 ||
            limits.ExpandedBytes is <= 0 or > 32L * 1024 * 1024 * 1024) throw ClassicZipDirectoryReader.Rejected();
    }

    private sealed class BorrowedZipStream(Stream source, long length, CancellationToken ct) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => source.Position; set { ct.ThrowIfCancellationRequested(); source.Position = value; } }
        public override int Read(byte[] buffer, int offset, int count)
        {
            ct.ThrowIfCancellationRequested();
            int requested = Math.Min(count, 65536);
            int read = source.Read(buffer, offset, requested);
            if (read < 0 || read > requested) throw ClassicZipDirectoryReader.Rejected();
            ct.ThrowIfCancellationRequested();
            return read;
        }
        public override int Read(Span<byte> buffer)
        {
            ct.ThrowIfCancellationRequested();
            int requested = Math.Min(buffer.Length, 65536);
            int read = source.Read(buffer[..requested]);
            if (read < 0 || read > requested) throw ClassicZipDirectoryReader.Rejected();
            ct.ThrowIfCancellationRequested();
            return read;
        }
        public override long Seek(long offset, SeekOrigin origin) { ct.ThrowIfCancellationRequested(); return source.Seek(offset, origin); }
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        // Base Dispose marks only this facade disposed; it never owns the caller's source.
    }
}
