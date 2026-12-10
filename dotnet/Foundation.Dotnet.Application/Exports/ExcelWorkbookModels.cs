using Foundation.Dotnet.Application.TableQueries;

namespace Foundation.Dotnet.Application.Exports;

public sealed class ExcelWorkbookWriteRequest
{
    public IReadOnlyList<ExcelWorksheetWriteRequest> Worksheets { get; init; } = [];

    public ExcelWorkbookOptions Options { get; init; } = new();

    public int MaximumBytes { get; init; } = int.MaxValue;
}

public sealed class ExcelWorksheetWriteRequest
{
    public string Name { get; init; } = "Sheet1";

    public string? Title { get; init; }

    public IReadOnlyList<ExcelColumnDefinition> Columns { get; init; } = [];

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows { get; init; } = [];

    public ExcelWorksheetOptions Options { get; init; } = new();
}

public sealed record ExcelColumnDefinition(
    string Field,
    string Title,
    TableFieldDataType DataType = TableFieldDataType.String,
    bool Visible = true,
    string? Format = null,
    double? Width = null,
    bool PreserveStringText = false)
{
    public ExcelColumnDefinition(
        string Field,
        string Title,
        TableFieldDataType DataType,
        bool Visible,
        string? Format,
        double? Width)
        : this(Field, Title, DataType, Visible, Format, Width, false)
    {
    }

    public void Deconstruct(
        out string field,
        out string title,
        out TableFieldDataType dataType,
        out bool visible,
        out string? format,
        out double? width)
    {
        field = Field;
        title = Title;
        dataType = DataType;
        visible = Visible;
        format = Format;
        width = Width;
    }
}

public sealed class ExcelWorkbookOptions
{
    public string? Creator { get; init; }

    public DateTimeOffset CreatedUtc { get; init; } = DateTimeOffset.UtcNow;

    public bool EnableSemanticCellTones { get; init; }

    public IReadOnlyList<ExcelTextCellColor> TextCellColors { get; init; } = [];
}

public sealed class ExcelWorksheetOptions
{
    public bool FreezeHeaderRow { get; init; } = true;

    public bool AutoFilter { get; init; } = true;

    public int WidthSampleRowLimit { get; init; } = 100;

    public double MinColumnWidth { get; init; } = 10d;

    public double MaxColumnWidth { get; init; } = 48d;
}

public sealed record ExcelWorkbookWriteResult(
    byte[] ContentBytes,
    string MimeType,
    string FileExtension,
    int WorksheetCount);

public enum ExcelCellTone
{
    Default,
    Success,
    Warning,
    Error
}

public readonly record struct ExcelTextCellColor(string TextArgb, string FillArgb);

public sealed record ExcelCellValue(
    object? Value,
    ExcelCellTone Tone = ExcelCellTone.Default)
{
    public ExcelTextCellColor? TextCellColor { get; init; }
}

public interface IExcelWorkbookWriter
{
    Task<ExcelWorkbookWriteResult> WriteAsync(
        ExcelWorkbookWriteRequest request,
        CancellationToken cancellationToken = default);
}
