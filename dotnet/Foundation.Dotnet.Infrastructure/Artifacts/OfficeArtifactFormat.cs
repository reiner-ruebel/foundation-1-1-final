using System.IO.Compression;
using System.Xml;
using OpenMcdf;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

internal static class OfficeArtifactFormat
{
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string OfficeDocumentRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string BinaryWorkbookPart = "xl/workbook.bin";
    private const string AbsoluteBinaryWorkbookPart = "/" + BinaryWorkbookPart;
    private const string BinaryWorkbookContentType = "application/vnd.ms-excel.sheet.binary.macroEnabled.main";
    private const int MaxMetadataLength = 262_144;

    internal static string? DeclaredKind(string extension) => extension switch
    {
        ".xls" => "Xls",
        ".doc" => "Doc",
        ".docx" => "Docx",
        ".xlsm" => "Xlsm",
        ".xlsb" => "Xlsb",
        _ => null
    };

    internal static bool IsCompoundFile(ReadOnlySpan<byte> header) =>
        header.StartsWith(new byte[] { 0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1 });

    internal static string DetectCompoundFile(string path)
    {
        try
        {
            using var storage = RootStorage.OpenRead(path);
            if (storage.TryOpenStream("WordDocument", out var word))
            {
                using (word)
                    return word.ReadByte() == 0xec && word.ReadByte() == 0xa5 ? "Doc" : "NotDetermined";
            }

            if (storage.TryOpenStream("Workbook", out var workbook) || storage.TryOpenStream("Book", out workbook))
            {
                using (workbook)
                    return workbook.ReadByte() == 0x09 && workbook.ReadByte() is 0x08 or 0x04 or 0x02 or 0x00
                        ? "Xls" : "NotDetermined";
            }
        }
        catch (Exception ex) when (ex is IOException or FileFormatException or ArgumentException)
        {
            return "NotDetermined";
        }

        return "NotDetermined";
    }

    internal static string? DetectOpenXml(ZipArchive archive)
    {
        var contentTypes = archive.GetEntry("[Content_Types].xml");
        if (contentTypes is null || contentTypes.Length is <= 0 or > MaxMetadataLength)
            return null;

        try
        {
            using var stream = contentTypes.Open();
            using var xml = CreateMetadataReader(stream);
            if (xml.MoveToContent() != XmlNodeType.Element || xml.LocalName != "Types" ||
                xml.NamespaceURI != ContentTypesNamespace)
                return null;

            string? workbookOverride = null;
            string? binaryDefault = null;
            var ambiguousBinaryDeclaration = false;
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element || xml.Depth != 1 || xml.NamespaceURI != ContentTypesNamespace)
                    continue;

                var contentType = xml.GetAttribute("ContentType");
                if (xml.LocalName == "Default" &&
                    string.Equals(xml.GetAttribute("Extension"), "bin", StringComparison.OrdinalIgnoreCase))
                {
                    ambiguousBinaryDeclaration |= binaryDefault is not null;

                    binaryDefault = contentType ?? string.Empty;
                    continue;
                }

                if (xml.LocalName != "Override")
                    continue;

                var part = xml.GetAttribute("PartName");
                if (string.Equals(part, AbsoluteBinaryWorkbookPart, StringComparison.OrdinalIgnoreCase))
                {
                    ambiguousBinaryDeclaration |= workbookOverride is not null;

                    workbookOverride = contentType ?? string.Empty;
                    continue;
                }

                var kind = (part, contentType) switch
                {
                    ("/word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml") => "Docx",
                    ("/xl/workbook.xml", "application/vnd.ms-excel.sheet.macroEnabled.main+xml") => "Xlsm",
                    _ => null
                };

                if (kind is not null && archive.GetEntry(part![1..]) is { Length: > 0 })
                    return kind;
            }

            // An explicit part declaration takes precedence over the extension default.
            return !ambiguousBinaryDeclaration &&
                   string.Equals(workbookOverride ?? binaryDefault, BinaryWorkbookContentType, StringComparison.OrdinalIgnoreCase) &&
                   IsUniqueEntry(archive, contentTypes.FullName) && IsBinaryWorkbook(archive)
                ? "Xlsb"
                : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static bool IsBinaryWorkbook(ZipArchive archive)
    {
        var workbook = archive.GetEntry(BinaryWorkbookPart);
        var relationships = archive.GetEntry("_rels/.rels");
        if (workbook is null || workbook.Length < 3 || !IsUniqueEntry(archive, BinaryWorkbookPart) ||
            relationships is null || relationships.Length is <= 0 or > MaxMetadataLength ||
            !IsUniqueEntry(archive, relationships.FullName))
            return false;

        using var relationshipStream = relationships.Open();
        using var xml = CreateMetadataReader(relationshipStream);
        if (xml.MoveToContent() != XmlNodeType.Element || xml.LocalName != "Relationships" ||
            xml.NamespaceURI != RelationshipsNamespace)
            return false;

        var foundWorkbook = false;
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element || xml.Depth != 1 ||
                xml.LocalName != "Relationship" || xml.NamespaceURI != RelationshipsNamespace ||
                xml.GetAttribute("Type") != OfficeDocumentRelationshipType)
                continue;

            if (foundWorkbook || xml.GetAttribute("TargetMode") is not (null or "Internal") ||
                xml.GetAttribute("Target") is not (BinaryWorkbookPart or AbsoluteBinaryWorkbookPart))
                return false;

            foundWorkbook = true;
        }

        if (!foundWorkbook)
            return false;

        // BIFF12 BrtBeginBook has record type 0x0083 and an empty payload.
        using var workbookStream = workbook.Open();
        Span<byte> header = stackalloc byte[3];
        return workbookStream.ReadAtLeast(header, header.Length, false) == header.Length &&
               header.SequenceEqual(new byte[] { 0x83, 0x01, 0x00 });
    }

    private static bool IsUniqueEntry(ZipArchive archive, string name) =>
        archive.Entries.Where(entry => string.Equals(entry.FullName, name, StringComparison.OrdinalIgnoreCase))
            .Take(2).Count() == 1;

    private static XmlReader CreateMetadataReader(Stream stream) =>
        XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxMetadataLength
        });
}
