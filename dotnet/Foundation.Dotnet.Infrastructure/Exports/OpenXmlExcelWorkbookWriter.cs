using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Foundation.Dotnet.Application.Exports;
using Foundation.Dotnet.Application.TableQueries;

namespace Foundation.Dotnet.Infrastructure.Exports;

public sealed class OpenXmlExcelWorkbookWriter : IExcelWorkbookWriter
{
    public const string ExcelMimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public Task<ExcelWorkbookWriteResult> WriteAsync(
        ExcelWorkbookWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaximumBytes <= 0)
        {
            throw new InvalidOperationException("The Excel workbook byte limit is invalid.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var worksheets = request.Worksheets.Count == 0
            ? throw new InvalidOperationException("At least one worksheet is required.")
            : request.Worksheets.ToList();

        var textColors = ValidatePalette(request.Options);

        using var stream = new BoundedMemoryStream(request.MaximumBytes, cancellationToken);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WritePackageEntries(archive, worksheets, request.Options, textColors, cancellationToken);

            for (var index = 0; index < worksheets.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteWorksheetEntry(
                    archive,
                    $"xl/worksheets/sheet{index + 1}.xml",
                    worksheets[index],
                    request.Options.EnableSemanticCellTones,
                    textColors,
                    request.Options.CreatedUtc,
                    cancellationToken);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new ExcelWorkbookWriteResult(
            stream.ToArray(),
            ExcelMimeType,
            ".xlsx",
            worksheets.Count));
    }

    private static ExcelTextCellColor[] ValidatePalette(ExcelWorkbookOptions options)
    {
        var textColors = options.TextCellColors.ToArray();
        if (textColors.Length > 16 || textColors.Distinct().Count() != textColors.Length ||
            textColors.Any(color => !IsOpaqueArgb(color.TextArgb) || !IsOpaqueArgb(color.FillArgb)) ||
            (textColors.Length > 0 && !options.EnableSemanticCellTones))
        {
            throw new InvalidOperationException("The Excel text colour palette is invalid.");
        }
        return textColors;
    }

    private static void WritePackageEntries(
        ZipArchive archive, IReadOnlyList<ExcelWorksheetWriteRequest> worksheets, ExcelWorkbookOptions options,
        ExcelTextCellColor[] textColors, CancellationToken cancellationToken)
    {
        WriteTextEntry(archive, "[Content_Types].xml", CreateContentTypes(worksheets.Count), options.CreatedUtc, cancellationToken);
        WriteTextEntry(archive, "_rels/.rels", CreateRootRelationships(), options.CreatedUtc, cancellationToken);
        WriteTextEntry(archive, "docProps/core.xml", CreateCoreProperties(options), options.CreatedUtc, cancellationToken);
        WriteTextEntry(archive, "docProps/app.xml", CreateAppProperties(), options.CreatedUtc, cancellationToken);
        WriteTextEntry(archive, "xl/workbook.xml", CreateWorkbook(worksheets), options.CreatedUtc, cancellationToken);
        WriteTextEntry(archive, "xl/_rels/workbook.xml.rels", CreateWorkbookRelationships(worksheets.Count), options.CreatedUtc, cancellationToken);
        WriteTextEntry(
            archive,
            "xl/styles.xml",
            CreateStyles(options.EnableSemanticCellTones, textColors),
            options.CreatedUtc,
            cancellationToken);
    }

    private static string CreateContentTypes(int worksheetCount)
    {
        var builder = new StringBuilder();
        builder.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.AppendLine("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        builder.AppendLine("""  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        builder.AppendLine("""  <Default Extension="xml" ContentType="application/xml"/>""");
        builder.AppendLine("""  <Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/>""");
        builder.AppendLine("""  <Override PartName="/docProps/app.xml" ContentType="application/vnd.openxmlformats-officedocument.extended-properties+xml"/>""");
        builder.AppendLine("""  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        builder.AppendLine("""  <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");

        for (var index = 1; index <= worksheetCount; index++)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"""  <Override PartName="/xl/worksheets/sheet{index}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        }

        builder.AppendLine("</Types>");
        return builder.ToString();
    }

    private static string CreateRootRelationships() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
          <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="docProps/core.xml"/>
          <Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties" Target="docProps/app.xml"/>
        </Relationships>
        """;

    private static string CreateCoreProperties(ExcelWorkbookOptions options)
    {
        var creator = SecurityElement.Escape(options.Creator ?? "Foundation");
        var created = options.CreatedUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);
        return $$"""
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:dcterms="http://purl.org/dc/terms/" xmlns:dcmitype="http://purl.org/dc/dcmitype/" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <dc:creator>{{creator}}</dc:creator>
          <cp:lastModifiedBy>{{creator}}</cp:lastModifiedBy>
          <dcterms:created xsi:type="dcterms:W3CDTF">{{created}}</dcterms:created>
          <dcterms:modified xsi:type="dcterms:W3CDTF">{{created}}</dcterms:modified>
        </cp:coreProperties>
        """;
    }

    private static string CreateAppProperties() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties" xmlns:vt="http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes">
          <Application>Foundation</Application>
        </Properties>
        """;

    private static string CreateWorkbook(IReadOnlyList<ExcelWorksheetWriteRequest> worksheets)
    {
        var settings = CreateXmlWriterSettings();
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, settings))
        {
            writer.WriteStartDocument(true);
            writer.WriteStartElement("workbook", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
            writer.WriteAttributeString("xmlns", "r", null, "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
            writer.WriteStartElement("sheets");
            for (var index = 0; index < worksheets.Count; index++)
            {
                writer.WriteStartElement("sheet");
                writer.WriteAttributeString("name", SanitizeWorksheetName(worksheets[index].Name));
                writer.WriteAttributeString("sheetId", (index + 1).ToString(CultureInfo.InvariantCulture));
                writer.WriteAttributeString("r", "id", null, $"rId{index + 1}");
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string CreateWorkbookRelationships(int worksheetCount)
    {
        var builder = new StringBuilder();
        builder.AppendLine("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        builder.AppendLine("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        for (var index = 0; index < worksheetCount; index++)
        {
            builder.AppendLine(CultureInfo.InvariantCulture, $"""  <Relationship Id="rId{index + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{index + 1}.xml"/>""");
        }

        builder.AppendLine(CultureInfo.InvariantCulture, $"""  <Relationship Id="rId{worksheetCount + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");
        builder.AppendLine("</Relationships>");
        return builder.ToString();
    }

    private const int FirstCustomTextStyle = 21;

    private static bool IsOpaqueArgb(string? color) =>
        color is { Length: 8 } && color.StartsWith("FF", StringComparison.OrdinalIgnoreCase) && color.All(Uri.IsHexDigit);

    private static string CreateStyles(bool enableSemanticCellTones, ExcelTextCellColor[] textColors)
    {
        var styles = enableSemanticCellTones ? CreateSemanticStyles() : CreateStyles();
        if (textColors.Length == 0)
        {
            return styles;
        }

        var root = XElement.Parse(styles);
        var ns = root.Name.Namespace;
        var fonts = root.Element(ns + "fonts")!;
        var fills = root.Element(ns + "fills")!;
        var cellFormats = root.Element(ns + "cellXfs")!;
        var fontId = fonts.Elements().Count();
        var fillId = fills.Elements().Count();
        foreach (var color in textColors)
        {
            fonts.Add(new XElement(ns + "font",
                new XElement(ns + "color", new XAttribute("rgb", color.TextArgb.ToUpperInvariant()))));
            fills.Add(new XElement(ns + "fill", new XElement(ns + "patternFill",
                new XAttribute("patternType", "solid"),
                new XElement(ns + "fgColor", new XAttribute("rgb", color.FillArgb.ToUpperInvariant())),
                new XElement(ns + "bgColor", new XAttribute("indexed", 64)))));
            cellFormats.Add(new XElement(ns + "xf",
                new XAttribute("numFmtId", 0), new XAttribute("fontId", fontId++),
                new XAttribute("fillId", fillId++), new XAttribute("borderId", 0),
                new XAttribute("xfId", 0), new XAttribute("applyFont", 1), new XAttribute("applyFill", 1)));
        }

        fonts.SetAttributeValue("count", fontId);
        fills.SetAttributeValue("count", fillId);
        cellFormats.SetAttributeValue("count", FirstCustomTextStyle + textColors.Length);
        return root.ToString(SaveOptions.DisableFormatting);
    }

    private static string CreateStyles() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <numFmts count="3">
            <numFmt numFmtId="164" formatCode="yyyy-mm-dd"/>
            <numFmt numFmtId="165" formatCode="yyyy-mm-dd hh:mm:ss"/>
            <numFmt numFmtId="166" formatCode="0.########"/>
          </numFmts>
          <fonts count="2"><font/><font><b/></font></fonts>
          <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
          <borders count="1"><border/></borders>
          <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
          <cellXfs count="6">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
            <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
            <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="166" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
          </cellXfs>
          <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
        </styleSheet>
        """;

    private static string CreateSemanticStyles() =>
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <numFmts count="3">
            <numFmt numFmtId="164" formatCode="yyyy-mm-dd"/>
            <numFmt numFmtId="165" formatCode="yyyy-mm-dd hh:mm:ss"/>
            <numFmt numFmtId="166" formatCode="0.########"/>
          </numFmts>
          <fonts count="5">
            <font/>
            <font><b/></font>
            <font><color rgb="FF006100"/></font>
            <font><color rgb="FF9C5700"/></font>
            <font><color rgb="FF9C0006"/></font>
          </fonts>
          <fills count="5">
            <fill><patternFill patternType="none"/></fill>
            <fill><patternFill patternType="gray125"/></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FFC6EFCE"/><bgColor indexed="64"/></patternFill></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FFFFEB9C"/><bgColor indexed="64"/></patternFill></fill>
            <fill><patternFill patternType="solid"><fgColor rgb="FFFFC7CE"/><bgColor indexed="64"/></patternFill></fill>
          </fills>
          <borders count="1"><border/></borders>
          <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
          <cellXfs count="21">
            <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
            <xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>
            <xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="166" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="0" fontId="2" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/>
            <xf numFmtId="0" fontId="3" fillId="3" borderId="0" xfId="0" applyFont="1" applyFill="1"/>
            <xf numFmtId="0" fontId="4" fillId="4" borderId="0" xfId="0" applyFont="1" applyFill="1"/>
            <xf numFmtId="164" fontId="2" fillId="2" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="164" fontId="3" fillId="3" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="164" fontId="4" fillId="4" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="165" fontId="2" fillId="2" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="165" fontId="3" fillId="3" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="165" fontId="4" fillId="4" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="4" fontId="2" fillId="2" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="4" fontId="3" fillId="3" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="4" fontId="4" fillId="4" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="166" fontId="2" fillId="2" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="166" fontId="3" fillId="3" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
            <xf numFmtId="166" fontId="4" fillId="4" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/>
          </cellXfs>
          <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
        </styleSheet>
        """;

    private static void WriteWorksheetEntry(
        ZipArchive archive,
        string path,
        ExcelWorksheetWriteRequest worksheet,
        bool enableSemanticCellTones,
        ExcelTextCellColor[] textColors,
        DateTimeOffset createdUtc,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var visibleColumns = worksheet.Columns.Where(column => column.Visible).ToList();
        if (visibleColumns.Count == 0)
        {
            throw new InvalidOperationException("At least one visible column is required.");
        }

        var widths = ExcelColumnWidthCalculator.CalculateWidths(
            worksheet.Columns,
            worksheet.Rows,
            worksheet.Options);
        cancellationToken.ThrowIfCancellationRequested();

        var rowCount = worksheet.Rows.Count + 1;
        var lastColumn = GetColumnName(visibleColumns.Count);
        var dimension = $"A1:{lastColumn}{Math.Max(1, rowCount)}";
        var entry = archive.CreateEntry(path, CompressionLevel.Fastest);
        entry.LastWriteTime = ZipTimestamp(createdUtc);
        using var stream = entry.Open();
        using (var writer = XmlWriter.Create(stream, CreateXmlWriterSettings()))
        {
            BeginWorksheet(writer, dimension, visibleColumns, widths, worksheet.Options, cancellationToken);
            for (var rowIndex = 0; rowIndex < worksheet.Rows.Count; rowIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteDataRow(
                    writer,
                    visibleColumns,
                    worksheet.Rows[rowIndex],
                    rowIndex + 2,
                    enableSemanticCellTones,
                    textColors,
                    cancellationToken);
            }

            EndWorksheet(writer, dimension, worksheet.Options.AutoFilter);
        }
    }

    private static void BeginWorksheet(XmlWriter writer, string dimension, IReadOnlyList<ExcelColumnDefinition> visibleColumns,
        IReadOnlyList<double> widths, ExcelWorksheetOptions options, CancellationToken cancellationToken)
    {
        writer.WriteStartDocument(true);
        writer.WriteStartElement("worksheet", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
        writer.WriteStartElement("dimension");
        writer.WriteAttributeString("ref", dimension);
        writer.WriteEndElement();

        if (options.FreezeHeaderRow)
        {
            writer.WriteStartElement("sheetViews");
            writer.WriteStartElement("sheetView");
            writer.WriteAttributeString("workbookViewId", "0");
            writer.WriteStartElement("pane");
            writer.WriteAttributeString("ySplit", "1");
            writer.WriteAttributeString("topLeftCell", "A2");
            writer.WriteAttributeString("activePane", "bottomLeft");
            writer.WriteAttributeString("state", "frozen");
            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndElement();
        }

        writer.WriteStartElement("cols");
        for (var index = 0; index < visibleColumns.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.WriteStartElement("col");
            writer.WriteAttributeString("min", (index + 1).ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("max", (index + 1).ToString(CultureInfo.InvariantCulture));
            writer.WriteAttributeString("width", widths[index].ToString("0.##", CultureInfo.InvariantCulture));
            writer.WriteAttributeString("customWidth", "1");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.WriteStartElement("sheetData");
        WriteHeaderRow(writer, visibleColumns, cancellationToken);
    }

    private static void EndWorksheet(XmlWriter writer, string dimension, bool autoFilter)
    {
        writer.WriteEndElement();

        if (autoFilter)
        {
            writer.WriteStartElement("autoFilter");
            writer.WriteAttributeString("ref", dimension);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    /// <summary>Writes a paged row source to a caller-owned stream. Worksheet.Rows supplies the width sample only.</summary>
    public static async Task WriteStreamingAsync(
        Stream destination, ExcelWorksheetWriteRequest worksheet, ExcelWorkbookOptions options, int totalRows,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows, CancellationToken cancellationToken = default)
    {
        const int sheetCapacity = 1_048_575; // Excel's remaining rows after the header.
        ArgumentOutOfRangeException.ThrowIfNegative(totalRows);
        cancellationToken.ThrowIfCancellationRequested();
        var columns = worksheet.Columns.Where(column => column.Visible).ToArray();
        if (columns.Length is 0 or > 16_384)
            throw new InvalidOperationException("The number of visible Excel columns is invalid.");
        var colors = ValidatePalette(options);
        var widths = ExcelColumnWidthCalculator.CalculateWidths(worksheet.Columns, worksheet.Rows, worksheet.Options);
        int sheetCount = totalRows == 0 ? 1 : 1 + (totalRows - 1) / sheetCapacity;
        var name = SanitizeWorksheetName(worksheet.Name);
        var sheets = Enumerable.Range(1, sheetCount).Select(number =>
        {
            var suffix = sheetCount == 1 ? string.Empty : " " + number.ToString(CultureInfo.InvariantCulture);
            return new ExcelWorksheetWriteRequest { Name = TruncateWorksheetName(name, 31 - suffix.Length) + suffix };
        }).ToArray();

        using var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        WritePackageEntries(archive, sheets, options, colors, cancellationToken);
        await using var source = rows.GetAsyncEnumerator(cancellationToken);
        int remaining = totalRows;
        for (var sheet = 0; sheet < sheetCount; sheet++)
        {
            var length = Math.Min(remaining, sheetCapacity);
            var dimension = $"A1:{GetColumnName(columns.Length)}{length + 1}";
            var entry = archive.CreateEntry($"xl/worksheets/sheet{sheet + 1}.xml", CompressionLevel.Fastest);
            entry.LastWriteTime = ZipTimestamp(options.CreatedUtc);
            using var stream = entry.Open();
            using var writer = XmlWriter.Create(stream, CreateXmlWriterSettings());
            BeginWorksheet(writer, dimension, columns, widths, worksheet.Options, cancellationToken);
            for (int index = 0; index < length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!await source.MoveNextAsync())
                    throw new InvalidOperationException("The Excel source returned fewer rows than expected.");
                WriteDataRow(writer, columns, source.Current, index + 2, options.EnableSemanticCellTones, colors, cancellationToken);
            }
            EndWorksheet(writer, dimension, worksheet.Options.AutoFilter);
            remaining -= length;
        }
        if (await source.MoveNextAsync())
            throw new InvalidOperationException("The Excel source returned more rows than expected.");
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static void WriteHeaderRow(
        XmlWriter writer,
        IReadOnlyList<ExcelColumnDefinition> columns,
        CancellationToken cancellationToken)
    {
        writer.WriteStartElement("row");
        writer.WriteAttributeString("r", "1");
        for (var index = 0; index < columns.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteInlineStringCell(writer, $"{GetColumnName(index + 1)}1", columns[index].Title, styleId: 1);
        }

        writer.WriteEndElement();
    }

    private static void WriteDataRow(
        XmlWriter writer,
        IReadOnlyList<ExcelColumnDefinition> columns,
        IReadOnlyDictionary<string, object?> row,
        int rowNumber,
        bool enableSemanticCellTones,
        ExcelTextCellColor[] textColors,
        CancellationToken cancellationToken)
    {
        writer.WriteStartElement("row");
        writer.WriteAttributeString("r", rowNumber.ToString(CultureInfo.InvariantCulture));
        for (var index = 0; index < columns.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var column = columns[index];
            row.TryGetValue(column.Field, out var value);
            WriteCell(
                writer,
                $"{GetColumnName(index + 1)}{rowNumber}",
                column,
                value,
                enableSemanticCellTones,
                textColors);
        }

        cancellationToken.ThrowIfCancellationRequested();
        writer.WriteEndElement();
    }

    private static void WriteCell(
        XmlWriter writer,
        string reference,
        ExcelColumnDefinition column,
        object? value,
        bool enableSemanticCellTones,
        ExcelTextCellColor[] textColors)
    {
        var tone = ExcelCellTone.Default;
        if (value is ExcelCellValue cell)
        {
            if (cell.TextCellColor is { } color)
            {
                var index = Array.IndexOf(textColors, color);
                if (index < 0 || cell.Tone != ExcelCellTone.Default ||
                    column.DataType != TableFieldDataType.String || cell.Value is not string text)
                {
                    throw new InvalidOperationException("The Excel text cell colour is unsupported.");
                }

                WriteInlineStringCell(writer, reference,
                    column.PreserveStringText ? text : SanitizeCellText(text), FirstCustomTextStyle + index);
                return;
            }

            value = cell.Value;
            tone = cell.Tone;
        }

        ValidateTone(tone);
        if (tone != ExcelCellTone.Default && !enableSemanticCellTones)
        {
            throw new InvalidOperationException("Semantic Excel cell tones require an explicit workbook opt-in.");
        }
        if (value is null)
        {
            writer.WriteStartElement("c");
            writer.WriteAttributeString("r", reference);
            var emptyStyleId = SemanticStyleId(tone, null);
            if (emptyStyleId is not null)
            {
                writer.WriteAttributeString("s", emptyStyleId.Value.ToString(CultureInfo.InvariantCulture));
            }
            writer.WriteEndElement();
            return;
        }

        switch (column.DataType)
        {
            case TableFieldDataType.Integer:
            case TableFieldDataType.Long:
                if (long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
                {
                    WriteNumberCell(
                        writer,
                        reference,
                        integer.ToString(CultureInfo.InvariantCulture),
                        SemanticStyleId(tone, null));
                    return;
                }

                break;
            case TableFieldDataType.Decimal:
                var decimalText = Convert.ToString(value, CultureInfo.InvariantCulture);
                if (decimal.TryParse(decimalText, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
                {
                    var invariant = number.ToString(CultureInfo.InvariantCulture);
                    if (CountSignificantDigits(invariant) > 15)
                    {
                        WriteInlineStringCell(
                            writer,
                            reference,
                            FormatDecimalText(invariant, column.Format),
                            SemanticStyleId(tone, null));
                        return;
                    }

                    var numberStyleId = string.Equals(column.Format, "0.########", StringComparison.Ordinal) ? 5 : 4;
                    WriteNumberCell(
                        writer,
                        reference,
                        invariant,
                        SemanticStyleId(tone, numberStyleId));
                    return;
                }

                break;
            case TableFieldDataType.Boolean:
                if (bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var boolean))
                {
                    WriteBooleanCell(writer, reference, boolean, SemanticStyleId(tone, null));
                    return;
                }

                break;
            case TableFieldDataType.Date:
            case TableFieldDataType.DateTime:
                if (TryGetDateTime(value, out var dateTime))
                {
                    WriteNumberCell(
                        writer,
                        reference,
                        dateTime.ToOADate().ToString(CultureInfo.InvariantCulture),
                        SemanticStyleId(tone, column.DataType == TableFieldDataType.Date ? 2 : 3));
                    return;
                }

                break;
        }

        WriteInlineStringCell(
            writer,
            reference,
            column.PreserveStringText ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty : SanitizeCellText(value),
            SemanticStyleId(tone, null));
    }

    private static void WriteNumberCell(XmlWriter writer, string reference, string value, int? styleId = null)
    {
        writer.WriteStartElement("c");
        writer.WriteAttributeString("r", reference);
        if (styleId is not null)
        {
            writer.WriteAttributeString("s", styleId.Value.ToString(CultureInfo.InvariantCulture));
        }

        writer.WriteElementString("v", value);
        writer.WriteEndElement();
    }

    private static void WriteBooleanCell(XmlWriter writer, string reference, bool value, int? styleId = null)
    {
        writer.WriteStartElement("c");
        writer.WriteAttributeString("r", reference);
        writer.WriteAttributeString("t", "b");
        if (styleId is not null)
        {
            writer.WriteAttributeString("s", styleId.Value.ToString(CultureInfo.InvariantCulture));
        }
        writer.WriteElementString("v", value ? "1" : "0");
        writer.WriteEndElement();
    }

    private static int? SemanticStyleId(ExcelCellTone tone, int? baseStyleId)
    {
        if (tone == ExcelCellTone.Default)
        {
            return baseStyleId;
        }

        var baseOffset = baseStyleId switch
        {
            null => 0,
            2 => 3,
            3 => 6,
            4 => 9,
            5 => 12,
            _ => throw new InvalidOperationException("The Excel cell base style is unsupported for semantic presentation.")
        };
        return 6 + baseOffset + (int)tone - 1;
    }

    private static void ValidateTone(ExcelCellTone tone)
    {
        if (!Enum.IsDefined(tone))
        {
            throw new InvalidOperationException("The Excel cell tone is unsupported.");
        }
    }

    private static void WriteInlineStringCell(XmlWriter writer, string reference, string value, int? styleId = null)
    {
        writer.WriteStartElement("c");
        writer.WriteAttributeString("r", reference);
        writer.WriteAttributeString("t", "inlineStr");
        if (styleId is not null)
        {
            writer.WriteAttributeString("s", styleId.Value.ToString(CultureInfo.InvariantCulture));
        }

        writer.WriteStartElement("is");
        writer.WriteStartElement("t");
        if (value.Length > 0 && (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1])))
        {
            writer.WriteAttributeString("xml", "space", null, "preserve");
        }

        writer.WriteString(value);
        writer.WriteEndElement();
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static string SanitizeCellText(object value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return text;
        }

        var trimmed = text.TrimStart();
        return trimmed.StartsWith('=') ||
               trimmed.StartsWith('+') ||
               trimmed.StartsWith('-') ||
               trimmed.StartsWith('@')
            ? $"'{text}"
            : text;
    }

    private static bool TryGetDateTime(object value, out DateTime dateTime)
    {
        if (value is DateTime direct)
        {
            dateTime = direct;
            return true;
        }

        if (value is DateTimeOffset offset)
        {
            dateTime = offset.UtcDateTime;
            return true;
        }

        return DateTime.TryParse(
            Convert.ToString(value, CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture,
            out dateTime);
    }

    private static string SanitizeWorksheetName(string name)
    {
        var invalid = new HashSet<char>(['[', ']', ':', '*', '?', '/', '\\']);
        var cleaned = new string(name.Select(character => invalid.Contains(character) ? ' ' : character).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            cleaned = "Sheet1";
        }

        return TruncateWorksheetName(cleaned, 31);
    }

    private static string TruncateWorksheetName(string value, int limit)
    {
        if (value.Length <= limit) return value;
        return value[..(char.IsHighSurrogate(value[limit - 1]) ? limit - 1 : limit)];
    }

    private static string GetColumnName(int index)
    {
        var name = string.Empty;
        while (index > 0)
        {
            index--;
            name = (char)('A' + index % 26) + name;
            index /= 26;
        }

        return name;
    }

    private static XmlWriterSettings CreateXmlWriterSettings() =>
        new()
        {
            Encoding = new UTF8Encoding(false),
            OmitXmlDeclaration = false,
            Indent = false
        };

    private static void WriteTextEntry(
        ZipArchive archive,
        string path,
        string content,
        DateTimeOffset createdUtc,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entry = archive.CreateEntry(path, CompressionLevel.Fastest);
        entry.LastWriteTime = ZipTimestamp(createdUtc);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(content);
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static int CountSignificantDigits(string value)
    {
        var digits = value.TrimStart('-', '+').Replace(".", string.Empty, StringComparison.Ordinal).TrimStart('0');
        return digits.Length;
    }

    private static string FormatDecimalText(string value, string? format)
    {
        if (!string.Equals(format, "0.########", StringComparison.Ordinal) || !value.Contains('.'))
        {
            return value;
        }

        return value.TrimEnd('0').TrimEnd('.');
    }

    private static DateTimeOffset ZipTimestamp(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        if (utc.Year < 1980)
        {
            return new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
        }

        if (utc.Year > 2107)
        {
            return new DateTimeOffset(2107, 12, 31, 23, 59, 58, TimeSpan.Zero);
        }

        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, utc.Second / 2 * 2, TimeSpan.Zero);
    }

    private sealed class BoundedMemoryStream(
        int maximumBytes,
        CancellationToken cancellationToken) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureCapacity(count);
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureCapacity(buffer.Length);
            base.Write(buffer);
        }

        public override void WriteByte(byte value)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EnsureCapacity(1);
            base.WriteByte(value);
        }

        public override void SetLength(long value)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (value > maximumBytes)
            {
                throw new InvalidOperationException("The Excel workbook exceeds the configured byte limit.");
            }

            base.SetLength(value);
        }

        private void EnsureCapacity(int count)
        {
            var requiredLength = Math.Max(Length, Position + count);
            if (requiredLength > maximumBytes)
            {
                throw new InvalidOperationException("The Excel workbook exceeds the configured byte limit.");
            }
        }
    }
}
