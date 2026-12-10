using Foundation.Dotnet.Application.Exports;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace Foundation.Dotnet.Infrastructure.Exports;

public sealed class MigraDocPdfDocumentWriter : IPdfDocumentWriter
{
    public const string PdfMimeType = "application/pdf";
    public const string PdfFileExtension = ".pdf";

    public const int MaximumBlockCount = 200;
    public const int MaximumNestingDepth = 4;
    public const int MaximumTableColumnCount = 8;
    public const int MaximumTableRowCount = 100;
    public const int MaximumKeyValueItemCount = 100;
    public const int MaximumAggregateTextLength = 50_000;
    public const int MaximumIndividualTextLength = 4_000;

    public Task<PdfDocumentWriteResult> WriteAsync(
        PdfDocumentWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var normalized = ValidateAndNormalize(request, cancellationToken);
        FoundationPdfFontResolver.EnsureInitialized();
        cancellationToken.ThrowIfCancellationRequested();

        var document = CreateDocument(normalized, cancellationToken);
        var renderer = new PdfDocumentRenderer { Document = document };

        cancellationToken.ThrowIfCancellationRequested();
        renderer.PrepareRenderPages();
        var pageCount = renderer.PageCount;

        if (normalized.Page.RequireSinglePage && pageCount != 1)
        {
            throw new PdfDocumentOverflowException(pageCount);
        }

        cancellationToken.ThrowIfCancellationRequested();
        renderer.RenderPages(1, pageCount);
        SetPdfMetadata(renderer, normalized.Metadata);

        cancellationToken.ThrowIfCancellationRequested();
        using var stream = new MemoryStream();
        renderer.Save(stream, closeStream: false);

        return Task.FromResult(new PdfDocumentWriteResult(
            stream.ToArray(),
            PdfMimeType,
            PdfFileExtension,
            pageCount));
    }

    private static Document CreateDocument(
        PdfDocumentWriteRequest request,
        CancellationToken cancellationToken)
    {
        var document = new Document();
        document.Info.Title = request.Metadata.Title;
        document.Info.Author = request.Metadata.Author;
        document.Info.Subject = request.Metadata.Subject;

        var normal = document.Styles[StyleNames.Normal]
            ?? throw new InvalidOperationException("MigraDoc's Normal style is unavailable.");
        normal.Font.Name = request.Page.Font.Family;
        normal.Font.Size = Unit.FromPoint(request.Page.Font.BodySizePoints);
        normal.ParagraphFormat.SpaceAfter = Unit.Zero;

        var section = document.AddSection();
        ConfigurePage(section.PageSetup, request.Page);

        foreach (var block in request.Blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddBlock(section, block, request.Page, cancellationToken);
        }

        return document;
    }

    private static void ConfigurePage(PageSetup setup, PdfPageOptions options)
    {
        setup.PageFormat = PageFormat.A4;
        setup.Orientation = options.Orientation == PdfPageOrientation.Landscape
            ? Orientation.Landscape
            : Orientation.Portrait;
        setup.TopMargin = Unit.FromMillimeter(options.Margins.TopMillimeters);
        setup.RightMargin = Unit.FromMillimeter(options.Margins.RightMillimeters);
        setup.BottomMargin = Unit.FromMillimeter(options.Margins.BottomMillimeters);
        setup.LeftMargin = Unit.FromMillimeter(options.Margins.LeftMillimeters);
    }

    private static void AddBlock(
        Section section,
        PdfBlock block,
        PdfPageOptions page,
        CancellationToken cancellationToken)
    {
        switch (block)
        {
            case PdfTextBlock text:
                AddText(section, text, page);
                break;
            case PdfSectionBlock nested:
                AddSection(section, nested, page, cancellationToken);
                break;
            case PdfKeyValueGridBlock keyValues:
                AddKeyValueGrid(section, keyValues, page, cancellationToken);
                break;
            case PdfTableBlock table:
                AddTable(section, table, page, cancellationToken);
                break;
            default:
                throw new InvalidOperationException($"Unsupported PDF block type '{block.GetType().Name}'.");
        }
    }

    private static void AddText(Section section, PdfTextBlock block, PdfPageOptions page)
    {
        var paragraph = section.AddParagraph();
        paragraph.AddText(block.Text);
        paragraph.Format.Alignment = ToParagraphAlignment(block.Alignment);
        paragraph.Format.SpaceAfter = Unit.FromPoint(block.SpaceAfterPoints);
        paragraph.Format.Font.Name = page.Font.Family;
        paragraph.Format.Font.Size = Unit.FromPoint(GetFontSize(block.Style, page.Font));
        paragraph.Format.Font.Bold = block.Emphasis == PdfTextEmphasis.Bold ||
                                     block.Style is PdfTextStyle.Title or PdfTextStyle.Heading;

        if (block.Style == PdfTextStyle.Title)
        {
            paragraph.Format.KeepWithNext = true;
        }
    }

