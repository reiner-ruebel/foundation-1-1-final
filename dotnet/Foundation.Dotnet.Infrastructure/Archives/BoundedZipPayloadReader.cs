using System.IO.Compression;

namespace Foundation.Dotnet.Infrastructure.Archives;

public sealed record BoundedZipLimits(int ArchiveBytes, int Members, int DirectoryBytes, int NameBytes,
    int EntryBytes, int ExpandedBytes);

/// <summary>Finite, in-memory classic ZIP payloads; no extraction or content policy.</summary>
public static class BoundedZipPayloadReader
{
    public static IReadOnlyDictionary<string, byte[]> Read(Stream source, BoundedZipLimits limits, CancellationToken ct = default)
    {
        try
        {
            ct.ThrowIfCancellationRequested();
            if (!source.CanRead || !source.CanSeek || limits.ArchiveBytes is <= 0 or > 64 * 1024 * 1024 ||
                limits.Members is <= 0 or > 4096 || limits.DirectoryBytes is <= 0 or > 4 * 1024 * 1024 ||
                limits.NameBytes is <= 0 or > 4096 || limits.EntryBytes is <= 0 or > 1024 * 1024 * 1024 ||
                limits.ExpandedBytes is <= 0 or > 1024 * 1024 * 1024 ||
                source.Length < 22 || source.Length > limits.ArchiveBytes) throw Rejected();
            var bytes = new byte[checked((int)source.Length)];
            source.Position = 0;
            for (int offset = 0; offset < bytes.Length;)
            {
                ct.ThrowIfCancellationRequested();
                int count = source.Read(bytes, offset, Math.Min(65536, bytes.Length - offset));
                if (count == 0) throw Rejected();
                offset += count;
            }
            using var validation = new MemoryStream(bytes, writable: false);
            var members = ClassicZipDirectoryReader.Inspect(validation,
                new StreamingZipLimits(limits.ArchiveBytes, limits.Members, limits.DirectoryBytes, limits.NameBytes,
                    limits.EntryBytes, limits.ExpandedBytes), ct);
            using var memory = new MemoryStream(bytes, writable: false);
            using var archive = new ZipArchive(memory, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: ClassicZipDirectoryReader.Utf8);
            if (archive.Entries.Count != members.Count) throw Rejected();
            var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            int expanded = 0;
            for (int index = 0; index < members.Count; index++)
            {
                ct.ThrowIfCancellationRequested();
                ClassicZipMember member = members[index];
                ZipArchiveEntry entry = archive.Entries[index];
                if (entry.FullName != member.Name || entry.Crc32 != member.Crc ||
                    entry.Length != member.Expanded || entry.CompressedLength != member.Compressed) throw Rejected();
                var payload = new byte[checked((int)member.Expanded)];
                using (Stream stream = entry.Open())
                {
                    int position = 0;
                    while (position < payload.Length)
                    {
                        ct.ThrowIfCancellationRequested();
                        int count = stream.Read(payload, position, Math.Min(65536, payload.Length - position));
                        if (count == 0) throw Rejected();
                        position += count;
                    }
                    ct.ThrowIfCancellationRequested();
                    if (stream.ReadByte() != -1) throw Rejected();
                }
                if (ComputeCrc32(payload, ct) != member.Crc) throw Rejected();
                expanded = checked(expanded + payload.Length);
                if (expanded > limits.ExpandedBytes) throw Rejected();
                result.Add(member.Name, payload);
            }
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch { throw Rejected(); }
    }

    public static uint ComputeCrc32(ReadOnlySpan<byte> bytes, CancellationToken ct = default)
    {
        return ~ZipCrc32.Append(uint.MaxValue, bytes, ct);
    }

    private static InvalidDataException Rejected() => ClassicZipDirectoryReader.Rejected();
}
