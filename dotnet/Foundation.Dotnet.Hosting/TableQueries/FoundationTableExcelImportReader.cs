using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Foundation.Dotnet.Hosting.TableQueries;

public static class FoundationTableExcelImportReader
{
    private const int MaxArchiveEntries = 256;
    private const int MaxRows = 100_000;
    private const int MaxColumns = 512;
    private const long MaxSourceBytes = 64L * 1024 * 1024;
    private const long MaxEntryBytes = 32L * 1024 * 1024;
    private const long MaxExpandedBytes = 128L * 1024 * 1024;
    private const long MaxXmlCharacters = 16L * 1024 * 1024;
    private const string WorkbookContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const string WorksheetContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";
    private const string OfficeDocumentRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string WorksheetRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet";
    private const string StylesRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles";
    private const string SharedStringsRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings";
    private const string ThemeRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme";
    private const string DrawingRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing";
    private const string CorePropertiesRelationshipType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string ExtendedPropertiesRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties";
    private const string CustomPropertiesRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/custom-properties";
    private const string RelationshipsContentType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string XmlContentType = "application/xml";
    private const string StylesContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";
    private const string SharedStringsContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";
    private const string ThemeContentType = "application/vnd.openxmlformats-officedocument.theme+xml";
    private const string DrawingContentType = "application/vnd.openxmlformats-officedocument.drawing+xml";
    private const string CorePropertiesContentType = "application/vnd.openxmlformats-package.core-properties+xml";
    private const string ExtendedPropertiesContentType = "application/vnd.openxmlformats-officedocument.extended-properties+xml";
    private const string CustomPropertiesContentType = "application/vnd.openxmlformats-officedocument.custom-properties+xml";