    private static void AddSection(
        Section section,
        PdfSectionBlock block,
        PdfPageOptions page,
        CancellationToken cancellationToken)
    {
        var heading = section.AddParagraph();
        heading.AddText(block.Heading);
        heading.Format.Font.Name = page.Font.Family;
        heading.Format.Font.Size = Unit.FromPoint(page.Font.HeadingSizePoints);
        heading.Format.Font.Bold = true;
        heading.Format.SpaceBefore = Unit.FromPoint(block.SpaceBeforePoints);
        heading.Format.SpaceAfter = Unit.FromPoint(block.SpaceAfterPoints);
        heading.Format.KeepWithNext = block.KeepHeadingWithNext;

        foreach (var child in block.Blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddBlock(section, child, page, cancellationToken);
        }
    }

    private static void AddKeyValueGrid(
        Section section,
        PdfKeyValueGridBlock block,
        PdfPageOptions page,
        CancellationToken cancellationToken)
    {
        var table = section.AddTable();
        table.Format.Font.Name = page.Font.Family;
        table.Format.Font.Size = Unit.FromPoint(page.Font.BodySizePoints);
        table.Rows.LeftIndent = Unit.Zero;
        table.Borders.Width = Unit.FromPoint(0.25d);
        table.Borders.Color = Colors.LightGray;

        var availableWidth = GetAvailableWidthMillimeters(page);
        var pairWidth = availableWidth / block.Columns;
        for (var index = 0; index < block.Columns; index++)
        {
            var labelColumn = table.AddColumn(Unit.FromMillimeter(pairWidth * 0.32d));
            labelColumn.LeftPadding = Unit.FromPoint(2d);
            labelColumn.RightPadding = Unit.FromPoint(2d);
            var valueColumn = table.AddColumn(Unit.FromMillimeter(pairWidth * 0.68d));
            valueColumn.LeftPadding = Unit.FromPoint(2d);
            valueColumn.RightPadding = Unit.FromPoint(2d);
        }

        for (var itemIndex = 0; itemIndex < block.Items.Count; itemIndex += block.Columns)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = table.AddRow();
            row.TopPadding = Unit.FromPoint(1.5d);
            row.BottomPadding = Unit.FromPoint(1.5d);

            for (var gridColumn = 0; gridColumn < block.Columns; gridColumn++)
            {
                var current = itemIndex + gridColumn;
                if (current >= block.Items.Count)
                {
                    break;
                }

                var item = block.Items[current];
                var label = row.Cells[gridColumn * 2].AddParagraph(item.Label);
                label.Format.Font.Bold = true;
                label.Format.KeepWithNext = true;
                row.Cells[(gridColumn * 2) + 1].AddParagraph(item.Value);
            }
        }

