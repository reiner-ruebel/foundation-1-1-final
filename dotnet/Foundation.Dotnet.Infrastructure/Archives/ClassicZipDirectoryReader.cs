using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Foundation.Dotnet.Infrastructure.Archives;

internal sealed record ClassicZipMember(string Name, byte[] RawName, ushort Flags, ushort Method,
    uint Crc, uint Compressed, uint Expanded, uint Offset);

/// <summary>Declared classic-ZIP layout only; does not decode or identify source contents.</summary>
internal static class ClassicZipDirectoryReader
{
    internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    internal static List<ClassicZipMember> Inspect(Stream source, StreamingZipLimits limits, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!source.CanRead || !source.CanSeek) throw Rejected();
        long length = source.Length;
        if (length < 22 || length > limits.ArchiveBytes) throw Rejected();
        long tailStart = Math.Max(0, length - 65557);
        byte[] tail = Range(source, tailStart, checked((int)(length - tailStart)), length, ct);
        int end = -1;
        for (int index = tail.Length - 22; index >= 0; index--)
        {
            ct.ThrowIfCancellationRequested();
            if (U32(tail, index) == 0x06054B50 && index + 22 + U16(tail, index + 20) == tail.Length)
            { end = index; break; }
        }
        if (end < 0 || U16(tail, end + 4) != 0 || U16(tail, end + 6) != 0) throw Rejected();
        for (int index = end + 4; index <= tail.Length - 4; index++)
        {
            ct.ThrowIfCancellationRequested();
            if (U32(tail, index) == 0x06054B50) throw Rejected();
        }
        int count = U16(tail, end + 10);
        if (count is <= 0 || count > limits.Members || count != U16(tail, end + 8)) throw Rejected();
        uint centralBytes = U32(tail, end + 12), centralOffset = U32(tail, end + 16);
        if (centralBytes < 46 || centralBytes > limits.DirectoryBytes ||
            checked((long)centralOffset + centralBytes) != tailStart + end) throw Rejected();
        byte[] data = Range(source, centralOffset, checked((int)centralBytes), length, ct);
        int position = 0;
        long expanded = 0;
        var members = new List<ClassicZipMember>(count);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var root = new NameNode(true);
        while (position < data.Length)
        {
            ct.ThrowIfCancellationRequested();
            if (members.Count >= count || data.Length - position < 46 || U32(data, position) != 0x02014B50 ||
                U16(data, position + 6) > 20 || U16(data, position + 34) != 0) throw Rejected();
            ushort flags = U16(data, position + 8), method = U16(data, position + 10);
            if ((flags & ~0x080E) != 0 || method is not (0 or 8) || (method == 0 && (flags & 6) != 0)) throw Rejected();
            int nameBytes = U16(data, position + 28), extraBytes = U16(data, position + 30), commentBytes = U16(data, position + 32);
            int next = checked(position + 46 + nameBytes + extraBytes + commentBytes);
            if (nameBytes is <= 0 || nameBytes > limits.NameBytes || next > data.Length) throw Rejected();
            byte[] raw = data.AsSpan(position + 46, nameBytes).ToArray();
            if ((flags & 0x0800) == 0 && raw.Any(value => value >= 128)) throw Rejected();
            string name = Utf8.GetString(raw);
            RequireName(name, names, root, ct);
            uint attrs = U32(data, position + 38), size = U32(data, position + 24), compressed = U32(data, position + 20);
            uint mode = (attrs >> 16) & 0xF000;
            bool directory = name.EndsWith('/');
            if (mode is not (0 or 0x4000 or 0x8000) || (mode == 0x4000 && !directory) ||
                (mode == 0x8000 && directory) || ((attrs & 0x10) != 0 && !directory) ||
                (attrs & 0x400) != 0 || size > limits.EntryBytes || size == uint.MaxValue || compressed == uint.MaxValue ||
                (directory && (size != 0 || U32(data, position + 16) != 0))) throw Rejected();
            expanded = checked(expanded + size);
            if (expanded > limits.ExpandedBytes) throw Rejected();
            RequireExtra(data.AsSpan(position + 46 + nameBytes, extraBytes), ct);
            members.Add(new(name, raw, flags, method, U32(data, position + 16), compressed, size, U32(data, position + 42)));
            position = next;
        }
        if (position != data.Length || members.Count != count) throw Rejected();
        long localEnd = 0;
        foreach (ClassicZipMember member in members.OrderBy(value => value.Offset))
        {
            ct.ThrowIfCancellationRequested();
            long offset = member.Offset;
            if (offset != localEnd || offset + 30 > centralOffset) throw Rejected();
            byte[] header = Range(source, offset, 30, length, ct);
            if (U32(header, 0) != 0x04034B50 || U16(header, 4) > 20 ||
                U16(header, 6) != member.Flags || U16(header, 8) != member.Method) throw Rejected();
            int nameBytes = U16(header, 26), extraBytes = U16(header, 28);
            long contentStart = checked(offset + 30 + nameBytes + extraBytes);
            localEnd = checked(contentStart + member.Compressed);
            if (nameBytes != member.RawName.Length || localEnd > centralOffset) throw Rejected();
            byte[] fields = Range(source, offset + 30, checked(nameBytes + extraBytes), length, ct);
            if (!fields.AsSpan(0, nameBytes).SequenceEqual(member.RawName)) throw Rejected();
            RequireExtra(fields.AsSpan(nameBytes), ct);
            if ((member.Flags & 8) == 0)
            {
                if (U32(header, 14) != member.Crc || U32(header, 18) != member.Compressed ||
                    U32(header, 22) != member.Expanded) throw Rejected();
            }
            else
            {
                if ((U32(header, 14) != 0 && U32(header, 14) != member.Crc) ||
                    (U32(header, 18) != 0 && U32(header, 18) != member.Compressed) ||
                    (U32(header, 22) != 0 && U32(header, 22) != member.Expanded) ||
                    localEnd + 12 > centralOffset) throw Rejected();
                byte[] descriptor = Range(source, localEnd, checked((int)Math.Min(16, centralOffset - localEnd)), length, ct);
                int start = U32(descriptor, 0) == 0x08074B50 ? 4 : 0;
                if (descriptor.Length - start < 12 || U32(descriptor, start) != member.Crc ||
                    U32(descriptor, start + 4) != member.Compressed || U32(descriptor, start + 8) != member.Expanded) throw Rejected();
                localEnd = checked(localEnd + start + 12);
            }
        }
        ct.ThrowIfCancellationRequested();
        if (localEnd != centralOffset || source.Length != length) throw Rejected();
        return members;
    }

    internal static void RequireEntry(ZipArchiveEntry entry, ClassicZipMember member)
    {
        if (entry.FullName != member.Name || entry.Crc32 != member.Crc || entry.Length != member.Expanded ||
            entry.CompressedLength != member.Compressed) throw Rejected();
    }

    private static byte[] Range(Stream source, long offset, int bytes, long length, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (offset < 0 || bytes < 0 || checked(offset + bytes) > length) throw Rejected();
        var result = new byte[bytes];
        source.Position = offset;
        for (int position = 0; position < bytes;)
        {
            ct.ThrowIfCancellationRequested();
            int requested = Math.Min(65536, bytes - position);
            int count = source.Read(result, position, requested);
            if (count <= 0 || count > requested) throw Rejected();
            position += count;
        }
        ct.ThrowIfCancellationRequested();
        return result;
    }

    private static void RequireExtra(ReadOnlySpan<byte> extra, CancellationToken ct)
    {
        int position = 0;
        while (position < extra.Length)
        {
            ct.ThrowIfCancellationRequested();
            if (extra.Length - position < 4 || U16(extra, position) is 1 or 0x9901 or 0x7075) throw Rejected();
            position = checked(position + 4 + U16(extra, position + 2));
            if (position > extra.Length) throw Rejected();
        }
    }

    private sealed class NameNode(bool directory)
    {
        internal bool Directory { get; } = directory;
        internal Dictionary<string, NameNode>? Children { get; private set; }
        internal NameNode Descend(string part, bool directory)
        {
            Children ??= new(StringComparer.OrdinalIgnoreCase);
            if (Children.TryGetValue(part, out var previous))
            {
                if (!previous.Directory || !directory) throw Rejected();
                return previous;
            }
            var node = new NameNode(directory);
            Children.Add(part, node);
            return node;
        }
    }

    private static void RequireName(string name, HashSet<string> names, NameNode root, CancellationToken ct)
    {
        if (name.StartsWith('/') || name.Contains('\\') || name.Contains(':') || name.Any(char.IsControl) || !names.Add(name)) throw Rejected();
        bool directory = name.EndsWith('/');
        string[] parts = (directory ? name[..^1] : name).Split('/');
        var node = root;
        for (int index = 0; index < parts.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            string part = parts[index];
            if (string.IsNullOrWhiteSpace(part) || part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ') ||
                part.IndexOfAny(['<', '>', '"', '|', '?', '*']) >= 0 || ReservedName(part)) throw Rejected();
            node = node.Descend(part, index < parts.Length - 1 || directory);
        }
    }

    private static bool ReservedName(string part)
    {
        string stem = part.Split('.')[0].ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" || stem.Length == 4 &&
            (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
            stem[3] is >= '1' and <= '9' or '¹' or '²' or '³';
    }

    private static ushort U16(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset, 2));
    private static uint U32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
    internal static InvalidDataException Rejected() => new("zip-content-rejected");
}

internal static class ZipCrc32
{
    private static readonly uint[] Table = Enumerable.Range(0, 256).Select(index =>
    {
        uint value = (uint)index;
        for (int bit = 0; bit < 8; bit++) value = (value >> 1) ^ ((value & 1) == 0 ? 0 : 0xEDB88320U);
        return value;
    }).ToArray();

    internal static uint Append(uint value, ReadOnlySpan<byte> bytes, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        for (int index = 0; index < bytes.Length; index++)
        {
            if ((index & 65535) == 0) ct.ThrowIfCancellationRequested();
            value = Table[(value ^ bytes[index]) & 255] ^ (value >> 8);
        }
        ct.ThrowIfCancellationRequested();
        return value;
    }
}
