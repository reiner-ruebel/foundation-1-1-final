namespace Foundation.Dotnet.Application.Exports;

public enum PdfPageSize
{
    A4 = 0
}

public enum PdfPageOrientation
{
    Portrait = 0,
    Landscape = 1
}

public enum PdfTextStyle
{
    Body = 0,
    Title = 1,
    Heading = 2,
    Caption = 3
}

public enum PdfTextAlignment
{
    Left = 0,
    Center = 1,
    Right = 2
}

public enum PdfTextEmphasis
{
    Regular = 0,
    Bold = 1
}

public sealed class PdfDocumentWriteRequest
{
    public PdfPageOptions Page { get; init; } = new();

    public PdfDocumentMetadata Metadata { get; init; } = new();

    public IReadOnlyList<PdfBlock> Blocks { get; init; } = [];
}

public sealed class PdfPageOptions
{
    public PdfPageSize Size { get; init; } = PdfPageSize.A4;

    public PdfPageOrientation Orientation { get; init; } = PdfPageOrientation.Portrait;

    public PdfMargins Margins { get; init; } = new();

    public PdfFontProfile Font { get; init; } = new();

    public bool RequireSinglePage { get; init; }
}

public sealed class PdfMargins
{
    public double TopMillimeters { get; init; } = 12d;

    public double RightMillimeters { get; init; } = 12d;

    public double BottomMillimeters { get; init; } = 12d;

    public double LeftMillimeters { get; init; } = 12d;
}

public sealed class PdfFontProfile
{
    public string Family { get; init; } = "Noto Sans";

    public double BodySizePoints { get; init; } = 8.5d;

    public double TableSizePoints { get; init; } = 7.5d;

    public double HeadingSizePoints { get; init; } = 9.5d;

    public double TitleSizePoints { get; init; } = 16d;

    public double CaptionSizePoints { get; init; } = 7d;
}

public sealed class PdfDocumentMetadata
{
    public string Title { get; init; } = string.Empty;

    public string Author { get; init; } = string.Empty;

    public string Subject { get; init; } = string.Empty;

    public string Creator { get; init; } = string.Empty;

    public DateTimeOffset CreatedUtc { get; init; }
}

public abstract record PdfBlock;

public sealed record PdfTextBlock(
    string Text,
    PdfTextStyle Style = PdfTextStyle.Body,
    PdfTextAlignment Alignment = PdfTextAlignment.Left,
    PdfTextEmphasis Emphasis = PdfTextEmphasis.Regular,
    double SpaceAfterPoints = 3d) : PdfBlock;

public sealed record PdfSectionBlock(
    string Heading,
    IReadOnlyList<PdfBlock> Blocks,
    bool KeepHeadingWithNext = true,
    double SpaceBeforePoints = 5d,
    double SpaceAfterPoints = 2d) : PdfBlock;

public sealed record PdfKeyValueGridBlock(
    int Columns,
    IReadOnlyList<PdfKeyValueItem> Items,
    double SpaceAfterPoints = 4d) : PdfBlock;

public sealed record PdfKeyValueItem(string Label, string Value);

public sealed record PdfTableBlock(
    IReadOnlyList<PdfTableColumn> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    bool RepeatHeader = true,
    double SpaceAfterPoints = 4d) : PdfBlock;

public sealed record PdfTableColumn(
    string Heading,
    double RelativeWidth = 1d,
    PdfTextAlignment Alignment = PdfTextAlignment.Left);

public sealed record PdfDocumentWriteResult(
    byte[] ContentBytes,
    string MimeType,
    string FileExtension,
    int PageCount);

public interface IPdfDocumentWriter
{
    Task<PdfDocumentWriteResult> WriteAsync(
        PdfDocumentWriteRequest request,
        CancellationToken cancellationToken = default);
}

public sealed class PdfDocumentValidationException : ArgumentException
{
    public PdfDocumentValidationException(IReadOnlyList<string> errors)
        : base($"The PDF document is invalid: {string.Join(" ", errors)}")
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}

public sealed class PdfDocumentOverflowException : InvalidOperationException
{
    public PdfDocumentOverflowException(int pageCount)
        : base($"The PDF document requires {pageCount} pages but exactly one page was required.")
    {
        PageCount = pageCount;
    }

    public int PageCount { get; }
}