        var spacer = section.AddParagraph();
        spacer.Format.SpaceAfter = Unit.FromPoint(block.SpaceAfterPoints);
        spacer.Format.Font.Size = Unit.FromPoint(1d);
    }

    private static void AddTable(
        Section section,
        PdfTableBlock block,
        PdfPageOptions page,
        CancellationToken cancellationToken)
    {
        var table = section.AddTable();
        table.Format.Font.Name = page.Font.Family;
        table.Format.Font.Size = Unit.FromPoint(page.Font.TableSizePoints);
        table.Rows.LeftIndent = Unit.Zero;
        table.Borders.Width = Unit.FromPoint(0.25d);
        table.Borders.Color = Colors.LightGray;

        var totalWeight = block.Columns.Sum(column => column.RelativeWidth);
        var availableWidth = GetAvailableWidthMillimeters(page);
        foreach (var definition in block.Columns)
        {
            var column = table.AddColumn(Unit.FromMillimeter(availableWidth * definition.RelativeWidth / totalWeight));
            column.LeftPadding = Unit.FromPoint(2d);
            column.RightPadding = Unit.FromPoint(2d);
        }

        var header = table.AddRow();
        header.HeadingFormat = block.RepeatHeader;
        header.Format.Font.Bold = true;
        header.Shading.Color = Color.FromRgb(239, 242, 245);
        header.TopPadding = Unit.FromPoint(2d);
        header.BottomPadding = Unit.FromPoint(2d);
        for (var index = 0; index < block.Columns.Count; index++)
        {
            var paragraph = header.Cells[index].AddParagraph(block.Columns[index].Heading);
            paragraph.Format.Alignment = ToParagraphAlignment(block.Columns[index].Alignment);
        }

        foreach (var values in block.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = table.AddRow();
            row.TopPadding = Unit.FromPoint(1.5d);
            row.BottomPadding = Unit.FromPoint(1.5d);
            for (var index = 0; index < block.Columns.Count; index++)
            {
                var paragraph = row.Cells[index].AddParagraph(values[index]);
                paragraph.Format.Alignment = ToParagraphAlignment(block.Columns[index].Alignment);
            }
        }

        var spacer = section.AddParagraph();
        spacer.Format.SpaceAfter = Unit.FromPoint(block.SpaceAfterPoints);
        spacer.Format.Font.Size = Unit.FromPoint(1d);
    }

    private static void SetPdfMetadata(PdfDocumentRenderer renderer, PdfDocumentMetadata metadata)
    {
        renderer.PdfDocument.Info.Title = metadata.Title;
        renderer.PdfDocument.Info.Author = metadata.Author;
        renderer.PdfDocument.Info.Subject = metadata.Subject;
        renderer.PdfDocument.Info.Creator = metadata.Creator;
        renderer.PdfDocument.Info.CreationDate = metadata.CreatedUtc.UtcDateTime;
        renderer.PdfDocument.Info.ModificationDate = metadata.CreatedUtc.UtcDateTime;
    }

    private static PdfDocumentWriteRequest ValidateAndNormalize(
        PdfDocumentWriteRequest request,
        CancellationToken cancellationToken)
    {
        var errors = new List<string>();
        var aggregateTextLength = 0;
        var blockCount = 0;
        var page = request.Page;
        if (page is null)
        {
            errors.Add("Page options are required.");
            page = new PdfPageOptions();
        }

        if (!Enum.IsDefined(page.Size) || page.Size != PdfPageSize.A4)
        {
            errors.Add("Only A4 page size is supported.");
        }

        if (!Enum.IsDefined(page.Orientation))
        {
            errors.Add("The page orientation is unsupported.");
        }

        ValidateMargins(page.Margins, errors);
        ValidateFontProfile(page.Font, errors);
        var metadata = NormalizeMetadata(request.Metadata, errors, ref aggregateTextLength);

        if (request.Blocks is null || request.Blocks.Count == 0)
        {
            errors.Add("At least one document block is required.");
        }

        var normalizedBlocks = request.Blocks is null
            ? []
            : NormalizeBlocks(
                request.Blocks,
                depth: 1,
                errors,
                ref aggregateTextLength,
                ref blockCount,
                cancellationToken);

        if (aggregateTextLength > MaximumAggregateTextLength)
        {
            errors.Add($"Aggregate text must not exceed {MaximumAggregateTextLength} characters.");
        }

        if (errors.Count > 0)
        {
            throw new PdfDocumentValidationException(errors.AsReadOnly());
        }

        return new PdfDocumentWriteRequest
        {
            Page = page,
            Metadata = metadata,
            Blocks = normalizedBlocks
        };
    }

    private static IReadOnlyList<PdfBlock> NormalizeBlocks(
        IReadOnlyList<PdfBlock> blocks,
        int depth,
        List<string> errors,
        ref int aggregateTextLength,
        ref int blockCount,
        CancellationToken cancellationToken)
    {
        if (depth > MaximumNestingDepth)
        {
            errors.Add($"Block nesting must not exceed {MaximumNestingDepth} levels.");
            return [];
        }

        var normalized = new List<PdfBlock>(blocks.Count);
        foreach (var block in blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            blockCount++;
            if (blockCount > MaximumBlockCount)
            {
                errors.Add($"A document must not contain more than {MaximumBlockCount} blocks.");
                break;
            }

            if (block is null)
            {
                errors.Add("Document blocks must not be null.");
                continue;
            }

            switch (block)
            {
                case PdfTextBlock text:
                    ValidateEnum(text.Style, "text style", errors);
                    ValidateEnum(text.Alignment, "text alignment", errors);
                    ValidateEnum(text.Emphasis, "text emphasis", errors);
                    ValidateSpacing(text.SpaceAfterPoints, errors);
                    normalized.Add(text with
                    {
                        Text = NormalizeText(text.Text, "Text", errors, ref aggregateTextLength)
                    });
                    break;
                case PdfSectionBlock section:
                    ValidateSpacing(section.SpaceBeforePoints, errors);
                    ValidateSpacing(section.SpaceAfterPoints, errors);
                    var heading = NormalizeText(section.Heading, "Section heading", errors, ref aggregateTextLength);
                    if (section.Blocks is null || section.Blocks.Count == 0)
                    {
                        errors.Add("A section must contain at least one block.");
                    }

                    normalized.Add(section with
                    {
                        Heading = heading,
                        Blocks = section.Blocks is null
                            ? []
                            : NormalizeBlocks(
                                section.Blocks,
                                depth + 1,
                                errors,
                                ref aggregateTextLength,
                                ref blockCount,
                                cancellationToken)
                    });
                    break;
                case PdfKeyValueGridBlock grid:
                    ValidateSpacing(grid.SpaceAfterPoints, errors);
                    if (grid.Columns is < 1 or > 3)
                    {
                        errors.Add("A key/value grid must use between 1 and 3 columns.");
                    }

                    if (grid.Items is null || grid.Items.Count == 0 || grid.Items.Count > MaximumKeyValueItemCount)
                    {
                        errors.Add($"A key/value grid must contain between 1 and {MaximumKeyValueItemCount} items.");
                    }

                    var normalizedItems = new List<PdfKeyValueItem>();
                    if (grid.Items is not null)
                    {
                        foreach (var item in grid.Items)
                        {
                            normalizedItems.Add(new PdfKeyValueItem(
                                NormalizeText(item?.Label, "Key/value label", errors, ref aggregateTextLength),
                                NormalizeText(item?.Value, "Key/value value", errors, ref aggregateTextLength)));
                        }
                    }

                    normalized.Add(grid with { Items = normalizedItems });
                    break;
                case PdfTableBlock table:
                    ValidateSpacing(table.SpaceAfterPoints, errors);
                    normalized.Add(NormalizeTable(table, errors, ref aggregateTextLength));
                    break;
                default:
                    errors.Add($"Block type '{block.GetType().Name}' is unsupported.");
                    break;
            }
        }

        return normalized;
    }

    private static PdfTableBlock NormalizeTable(
        PdfTableBlock table,
        List<string> errors,
        ref int aggregateTextLength)
    {
        if (table.Columns is null || table.Columns.Count == 0 || table.Columns.Count > MaximumTableColumnCount)
        {
            errors.Add($"A table must contain between 1 and {MaximumTableColumnCount} columns.");
        }

        if (table.Rows is null || table.Rows.Count > MaximumTableRowCount)
        {
            errors.Add($"A table must not contain more than {MaximumTableRowCount} rows.");
        }

        var columns = new List<PdfTableColumn>();
        if (table.Columns is not null)
        {
            foreach (var column in table.Columns)
            {
                if (column is null)
                {
                    errors.Add("Table columns must not be null.");
                    columns.Add(new PdfTableColumn(string.Empty));
                    continue;
                }

                if (column.RelativeWidth is < 0.1d or > 20d || !double.IsFinite(column.RelativeWidth))
                {
                    errors.Add("Table relative widths must be finite values between 0.1 and 20.");
                }

                ValidateEnum(column.Alignment, "table alignment", errors);
                columns.Add(column with
                {
                    Heading = NormalizeText(column.Heading, "Table heading", errors, ref aggregateTextLength)
                });
            }
        }

        var rows = new List<IReadOnlyList<string>>();
        if (table.Rows is not null)
        {
            foreach (var row in table.Rows)
            {
                if (row is null || row.Count != columns.Count)
                {
                    errors.Add("Every table row must have exactly one value per column.");
                    continue;
                }

                var normalizedRow = new List<string>(row.Count);
                foreach (var value in row)
                {
                    normalizedRow.Add(NormalizeText(
                        value,
                        "Table value",
                        errors,
                        ref aggregateTextLength));
                }

                rows.Add(normalizedRow);
            }
        }

        return table with { Columns = columns, Rows = rows };
    }

    private static PdfDocumentMetadata NormalizeMetadata(
        PdfDocumentMetadata? metadata,
        List<string> errors,
        ref int aggregateTextLength)
    {
        if (metadata is null)
        {
            errors.Add("Document metadata is required.");
            return new PdfDocumentMetadata();
        }

        var title = NormalizeMetadataValue(metadata.Title, "Metadata title", errors, ref aggregateTextLength);
        var author = NormalizeMetadataValue(metadata.Author, "Metadata author", errors, ref aggregateTextLength);
        var subject = NormalizeMetadataValue(metadata.Subject, "Metadata subject", errors, ref aggregateTextLength);
        var creator = NormalizeMetadataValue(metadata.Creator, "Metadata creator", errors, ref aggregateTextLength);

        if (metadata.CreatedUtc == default || metadata.CreatedUtc.Offset != TimeSpan.Zero)
        {
            errors.Add("Metadata creation time must be a caller-supplied UTC instant.");
        }

        return new PdfDocumentMetadata
        {
            Title = title,
            Author = author,
            Subject = subject,
            Creator = creator,
            CreatedUtc = metadata.CreatedUtc
        };
    }

    private static string NormalizeMetadataValue(
        string? value,
        string name,
        List<string> errors,
        ref int aggregateTextLength)
    {
        var normalized = NormalizeText(value, name, errors, ref aggregateTextLength);
        if (normalized.Length > 256)
        {
            errors.Add($"{name} must not exceed 256 characters.");
        }

        return normalized;
    }

    private static void ValidateMargins(PdfMargins margins, List<string> errors)
    {
        if (margins is null)
        {
            errors.Add("Page margins are required.");
            return;
        }

        foreach (var value in new[]
                 {
                     margins.TopMillimeters,
                     margins.RightMillimeters,
                     margins.BottomMillimeters,
                     margins.LeftMillimeters
                 })
        {
            if (!double.IsFinite(value) || value is < 5d or > 40d)
            {
                errors.Add("Every page margin must be a finite value between 5 and 40 millimeters.");
                break;
            }
        }
    }

    private static void ValidateFontProfile(PdfFontProfile font, List<string> errors)
    {
        if (font is null)
        {
            errors.Add("A font profile is required.");
            return;
        }

        if (string.IsNullOrWhiteSpace(font.Family) ||
            font.Family.Length > 100 ||
            ContainsUnsafeControl(font.Family) ||
            ContainsInvalidSurrogate(font.Family))
        {
            errors.Add("The font family must be a safe non-empty value of at most 100 characters.");
        }

        foreach (var value in new[]
                 {
                     font.BodySizePoints,
                     font.TableSizePoints,
                     font.HeadingSizePoints,
                     font.TitleSizePoints,
                     font.CaptionSizePoints
                 })
        {
            if (!double.IsFinite(value) || value is < 6d or > 30d)
            {
                errors.Add("Every font size must be a finite value between 6 and 30 points.");
                break;
            }
        }
    }

    private static string NormalizeText(
        string? value,
        string name,
        List<string> errors,
        ref int aggregateTextLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"{name} must not be empty.");
            return string.Empty;
        }

        var normalized = value.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Replace('\t', ' ');

        if (ContainsUnsafeControl(normalized))
        {
            errors.Add($"{name} contains an unsupported control character.");
        }

        if (ContainsInvalidSurrogate(normalized))
        {
            errors.Add($"{name} contains invalid Unicode.");
        }

        if (normalized.Length > MaximumIndividualTextLength)
        {
            errors.Add($"{name} must not exceed {MaximumIndividualTextLength} characters.");
        }

        aggregateTextLength += normalized.Length;
        return normalized;
    }

    private static bool ContainsUnsafeControl(string value) =>
        value.Any(character => char.IsControl(character) && character != '\n');

    private static bool ContainsInvalidSurrogate(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (char.IsHighSurrogate(value[index]))
            {
                if (index + 1 >= value.Length || !char.IsLowSurrogate(value[index + 1]))
                {
                    return true;
                }

                index++;
            }
            else if (char.IsLowSurrogate(value[index]))
            {
                return true;
            }
        }

        return false;
    }

    private static void ValidateSpacing(double value, List<string> errors)
    {
        if (!double.IsFinite(value) || value is < 0d or > 36d)
        {
            errors.Add("Block spacing must be a finite value between 0 and 36 points.");
        }
    }

    private static void ValidateEnum<TEnum>(TEnum value, string name, List<string> errors)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            errors.Add($"The {name} is unsupported.");
        }
    }

    private static double GetAvailableWidthMillimeters(PdfPageOptions page)
    {
        var pageWidth = page.Orientation == PdfPageOrientation.Landscape ? 297d : 210d;
        return pageWidth - page.Margins.LeftMillimeters - page.Margins.RightMillimeters;
    }

    private static double GetFontSize(PdfTextStyle style, PdfFontProfile font) => style switch
    {
        PdfTextStyle.Title => font.TitleSizePoints,
        PdfTextStyle.Heading => font.HeadingSizePoints,
        PdfTextStyle.Caption => font.CaptionSizePoints,
        _ => font.BodySizePoints
    };

    private static ParagraphAlignment ToParagraphAlignment(PdfTextAlignment alignment) => alignment switch
    {
        PdfTextAlignment.Center => ParagraphAlignment.Center,
        PdfTextAlignment.Right => ParagraphAlignment.Right,
        _ => ParagraphAlignment.Left
    };
}