    private static readonly XNamespace SpreadsheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRelationshipNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace ContentTypeNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private static readonly XNamespace ThemeNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace SpreadsheetDrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private static readonly XNamespace CorePropertiesNamespace = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private static readonly XNamespace ExtendedPropertiesNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
    private static readonly XNamespace CustomPropertiesNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";
    private static readonly IReadOnlyDictionary<string, string> SupportedDefaultContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["rels"] = RelationshipsContentType,
            ["xml"] = XmlContentType,
            ["fntdata"] = "application/x-fontdata",
            ["jpeg"] = "image/jpeg",
            ["png"] = "image/png"
        };

    public static string ReadAsCsv(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.LongLength == 0 || content.LongLength > MaxSourceBytes)
        {
            throw new InvalidOperationException("Excel import source size is outside the supported boundary.");
        }

        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            ValidatePackage(archive);

            var workbook = LoadRequiredXml(archive, "xl/workbook.xml", "Workbook entry 'xl/workbook.xml' was not found.");
            EnsureRoot(workbook, SpreadsheetNamespace + "workbook", "Excel import workbook root is invalid.");
            var uses1904DateSystem = ParseBooleanAttribute(
                workbook.Root?.Element(SpreadsheetNamespace + "workbookPr"),
                "date1904");
            var sheets = workbook.Root?
                .Element(SpreadsheetNamespace + "sheets")?
                .Elements(SpreadsheetNamespace + "sheet")
                .ToList() ?? [];

            if (sheets.Count != 1)
            {
                throw new InvalidOperationException("Excel import workbook must contain exactly one worksheet.");
            }

            var relationshipId = sheets[0].Attribute(RelationshipNamespace + "id")?.Value
                ?? throw new InvalidOperationException("Excel import worksheet relationship id was not found.");
            var relationships = LoadRequiredXml(
                archive,
                "xl/_rels/workbook.xml.rels",
                "Workbook relationships entry 'xl/_rels/workbook.xml.rels' was not found.");
            EnsureRoot(relationships, PackageRelationshipNamespace + "Relationships", "Excel import workbook relationships root is invalid.");
            var relationship = relationships.Root?
                .Elements(PackageRelationshipNamespace + "Relationship")
                .SingleOrDefault(item => string.Equals(
                    item.Attribute("Id")?.Value,
                    relationshipId,
                    StringComparison.Ordinal))
                ?? throw new InvalidOperationException("Excel import worksheet relationship target was not found.");
            if (!string.Equals(relationship.Attribute("Type")?.Value, WorksheetRelationshipType, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Excel import worksheet relationship type is invalid.");
            }

            var target = relationship.Attribute("Target")?.Value
                ?? throw new InvalidOperationException("Excel import worksheet relationship target was not found.");
            var worksheetPath = ResolveWorksheetPath(target);
            ValidateWorksheetContentType(archive, worksheetPath);
            var worksheet = LoadRequiredXml(
                archive,
                worksheetPath,
                $"Worksheet entry '{worksheetPath}' was not found.");
            if (worksheet.Root?.Name != SpreadsheetNamespace + "worksheet")
            {
                throw new InvalidOperationException("Excel import worksheet root is invalid.");
            }
            var sharedStrings = LoadSharedStrings(archive);
            var styles = LoadStyles(archive);
            var rows = ReadRows(worksheet, sharedStrings, styles, uses1904DateSystem);

            return WriteCsv(rows);
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidOperationException("Excel import source is not a valid .xlsx package.", exception);
        }
        catch (XmlException exception)
        {
            throw new InvalidOperationException("Excel import source contains invalid XML.", exception);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException("Excel import source contains invalid package metadata.", exception);
        }
    }

    private static void ValidatePackage(ZipArchive archive)
    {
        if (archive.Entries.Count == 0 || archive.Entries.Count > MaxArchiveEntries)
        {
            throw new InvalidOperationException("Excel import package entry count is outside the supported boundary.");
        }

        long expandedBytes = 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            var path = entry.FullName.Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(path) ||
                path.StartsWith("/", StringComparison.Ordinal) ||
                path.Contains("../", StringComparison.Ordinal) ||
                path.Contains(':', StringComparison.Ordinal) ||
                !names.Add(path))
            {
                throw new InvalidOperationException("Excel import package contains an invalid or duplicate entry path.");
            }

            if (entry.Length > MaxEntryBytes || expandedBytes > MaxExpandedBytes - entry.Length)
            {
                throw new InvalidOperationException("Excel import package expanded size is outside the supported boundary.");
            }

            expandedBytes += entry.Length;
            if (IsUnsupportedPart(path))
            {
                throw new InvalidOperationException("Excel import package contains an unsupported active or external part.");
            }
        }

        var contentTypes = LoadRequiredXml(archive, "[Content_Types].xml", "Excel content types entry was not found.");
        EnsureRoot(contentTypes, ContentTypeNamespace + "Types", "Excel import content types root is invalid.");
        var workbookOverride = contentTypes.Root?
            .Elements(ContentTypeNamespace + "Override")
            .SingleOrDefault(item => string.Equals(
                item.Attribute("PartName")?.Value,
                "/xl/workbook.xml",
                StringComparison.OrdinalIgnoreCase));
        if (!string.Equals(workbookOverride?.Attribute("ContentType")?.Value, WorkbookContentType, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Excel import workbook content type is invalid or unsupported.");
        }

        var packageRelationships = LoadRequiredXml(archive, "_rels/.rels", "Excel package relationships entry was not found.");
        EnsureRoot(packageRelationships, PackageRelationshipNamespace + "Relationships", "Excel import package relationships root is invalid.");
        var officeDocumentRelationships = packageRelationships.Root?
            .Elements(PackageRelationshipNamespace + "Relationship")
            .Where(item => string.Equals(item.Attribute("Type")?.Value, OfficeDocumentRelationshipType, StringComparison.Ordinal))
            .ToList() ?? [];
        if (officeDocumentRelationships.Count != 1 ||
            !string.Equals(
                officeDocumentRelationships[0].Attribute("Target")?.Value?.TrimStart('/'),
                "xl/workbook.xml",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Excel import package workbook relationship is invalid.");
        }

        ValidateSupportedPackageGraph(archive, contentTypes, packageRelationships);
    }

    private static bool IsUnsupportedPart(string path) =>
        path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("xl/embeddings/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("xl/activeX/", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(path, "xl/connections.xml", StringComparison.OrdinalIgnoreCase);

    private static void ValidateSupportedPackageGraph(
        ZipArchive archive,
        XDocument contentTypes,
        XDocument packageRelationships)
    {
        var contentTypeMap = ReadContentTypeMap(archive, contentTypes);
        var rootRelationships = ReadRelationships(
            archive,
            packageRelationships,
            string.Empty,
            new HashSet<string>(StringComparer.Ordinal)
            {
                OfficeDocumentRelationshipType,
                CorePropertiesRelationshipType,
                ExtendedPropertiesRelationshipType,
                CustomPropertiesRelationshipType
            });
        var officeDocument = GetSingleRelationship(rootRelationships, OfficeDocumentRelationshipType, required: true)!;
        RequireTarget(officeDocument, "xl/workbook.xml");
        RequireContentType(contentTypeMap, officeDocument.TargetPath, WorkbookContentType);
        ValidateOptionalXmlPart(
            archive,
            rootRelationships,
            contentTypeMap,
            CorePropertiesRelationshipType,
            "docProps/core.xml",
            CorePropertiesContentType,
            CorePropertiesNamespace + "coreProperties",
            "Excel import core-properties root is invalid.");
        ValidateOptionalXmlPart(
            archive,
            rootRelationships,
            contentTypeMap,
            ExtendedPropertiesRelationshipType,
            "docProps/app.xml",
            ExtendedPropertiesContentType,
            ExtendedPropertiesNamespace + "Properties",
            "Excel import extended-properties root is invalid.");
        ValidateOptionalXmlPart(
            archive,
            rootRelationships,
            contentTypeMap,
            CustomPropertiesRelationshipType,
            "docProps/custom.xml",
            CustomPropertiesContentType,
            CustomPropertiesNamespace + "Properties",
            "Excel import custom-properties root is invalid.");

        var workbook = LoadRequiredXml(archive, "xl/workbook.xml", "Workbook entry 'xl/workbook.xml' was not found.");
        EnsureRoot(workbook, SpreadsheetNamespace + "workbook", "Excel import workbook root is invalid.");
        var sheets = workbook.Root?
            .Element(SpreadsheetNamespace + "sheets")?
            .Elements(SpreadsheetNamespace + "sheet")
            .ToList() ?? [];
        if (sheets.Count != 1)
        {
            throw new InvalidOperationException("Excel import workbook must contain exactly one worksheet.");
        }

        var workbookRelationshipDocument = LoadRequiredXml(
            archive,
            "xl/_rels/workbook.xml.rels",
            "Workbook relationships entry 'xl/_rels/workbook.xml.rels' was not found.");
        var workbookRelationships = ReadRelationships(
            archive,
            workbookRelationshipDocument,
            "xl",
            new HashSet<string>(StringComparer.Ordinal)
            {
                WorksheetRelationshipType,
                StylesRelationshipType,
                SharedStringsRelationshipType,
                ThemeRelationshipType
            });
        var worksheet = GetSingleRelationship(workbookRelationships, WorksheetRelationshipType, required: true)!;
        if (!string.Equals(
                sheets[0].Attribute(RelationshipNamespace + "id")?.Value?.Trim(),
                worksheet.Id,
                StringComparison.Ordinal) ||
            !worksheet.TargetPath.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Excel import worksheet relationship binding is invalid.");
        }

        RequireContentType(contentTypeMap, worksheet.TargetPath, WorksheetContentType);
        var worksheetRelationshipEntryPath = GetRelationshipPartPath(worksheet.TargetPath);
        var relationshipEntries = archive.Entries
            .Where(entry => entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            .Select(entry => entry.FullName.Replace('\\', '/'))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var supportedRelationshipEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "_rels/.rels",
            "xl/_rels/workbook.xml.rels"
        };
        if (archive.GetEntry(worksheetRelationshipEntryPath) is not null)
        {
            supportedRelationshipEntries.Add(worksheetRelationshipEntryPath);
        }

        if (!relationshipEntries.SetEquals(supportedRelationshipEntries))
        {
            throw new InvalidOperationException("Excel import package contains an unsupported relationship graph.");
        }

        var worksheetDocument = LoadRequiredXml(
            archive,
            worksheet.TargetPath,
            $"Worksheet entry '{worksheet.TargetPath}' was not found.");
        EnsureRoot(worksheetDocument, SpreadsheetNamespace + "worksheet", "Excel import worksheet root is invalid.");
        var emptyDrawing = ValidateOptionalEmptyWorksheetDrawing(
            archive,
            worksheetDocument,
            worksheet.TargetPath,
            worksheetRelationshipEntryPath,
            contentTypeMap);
        ValidateOptionalWorkbookPart(
            archive,
            workbookRelationships,
            contentTypeMap,
            StylesRelationshipType,
            "xl/styles.xml",
            StylesContentType);
        ValidateOptionalWorkbookPart(
            archive,
            workbookRelationships,
            contentTypeMap,
            SharedStringsRelationshipType,
            "xl/sharedStrings.xml",
            SharedStringsContentType);

        ValidateOptionalXmlPart(
            archive,
            workbookRelationships,
            contentTypeMap,
            ThemeRelationshipType,
            "xl/theme/theme1.xml",
            ThemeContentType,
            ThemeNamespace + "theme",
            "Excel import theme root is invalid.");

        var allowedEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "[Content_Types].xml",
            "_rels/.rels",
            "xl/_rels/workbook.xml.rels"
        };
        allowedEntries.UnionWith(rootRelationships.Select(item => item.TargetPath));
        allowedEntries.UnionWith(workbookRelationships.Select(item => item.TargetPath));
        if (emptyDrawing is not null)
        {
            allowedEntries.Add(worksheetRelationshipEntryPath);
            allowedEntries.Add(emptyDrawing.TargetPath);
        }

        var expectedOverrides = rootRelationships
            .Select(item => item.TargetPath)
            .Concat(workbookRelationships.Select(item => item.TargetPath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (emptyDrawing is not null)
        {
            expectedOverrides.Add(emptyDrawing.TargetPath);
        }

        if (!expectedOverrides.SetEquals(contentTypeMap.Overrides.Keys))
        {
            throw new InvalidOperationException("Excel import content type graph contains an unsupported or orphan binding.");
        }

        if (archive.Entries.Any(entry => !allowedEntries.Contains(entry.FullName.Replace('\\', '/'))))
        {
            throw new InvalidOperationException("Excel import package contains an unsupported or orphan part.");
        }
    }

    private static ContentTypeMap ReadContentTypeMap(ZipArchive archive, XDocument document)
    {
        EnsureRoot(document, ContentTypeNamespace + "Types", "Excel import content types root is invalid.");
        if (document.Root!.Elements().Any(element =>
                element.Name != ContentTypeNamespace + "Default" &&
                element.Name != ContentTypeNamespace + "Override"))
        {
            throw new InvalidOperationException("Excel import content types contain an unsupported declaration.");
        }

        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in document.Root.Elements(ContentTypeNamespace + "Default"))
        {
            if (item.HasElements || !string.IsNullOrWhiteSpace(item.Value) ||
                item.Attributes().Any(attribute =>
                    attribute.Name != "Extension" && attribute.Name != "ContentType"))
            {
                throw new InvalidOperationException("Excel import content types contain malformed default metadata.");
            }

            var extension = item.Attribute("Extension")?.Value?.Trim();
            var contentType = item.Attribute("ContentType")?.Value?.Trim();
            if (string.IsNullOrWhiteSpace(extension) || extension.Contains('.', StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(contentType) || !defaults.TryAdd(extension, contentType))
            {
                throw new InvalidOperationException("Excel import content types contain an invalid or duplicate default.");
            }
        }

        if (!defaults.TryGetValue("rels", out var relationshipContentType) ||
            !string.Equals(relationshipContentType, RelationshipsContentType, StringComparison.Ordinal) ||
            !defaults.TryGetValue("xml", out var xmlContentType) ||
            !string.Equals(xmlContentType, XmlContentType, StringComparison.Ordinal) ||
            defaults.Any(item =>
                !SupportedDefaultContentTypes.TryGetValue(item.Key, out var supportedContentType) ||
                !string.Equals(item.Value, supportedContentType, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Excel import relationship content type is invalid or missing.");
        }

        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in document.Root.Elements(ContentTypeNamespace + "Override"))
        {
            if (item.HasElements || !string.IsNullOrWhiteSpace(item.Value) ||
                item.Attributes().Any(attribute =>
                    attribute.Name != "PartName" && attribute.Name != "ContentType"))
            {
                throw new InvalidOperationException("Excel import content types contain malformed override metadata.");
            }

            var partName = item.Attribute("PartName")?.Value?.Trim();
            var contentType = item.Attribute("ContentType")?.Value?.Trim();
            if (string.IsNullOrWhiteSpace(partName) || !partName.StartsWith("/", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(contentType))
            {
                throw new InvalidOperationException("Excel import content types contain an invalid override.");
            }

            var path = NormalizePartPath(partName[1..]);
            if (archive.GetEntry(path) is null || !overrides.TryAdd(path, contentType))
            {
                throw new InvalidOperationException("Excel import content types contain a dangling or duplicate override.");
            }
        }

        return new ContentTypeMap(defaults, overrides);
    }

    private static IReadOnlyList<ValidatedRelationship> ReadRelationships(
        ZipArchive archive,
        XDocument document,
        string basePath,
        IReadOnlySet<string> supportedTypes,
        bool allowParentSegments = false)
    {
        EnsureRoot(document, PackageRelationshipNamespace + "Relationships", "Excel import relationships root is invalid.");
        if (document.Root!.Elements().Any(element => element.Name != PackageRelationshipNamespace + "Relationship"))
        {
            throw new InvalidOperationException("Excel import relationships contain an unsupported declaration.");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ValidatedRelationship>();
        foreach (var item in document.Root.Elements(PackageRelationshipNamespace + "Relationship"))
        {
            if (item.HasElements || !string.IsNullOrWhiteSpace(item.Value) ||
                item.Attributes().Any(attribute =>
                    attribute.Name != "Id" && attribute.Name != "Type" &&
                    attribute.Name != "Target" && attribute.Name != "TargetMode"))
            {
                throw new InvalidOperationException("Excel import package contains malformed relationship metadata.");
            }

            var id = item.Attribute("Id")?.Value?.Trim();
            var type = item.Attribute("Type")?.Value?.Trim();
            var target = item.Attribute("Target")?.Value?.Trim();
            var targetMode = item.Attribute("TargetMode")?.Value?.Trim();
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(type) || string.IsNullOrWhiteSpace(target) ||
                !ids.Add(id))
            {
                throw new InvalidOperationException("Excel import package contains an invalid or duplicate relationship.");
            }

            if (!string.IsNullOrEmpty(targetMode) && !string.Equals(targetMode, "Internal", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Excel import package relationships must be internal.");
            }

            if (!supportedTypes.Contains(type))
            {
                throw new InvalidOperationException("Excel import package contains an unsupported active or external relationship.");
            }

            var targetPath = ResolveRelationshipTarget(basePath, target, allowParentSegments);
            if (!targets.Add(targetPath) || archive.GetEntry(targetPath) is null)
            {
                throw new InvalidOperationException("Excel import package contains a duplicate or dangling relationship target.");
            }

            result.Add(new ValidatedRelationship(id, type, targetPath));
        }

        return result;
    }

    private static string ResolveRelationshipTarget(
        string basePath,
        string target,
        bool allowParentSegments = false)
    {
        if (target.Contains("\\", StringComparison.Ordinal) || target.StartsWith("/", StringComparison.Ordinal) ||
            target.Contains("#", StringComparison.Ordinal) || target.Contains("?", StringComparison.Ordinal) ||
            target.EndsWith("/", StringComparison.Ordinal) || target.Contains("//", StringComparison.Ordinal) ||
            Uri.TryCreate(target, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("Excel import package contains an invalid relationship target.");
        }

        var parts = new List<string>();
        if (!string.IsNullOrEmpty(basePath))
        {
            parts.AddRange(NormalizePartPath(basePath).Split('/'));
        }

        var parentSegmentCount = 0;
        foreach (var part in target.Split('/'))
        {
            if (part == "..")
            {
                if (!allowParentSegments || parentSegmentCount >= 1 || parts.Count == 0)
                {
                    throw new InvalidOperationException("Excel import package contains an invalid relationship target.");
                }

                parentSegmentCount++;
                parts.RemoveAt(parts.Count - 1);
                continue;
            }

            if (part is "." or "" || string.IsNullOrWhiteSpace(part))
            {
                throw new InvalidOperationException("Excel import package contains an invalid relationship target.");
            }

            parts.Add(part);
        }

        if (parts.Count == 0)
        {
            throw new InvalidOperationException("Excel import package contains an invalid relationship target.");
        }

        return string.Join('/', parts);
    }

    private static string GetRelationshipPartPath(string sourcePartPath)
    {
        var separator = sourcePartPath.LastIndexOf('/');
        if (separator <= 0 || separator == sourcePartPath.Length - 1)
        {
            throw new InvalidOperationException("Excel import package contains an invalid relationship source path.");
        }

        return $"{sourcePartPath[..separator]}/_rels/{sourcePartPath[(separator + 1)..]}.rels";
    }

    private static ValidatedRelationship? ValidateOptionalEmptyWorksheetDrawing(
        ZipArchive archive,
        XDocument worksheet,
        string worksheetPath,
        string worksheetRelationshipEntryPath,
        ContentTypeMap contentTypes)
    {
        var drawingBindings = worksheet.Root?
            .Elements(SpreadsheetNamespace + "drawing")
            .ToList() ?? [];
        var relationshipEntry = archive.GetEntry(worksheetRelationshipEntryPath);
        if (relationshipEntry is null)
        {
            if (drawingBindings.Count != 0)
            {
                throw new InvalidOperationException("Excel import worksheet drawing binding is invalid.");
            }

            return null;
        }

        if (drawingBindings.Count != 1 || drawingBindings[0].HasElements ||
            !string.IsNullOrWhiteSpace(drawingBindings[0].Value) ||
            drawingBindings[0].Attributes().Any(attribute => attribute.Name != RelationshipNamespace + "id"))
        {
            throw new InvalidOperationException("Excel import worksheet drawing binding is invalid.");
        }

        var relationshipDocument = LoadXml(relationshipEntry);
        var drawingRelationships = ReadRelationships(
            archive,
            relationshipDocument,
            worksheetPath[..worksheetPath.LastIndexOf('/')],
            new HashSet<string>(StringComparer.Ordinal) { DrawingRelationshipType },
            allowParentSegments: true);
        var drawing = GetSingleRelationship(drawingRelationships, DrawingRelationshipType, required: true)!;
        if (!string.Equals(
                drawingBindings[0].Attribute(RelationshipNamespace + "id")?.Value?.Trim(),
                drawing.Id,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Excel import worksheet drawing binding is invalid.");
        }

        RequireTarget(drawing, "xl/drawings/drawing1.xml");
        RequireContentType(contentTypes, drawing.TargetPath, DrawingContentType);
        var drawingDocument = LoadRequiredXml(
            archive,
            drawing.TargetPath,
            "Excel import empty drawing entry was not found.");
        EnsureRoot(
            drawingDocument,
            SpreadsheetDrawingNamespace + "wsDr",
            "Excel import empty drawing root is invalid.");
        if (drawingDocument.Root!.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) ||
            drawingDocument.Root.Nodes().Any())
        {
            throw new InvalidOperationException("Excel import package contains a non-empty drawing part.");
        }

        return drawing;
    }

    private static string NormalizePartPath(string path)
    {
        if (path.Contains("\\", StringComparison.Ordinal) || path.StartsWith("/", StringComparison.Ordinal) ||
            path.EndsWith("/", StringComparison.Ordinal) || path.Contains("//", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Excel import package contains an invalid part path.");
        }

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(part => part is "." or ".." || string.IsNullOrWhiteSpace(part)))
        {
            throw new InvalidOperationException("Excel import package contains an invalid part path.");
        }

        return string.Join('/', parts);
    }

    private static ValidatedRelationship? GetSingleRelationship(
        IReadOnlyList<ValidatedRelationship> relationships,
        string type,
        bool required)
    {
        var matches = relationships.Where(item => string.Equals(item.Type, type, StringComparison.Ordinal)).ToList();
        if (matches.Count > 1 || required && matches.Count != 1)
        {
            throw new InvalidOperationException("Excel import package relationship multiplicity is invalid.");
        }

        return matches.SingleOrDefault();
    }

    private static void ValidateOptionalXmlPart(
        ZipArchive archive,
        IReadOnlyList<ValidatedRelationship> relationships,
        ContentTypeMap contentTypes,
        string relationshipType,
        string expectedTarget,
        string expectedContentType,
        XName expectedRoot,
        string invalidRootMessage)
    {
        var relationship = GetSingleRelationship(relationships, relationshipType, required: false);
        if (relationship is null)
        {
            return;
        }

        if (!string.Equals(relationship.TargetPath, expectedTarget, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Excel import relationship target binding is invalid.");
        }

        RequireContentType(contentTypes, relationship.TargetPath, expectedContentType);
        var document = LoadRequiredXml(
            archive,
            relationship.TargetPath,
            $"Optional XML entry '{relationship.TargetPath}' was not found.");
        EnsureRoot(document, expectedRoot, invalidRootMessage);
    }

    private static void ValidateOptionalWorkbookPart(
        ZipArchive archive,
        IReadOnlyList<ValidatedRelationship> relationships,
        ContentTypeMap contentTypes,
        string relationshipType,
        string expectedTarget,
        string expectedContentType)
    {
        var relationship = GetSingleRelationship(relationships, relationshipType, required: false);
        var entryExists = archive.GetEntry(expectedTarget) is not null;
        if ((relationship is not null) != entryExists)
        {
            throw new InvalidOperationException("Excel import optional workbook part binding is invalid.");
        }

        if (relationship is null)
        {
            return;
        }

        RequireTarget(relationship, expectedTarget);
        RequireContentType(contentTypes, relationship.TargetPath, expectedContentType);
    }

    private static void RequireTarget(ValidatedRelationship relationship, string expectedTarget)
    {
        if (!string.Equals(relationship.TargetPath, expectedTarget, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Excel import relationship target binding is invalid.");
        }
    }

    private static void RequireContentType(ContentTypeMap contentTypes, string path, string expectedContentType)
    {
        if (!contentTypes.Overrides.TryGetValue(path, out var actualContentType) ||
            !string.Equals(actualContentType, expectedContentType, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Excel import part content type binding is invalid.");
        }
    }

    private static void ValidateWorksheetContentType(ZipArchive archive, string worksheetPath)
    {
        var contentTypes = LoadRequiredXml(archive, "[Content_Types].xml", "Excel content types entry was not found.");
        EnsureRoot(contentTypes, ContentTypeNamespace + "Types", "Excel import content types root is invalid.");
        var worksheetOverride = contentTypes.Root?
            .Elements(ContentTypeNamespace + "Override")
            .SingleOrDefault(item => string.Equals(
                item.Attribute("PartName")?.Value?.TrimStart('/'),
                worksheetPath,
                StringComparison.OrdinalIgnoreCase));
        if (!string.Equals(worksheetOverride?.Attribute("ContentType")?.Value, WorksheetContentType, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Excel import worksheet content type is invalid or unsupported.");
        }
    }

    private static XDocument LoadRequiredXml(ZipArchive archive, string path, string errorMessage)
    {
        var entry = archive.GetEntry(path) ?? throw new InvalidOperationException(errorMessage);
        return LoadXml(entry);
    }

    private static XDocument LoadXml(ZipArchiveEntry entry)
    {
        if (entry.Length > MaxXmlCharacters)
        {
            throw new InvalidOperationException("Excel import XML part exceeds the supported boundary.");
        }

        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxXmlCharacters,
            MaxCharactersFromEntities = 0
        });
        return XDocument.Load(reader, LoadOptions.None);
    }

    private static void EnsureRoot(XDocument document, XName expectedName, string errorMessage)
    {
        if (document.Root?.Name != expectedName)
        {
            throw new InvalidOperationException(errorMessage);
        }
    }

    private static IReadOnlyList<string> LoadSharedStrings(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return [];
        }

        var document = LoadXml(entry);
        EnsureRoot(document, SpreadsheetNamespace + "sst", "Excel import shared strings root is invalid.");
        var items = document.Root?
            .Elements(SpreadsheetNamespace + "si")
            .ToList() ?? [];
        if (items.Count > MaxRows * MaxColumns)
        {
            throw new InvalidOperationException("Excel import shared string count exceeds the supported boundary.");
        }

        return items.Select(ReadSharedStringItem).ToList();
    }

    private static IReadOnlyList<TemporalStyleKind?> LoadStyles(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/styles.xml");
        if (entry is null)
        {
            return [];
        }

        var document = LoadXml(entry);
        EnsureRoot(document, SpreadsheetNamespace + "styleSheet", "Excel import styles root is invalid.");
        var numberFormatContainers = document.Root!
            .Elements(SpreadsheetNamespace + "numFmts")
            .ToList();
        if (numberFormatContainers.Count > 1)
        {
            throw new InvalidOperationException("Excel import styles contain malformed number-format metadata.");
        }

        var customFormatItems = numberFormatContainers.SingleOrDefault()?
            .Elements(SpreadsheetNamespace + "numFmt")
            .ToList() ?? [];
        if (numberFormatContainers.Count == 1 &&
            (numberFormatContainers[0].Attributes().Any(attribute => attribute.Name != "count") ||
             numberFormatContainers[0].Elements().Any(element => element.Name != SpreadsheetNamespace + "numFmt") ||
             ParseRequiredNonNegativeIntAttribute(numberFormatContainers[0], "count") != customFormatItems.Count))
        {
            throw new InvalidOperationException("Excel import styles contain malformed number-format metadata.");
        }

        var customFormats = new Dictionary<int, string>();
        foreach (var format in customFormatItems)
        {
            var id = ParseRequiredNonNegativeIntAttribute(format, "numFmtId");
            var code = format.Attribute("formatCode")?.Value;
            if (id < 164 || string.IsNullOrWhiteSpace(code) || format.HasElements ||
                !string.IsNullOrWhiteSpace(format.Value) ||
                format.Attributes().Any(attribute => attribute.Name != "numFmtId" && attribute.Name != "formatCode") ||
                !customFormats.TryAdd(id, code))
            {
                throw new InvalidOperationException("Excel import styles contain an invalid or duplicate number format.");
            }
        }

        var fontCount = ReadOptionalStyleCollectionCount(document.Root, "fonts", "font");
        var fillCount = ReadOptionalStyleCollectionCount(document.Root, "fills", "fill");
        var borderCount = ReadOptionalStyleCollectionCount(document.Root, "borders", "border");
        var baseStyleCount = ReadOptionalStyleCollectionCount(document.Root, "cellStyleXfs", "xf");
        foreach (var baseStyle in document.Root
                     .Elements(SpreadsheetNamespace + "cellStyleXfs")
                     .SingleOrDefault()?
                     .Elements(SpreadsheetNamespace + "xf") ?? [])
        {
            ValidateStyleFormatMetadata(
                baseStyle,
                customFormats,
                fontCount,
                fillCount,
                borderCount,
                baseStyleCount);
        }

        var cellFormatContainers = document.Root
            .Elements(SpreadsheetNamespace + "cellXfs")
            .ToList();
        if (cellFormatContainers.Count != 1 ||
            cellFormatContainers[0].Attributes().Any(attribute => attribute.Name != "count") ||
            cellFormatContainers[0].Elements().Any(element => element.Name != SpreadsheetNamespace + "xf"))
        {
            throw new InvalidOperationException("Excel import styles must contain exactly one cellXfs collection.");
        }

        var cellFormats = cellFormatContainers[0]
            .Elements(SpreadsheetNamespace + "xf")
            .ToList();
        var declaredCellFormatCount = ParseRequiredNonNegativeIntAttribute(cellFormatContainers[0], "count");
        if (cellFormats.Count == 0 || cellFormats.Count > MaxColumns * 4 ||
            declaredCellFormatCount != cellFormats.Count)
        {
            throw new InvalidOperationException("Excel import styles contain an invalid cellXfs count.");
        }

        var result = new TemporalStyleKind?[cellFormats.Count];
        for (var index = 0; index < cellFormats.Count; index++)
        {
            var cellFormat = cellFormats[index];
            var numberFormatId = ValidateStyleFormatMetadata(
                cellFormat,
                customFormats,
                fontCount,
                fillCount,
                borderCount,
                baseStyleCount);
            var formatCode = customFormats.GetValueOrDefault(numberFormatId, string.Empty);
            result[index] = ClassifyDateStyle(numberFormatId, formatCode);
        }

        return result;
    }

    private static TemporalStyleKind? ClassifyDateStyle(int numberFormatId, string customFormatCode)
    {
        if (numberFormatId is >= 14 and <= 17)
        {
            return TemporalStyleKind.Date;
        }

        if (numberFormatId is >= 18 and <= 21 or 45 or 47)
        {
            return TemporalStyleKind.Time;
        }

        if (numberFormatId == 22)
        {
            return TemporalStyleKind.DateTime;
        }

        if (numberFormatId == 46)
        {
            return TemporalStyleKind.Elapsed;
        }

        if (numberFormatId is >= 27 and <= 36 or >= 50 and <= 58 or >= 71 and <= 81)
        {
            throw new InvalidOperationException(
                $"Excel import styles contain unsupported locale-specific date/time format '{numberFormatId}'.");
        }

        return numberFormatId >= 164
            ? ClassifyCustomDateStyle(customFormatCode)
            : null;
    }

    private static TemporalStyleKind? ClassifyCustomDateStyle(string formatCode)
    {
        var sections = new List<TemporalStyleKind?>();
        var hasDateToken = false;
        var hasMonthOrMinuteToken = false;
        var hasTimeToken = false;
        var hasElapsedToken = false;
        var inQuotedLiteral = false;

        void CompleteSection()
        {
            if (hasElapsedToken && hasDateToken)
            {
                throw new InvalidOperationException("Excel import styles contain ambiguous mixed date/time format sections.");
            }

            sections.Add(hasElapsedToken
                ? TemporalStyleKind.Elapsed
                : hasTimeToken
                    ? hasDateToken ? TemporalStyleKind.DateTime : TemporalStyleKind.Time
                    : hasDateToken || hasMonthOrMinuteToken
                        ? TemporalStyleKind.Date
                        : null);
            hasDateToken = false;
            hasMonthOrMinuteToken = false;
            hasTimeToken = false;
            hasElapsedToken = false;
        }

        for (var index = 0; index < formatCode.Length; index++)
        {
            var character = formatCode[index];
            if (character == '"')
            {
                inQuotedLiteral = !inQuotedLiteral;
                continue;
            }

            if (inQuotedLiteral)
            {
                continue;
            }

            if (character is '\\' or '_' or '*')
            {
                if (++index >= formatCode.Length)
                {
                    throw new InvalidOperationException("Excel import styles contain malformed number-format escaping.");
                }

                continue;
            }

            if (character == '[')
            {
                var closingBracket = formatCode.IndexOf(']', index + 1);
                if (closingBracket < 0)
                {
                    throw new InvalidOperationException("Excel import styles contain malformed number-format brackets.");
                }

                var bracketToken = formatCode[(index + 1)..closingBracket];
                if (IsElapsedTimeToken(bracketToken))
                {
                    hasElapsedToken = true;
                }
                else if (!IsSupportedColorToken(bracketToken))
                {
                    throw new InvalidOperationException(
                        "Excel import styles contain unsupported number-format bracket metadata.");
                }

                index = closingBracket;
                continue;
            }

            if (character == ']')
            {
                throw new InvalidOperationException("Excel import styles contain malformed number-format brackets.");
            }

            if (character == ';')
            {
                CompleteSection();
                if (sections.Count == 4)
                {
                    throw new InvalidOperationException("Excel import styles contain too many number-format sections.");
                }

                continue;
            }

            if (MatchesToken(formatCode, index, "AM/PM"))
            {
                hasTimeToken = true;
                index += "AM/PM".Length - 1;
                continue;
            }

            if (MatchesToken(formatCode, index, "A/P"))
            {
                hasTimeToken = true;
                index += "A/P".Length - 1;
                continue;
            }

            switch (char.ToLowerInvariant(character))
            {
                case 'y':
                case 'd':
                    hasDateToken = true;
                    break;
                case 'm':
                    hasMonthOrMinuteToken = true;
                    break;
                case 'h':
                case 's':
                    hasTimeToken = true;
                    break;
            }
        }

        if (inQuotedLiteral)
        {
            throw new InvalidOperationException("Excel import styles contain an unterminated number-format literal.");
        }

        CompleteSection();
        var numericSections = sections.Count == 4 ? sections.Take(3).ToList() : sections;
        var temporalSections = numericSections.Where(section => section is not null).ToList();
        if (temporalSections.Count == 0)
        {
            return null;
        }

        if (temporalSections.Count != numericSections.Count ||
            temporalSections.Select(section => section!.Value).Distinct().Count() != 1)
        {
            throw new InvalidOperationException("Excel import styles contain ambiguous mixed date/time format sections.");
        }

        return temporalSections[0];
    }

    private static bool IsElapsedTimeToken(string token)
    {
        if (token.Length is < 1 or > 2 || token.Any(character =>
                char.ToLowerInvariant(character) is not ('h' or 'm' or 's')))
        {
            return false;
        }

        var normalized = token.ToLowerInvariant();
        return normalized.All(character => character == normalized[0]);
    }

    private static bool IsSupportedColorToken(string token)
    {
        return token.Equals("Black", StringComparison.OrdinalIgnoreCase) ||
               token.Equals("Blue", StringComparison.OrdinalIgnoreCase) ||
               token.Equals("Cyan", StringComparison.OrdinalIgnoreCase) ||
               token.Equals("Green", StringComparison.OrdinalIgnoreCase) ||
               token.Equals("Magenta", StringComparison.OrdinalIgnoreCase) ||
               token.Equals("Red", StringComparison.OrdinalIgnoreCase) ||
               token.Equals("White", StringComparison.OrdinalIgnoreCase) ||
               token.Equals("Yellow", StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesToken(string value, int startIndex, string token) =>
        startIndex <= value.Length - token.Length &&
        value.AsSpan(startIndex, token.Length).Equals(token, StringComparison.OrdinalIgnoreCase);

    private static int ValidateStyleFormatMetadata(
        XElement cellFormat,
        IReadOnlyDictionary<int, string> customFormats,
        int? fontCount,
        int? fillCount,
        int? borderCount,
        int? baseStyleCount)
    {
        var supportedAttributes = new HashSet<XName>
        {
            "numFmtId",
            "fontId",
            "fillId",
            "borderId",
            "xfId",
            "applyNumberFormat",
            "applyFont",
            "applyFill",
            "applyBorder",
            "applyAlignment",
            "applyProtection",
            "quotePrefix",
            "pivotButton"
        };
        if (cellFormat.Attributes().Any(attribute => !supportedAttributes.Contains(attribute.Name)))
        {
            throw new InvalidOperationException("Excel import styles contain malformed cell-format metadata.");
        }

        var supportedChildren = new HashSet<XName>
        {
            SpreadsheetNamespace + "alignment",
            SpreadsheetNamespace + "protection",
            SpreadsheetNamespace + "extLst"
        };
        var childNames = new HashSet<XName>();
        if (cellFormat.Elements().Any(child =>
                !supportedChildren.Contains(child.Name) || !childNames.Add(child.Name)))
        {
            throw new InvalidOperationException("Excel import styles contain unsupported cell-format child metadata.");
        }

        var numberFormatId = ParseRequiredNonNegativeIntAttribute(cellFormat, "numFmtId");
        if (numberFormatId >= 164 && !customFormats.ContainsKey(numberFormatId))
        {
            throw new InvalidOperationException("Excel import styles contain an undefined custom number-format reference.");
        }

        ValidateOptionalStyleReference(cellFormat, "fontId", fontCount);
        ValidateOptionalStyleReference(cellFormat, "fillId", fillCount);
        ValidateOptionalStyleReference(cellFormat, "borderId", borderCount);
        ValidateOptionalStyleReference(cellFormat, "xfId", baseStyleCount);
        ValidateOptionalBooleanAttributes(
            cellFormat,
            "applyNumberFormat",
            "applyFont",
            "applyFill",
            "applyBorder",
            "applyAlignment",
            "applyProtection",
            "quotePrefix",
            "pivotButton");
        return numberFormatId;
    }

    private static int? ReadOptionalStyleCollectionCount(
        XElement root,
        string containerName,
        string itemName)
    {
        var containers = root.Elements(SpreadsheetNamespace + containerName).ToList();
        if (containers.Count == 0)
        {
            return null;
        }

        if (containers.Count != 1 ||
            containers[0].Attributes().Any(attribute => attribute.Name != "count") ||
            containers[0].Elements().Any(element => element.Name != SpreadsheetNamespace + itemName))
        {
            throw new InvalidOperationException($"Excel import styles contain malformed '{containerName}' metadata.");
        }

        var items = containers[0].Elements(SpreadsheetNamespace + itemName).ToList();
        var declaredCount = ParseRequiredNonNegativeIntAttribute(containers[0], "count");
        if (declaredCount != items.Count || items.Count > MaxColumns * 4)
        {
            throw new InvalidOperationException($"Excel import styles contain an invalid '{containerName}' count.");
        }

        return items.Count;
    }

    private static int ParseRequiredNonNegativeIntAttribute(XElement element, string name)
    {
        if (!int.TryParse(element.Attribute(name)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ||
            value < 0)
        {
            throw new InvalidOperationException($"Excel import styles contain an invalid '{name}' attribute.");
        }

        return value;
    }

    private static void ValidateOptionalStyleReference(XElement element, string name, int? collectionCount)
    {
        if (element.Attribute(name) is null)
        {
            return;
        }

        var index = ParseRequiredNonNegativeIntAttribute(element, name);
        if (collectionCount is null || index >= collectionCount.Value)
        {
            throw new InvalidOperationException($"Excel import styles contain a dangling '{name}' reference.");
        }
    }

    private static void ValidateOptionalBooleanAttributes(XElement element, params string[] names)
    {
        foreach (var name in names.Where(name => element.Attribute(name) is not null))
        {
            ParseBooleanAttribute(element, name);
        }
    }

    private static bool ParseBooleanAttribute(XElement? element, string name)
    {
        var raw = element?.Attribute(name)?.Value;
        return raw switch
        {
            null or "0" or "false" => false,
            "1" or "true" => true,
            _ => throw new InvalidOperationException($"Excel import workbook contains invalid '{name}' metadata.")
        };
    }

    private static string ReadSharedStringItem(XElement item)
    {
        var directText = item.Element(SpreadsheetNamespace + "t")?.Value;
        return directText ?? string.Concat(item.Descendants(SpreadsheetNamespace + "t").Select(element => element.Value));
    }

    private static IReadOnlyList<IReadOnlyList<string>> ReadRows(
        XDocument worksheet,
        IReadOnlyList<string> sharedStrings,
        IReadOnlyList<TemporalStyleKind?> styles,
        bool uses1904DateSystem)
    {
        var rows = worksheet.Root?
            .Element(SpreadsheetNamespace + "sheetData")?
            .Elements(SpreadsheetNamespace + "row")
            .ToList() ?? [];
        if (rows.Count > MaxRows)
        {
            throw new InvalidOperationException("Excel import worksheet row count exceeds the supported boundary.");
        }

        var rowValues = new List<IReadOnlyList<string>>(rows.Count);
        var maxColumnCount = 0;
        var previousRowReference = 0;
        foreach (var row in rows)
        {
            if (!int.TryParse(row.Attribute("r")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var rowReference) ||
                rowReference <= 0 || rowReference > MaxRows)
            {
                throw new InvalidOperationException("Excel import worksheet contains an invalid row reference.");
            }

            if (rowReference <= previousRowReference)
            {
                throw new InvalidOperationException("Excel import worksheet row references must be strictly increasing.");
            }

            while (rowValues.Count < rowReference - 1)
            {
                rowValues.Add(Array.Empty<string>());
            }

            previousRowReference = rowReference;

            var cells = row.Elements(SpreadsheetNamespace + "c").ToList();
            if (cells.Count > MaxColumns)
            {
                throw new InvalidOperationException("Excel import worksheet column count exceeds the supported boundary.");
            }

            var valuesByColumn = new SortedDictionary<int, string>();
            foreach (var cell in cells)
            {
                if (cell.Element(SpreadsheetNamespace + "f") is not null)
                {
                    throw new InvalidOperationException("Excel import workbook contains a formula cell. Formula cells are not supported.");
                }

                var cellReference = ParseCellReference(cell.Attribute("r")?.Value);
                if (cellReference.RowIndex != rowReference)
                {
                    throw new InvalidOperationException("Excel import worksheet cell reference does not match its row.");
                }

                if (!valuesByColumn.TryAdd(
                        cellReference.ColumnIndex,
                        ReadCellValue(cell, sharedStrings, styles, uses1904DateSystem)))
                {
                    throw new InvalidOperationException("Excel import worksheet contains a duplicate cell reference.");
                }
            }

            if (valuesByColumn.Count == 0)
            {
                rowValues.Add([]);
                continue;
            }

            var rowColumnCount = valuesByColumn.Keys.Max();
            maxColumnCount = Math.Max(maxColumnCount, rowColumnCount);
            var values = new string[rowColumnCount];
            foreach (var (columnIndex, value) in valuesByColumn)
            {
                values[columnIndex - 1] = value;
            }

            rowValues.Add(values.Select(value => value ?? string.Empty).ToList());
        }

        if (rowValues.Count == 0)
        {
            return [];
        }

        return rowValues.Select(row => Pad(row, maxColumnCount).ToList()).ToList();
    }

    private static string ReadCellValue(
        XElement cell,
        IReadOnlyList<string> sharedStrings,
        IReadOnlyList<TemporalStyleKind?> styles,
        bool uses1904DateSystem)
    {
        var type = cell.Attribute("t")?.Value;
        if (type is not null && type is not ("n" or "s" or "b" or "inlineStr" or "str" or "d" or "e"))
        {
            throw new InvalidOperationException($"Excel import worksheet contains unsupported cell type '{type}'.");
        }

        if (string.Equals(type, "e", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Excel import worksheet contains an error cell.");
        }

        int? styleIndex = null;
        var rawStyleIndex = cell.Attribute("s")?.Value;
        if (rawStyleIndex is not null)
        {
            if (!int.TryParse(rawStyleIndex, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedStyleIndex) ||
                parsedStyleIndex < 0 || parsedStyleIndex >= styles.Count)
            {
                throw new InvalidOperationException("Excel import worksheet contains an invalid or dangling style index.");
            }

            styleIndex = parsedStyleIndex;
        }

        if (string.Equals(type, "inlineStr", StringComparison.Ordinal))
        {
            return string.Concat(cell.Descendants(SpreadsheetNamespace + "t").Select(element => element.Value));
        }

        var rawValue = cell.Element(SpreadsheetNamespace + "v")?.Value;
        if (string.IsNullOrEmpty(rawValue))
        {
            return type switch
            {
                "b" => throw new InvalidOperationException("Excel import worksheet contains an invalid boolean cell."),
                "s" => throw new InvalidOperationException("Excel import worksheet contains an invalid shared string cell."),
                "d" => throw new InvalidOperationException("Excel import worksheet contains an invalid ISO date cell."),
                _ => string.Empty
            };
        }

        if ((type is null || string.Equals(type, "n", StringComparison.Ordinal)) &&
            styleIndex is not null && styles[styleIndex.Value] is TemporalStyleKind temporalStyle)
        {
            if (!double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var serialDate) ||
                !double.IsFinite(serialDate))
            {
                throw new InvalidOperationException("Excel import worksheet contains an invalid date cell.");
            }

            try
            {
                return NormalizeTemporalValue(serialDate, temporalStyle, uses1904DateSystem);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException("Excel import worksheet contains an invalid date cell.", exception);
            }
        }

        if ((type is null || string.Equals(type, "n", StringComparison.Ordinal)) &&
            (!double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var numericValue) ||
             !double.IsFinite(numericValue)))
        {
            throw new InvalidOperationException("Excel import worksheet contains an invalid numeric cell.");
        }

        return type switch
        {
            null or "n" => rawValue,
            "s" => int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) &&
                   index >= 0 && index < sharedStrings.Count
                ? sharedStrings[index]
                : throw new InvalidOperationException($"Excel import shared string index '{rawValue}' is invalid."),
            "b" when rawValue == "1" => "true",
            "b" when rawValue == "0" => "false",
            "b" => throw new InvalidOperationException("Excel import worksheet contains an invalid boolean cell."),
            "str" => rawValue,
            "d" => NormalizeIsoDate(rawValue),
            _ => throw new InvalidOperationException($"Excel import worksheet contains unsupported cell type '{type}'.")
        };
    }

    private static string NormalizeTemporalValue(
        double serialDate,
        TemporalStyleKind temporalStyle,
        bool uses1904DateSystem)
    {
        if (serialDate < 0)
        {
            throw new InvalidOperationException("Excel import worksheet contains an invalid date cell.");
        }

        if (temporalStyle == TemporalStyleKind.Time)
        {
            var seconds = RoundSeconds((serialDate - Math.Floor(serialDate)) * TimeSpan.SecondsPerDay);
            seconds %= TimeSpan.SecondsPerDay;
            return $"{seconds / TimeSpan.SecondsPerHour:00}:{seconds / TimeSpan.SecondsPerMinute % 60:00}:{seconds % 60:00}";
        }

        if (temporalStyle == TemporalStyleKind.Elapsed)
        {
            var seconds = RoundSeconds(serialDate * TimeSpan.SecondsPerDay);
            return $"{seconds / TimeSpan.SecondsPerHour}:{seconds / TimeSpan.SecondsPerMinute % 60:00}:{seconds % 60:00}";
        }

        DateTime value;
        if (uses1904DateSystem)
        {
            value = new DateTime(1904, 1, 1).AddDays(serialDate);
        }
        else
        {
            if (serialDate < 1 || serialDate is >= 60 and < 61)
            {
                throw new InvalidOperationException("Excel import worksheet contains an invalid 1900-system date cell.");
            }

            value = DateTime.FromOADate(serialDate < 60 ? serialDate + 1 : serialDate);
        }

        return value.ToString(
            temporalStyle == TemporalStyleKind.DateTime ? "yyyy-MM-ddTHH:mm:ss" : "yyyy-MM-dd",
            CultureInfo.InvariantCulture);
    }

    private static long RoundSeconds(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds >= long.MaxValue)
        {
            throw new InvalidOperationException("Excel import worksheet contains an out-of-range time cell.");
        }

        try
        {
            return checked((long)Math.Round(seconds, MidpointRounding.AwayFromZero));
        }
        catch (OverflowException exception)
        {
            throw new InvalidOperationException(
                "Excel import worksheet contains an out-of-range time cell.",
                exception);
        }
    }

    private static string NormalizeIsoDate(string rawValue)
    {
        if (!DateTimeOffset.TryParse(rawValue, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value))
        {
            throw new InvalidOperationException("Excel import worksheet contains an invalid ISO date cell.");
        }

        return rawValue.Contains('T', StringComparison.Ordinal)
            ? value.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)
            : value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string ResolveWorksheetPath(string target)
    {
        var normalized = target.Replace('\\', '/');
        if (normalized.Contains("..", StringComparison.Ordinal) || Uri.TryCreate(normalized, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("Excel import worksheet relationship target is invalid.");
        }

        normalized = normalized.TrimStart('/');
        var path = normalized.StartsWith("xl/", StringComparison.OrdinalIgnoreCase) ? normalized : $"xl/{normalized}";
        if (!path.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Excel import worksheet relationship target is invalid.");
        }

        return path;
    }

    private static (int ColumnIndex, int RowIndex) ParseCellReference(string? cellReference)
    {
        if (string.IsNullOrWhiteSpace(cellReference))
        {
            throw new InvalidOperationException("Excel import worksheet contains a cell without a reference.");
        }

        var index = 0;
        var position = 0;
        while (position < cellReference.Length)
        {
            var character = char.ToUpperInvariant(cellReference[position]);
            if (character is < 'A' or > 'Z')
            {
                break;
            }

            var characterValue = character - 'A' + 1;
            if (index > (MaxColumns - characterValue) / 26)
            {
                throw new InvalidOperationException("Excel import worksheet column count exceeds the supported boundary.");
            }

            index = (index * 26) + characterValue;
            position++;
        }

        if (index <= 0 || position == cellReference.Length ||
            !int.TryParse(
                cellReference[position..],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var rowIndex) ||
            rowIndex <= 0 || rowIndex > MaxRows)
        {
            throw new InvalidOperationException($"Excel import worksheet contains invalid cell reference '{cellReference}'.");
        }

        return (index, rowIndex);
    }

    private static IEnumerable<string> Pad(IReadOnlyList<string> row, int count)
    {
        for (var index = 0; index < count; index++)
        {
            yield return index < row.Count ? row[index] : string.Empty;
        }
    }

    private static string WriteCsv(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var builder = new StringBuilder();
        foreach (var row in rows)
        {
            builder.AppendLine(string.Join(",", row.Select(EscapeCsv)));
        }

        return builder.ToString();
    }

    private static string EscapeCsv(string value)
    {
        var mustQuote = value.Contains(',', StringComparison.Ordinal) ||
                        value.Contains('"', StringComparison.Ordinal) ||
                        value.Contains('\r', StringComparison.Ordinal) ||
                        value.Contains('\n', StringComparison.Ordinal);
        var escaped = value.Replace("\"", "\"\"", StringComparison.Ordinal);
        return mustQuote ? $"\"{escaped}\"" : escaped;
    }

    private enum TemporalStyleKind
    {
        Date,
        DateTime,
        Time,
        Elapsed
    }

    private sealed record ValidatedRelationship(string Id, string Type, string TargetPath);

    private sealed record ContentTypeMap(
        IReadOnlyDictionary<string, string> Defaults,
        IReadOnlyDictionary<string, string> Overrides);
}
