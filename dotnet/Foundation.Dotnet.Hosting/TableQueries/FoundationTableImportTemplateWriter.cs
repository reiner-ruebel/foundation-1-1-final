using System.Text;
using Foundation.Dotnet.Application.Exports;
using Foundation.Dotnet.Application.TableQueries;

namespace Foundation.Dotnet.Hosting.TableQueries;

internal sealed record FoundationTableImportTemplateContent(
    byte[] ContentBytes,
    string MimeType,
    string Extension);

internal static class FoundationTableImportTemplateWriter
{
    private const int MaximumTemplateBytes = 1024 * 1024;

    public static async Task<FoundationTableImportTemplateContent> WriteAsync(
        string format,
        string tableKey,
        string title,
        TableImportSourceSchema schema,
        IExcelWorkbookWriter excelWorkbookWriter,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(excelWorkbookWriter);

        var headers = schema.RequiredHeaders.ToArray();
        var csv = string.Join(",", headers.Select(EscapeCsv)) + "\r\n";
        var inspection = FoundationTableImportOperationSourceInspector.InspectCsv(csv, schema);
        if (!inspection.IsStructurallyValid || inspection.DataRows != 0)
        {
            throw new InvalidOperationException("The registered import source schema cannot produce a valid template.");
        }

        return FoundationTableExportWriter.NormalizeFormat(format) switch
        {
            "csv" => CreateCsv(csv),
            "xlsx" => await CreateXlsxAsync(
                tableKey,
                title,
                headers,
                excelWorkbookWriter,
                cancellationToken),
            var unsupported => throw new InvalidOperationException(
                $"Table import template format '{unsupported}' is not supported.")
        };
    }

    private static FoundationTableImportTemplateContent CreateCsv(string csv)
    {
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(csv);
        EnsureBounded(bytes);
        return new(bytes, "text/csv; charset=utf-8", "csv");
    }

    private static async Task<FoundationTableImportTemplateContent> CreateXlsxAsync(
        string tableKey,
        string title,
        IReadOnlyList<string> headers,
        IExcelWorkbookWriter excelWorkbookWriter,
        CancellationToken cancellationToken)
    {
        var workbook = await excelWorkbookWriter.WriteAsync(new ExcelWorkbookWriteRequest
        {
            MaximumBytes = MaximumTemplateBytes,
            Options = new ExcelWorkbookOptions
            {
                Creator = "FoundationTableImportTemplate",
                CreatedUtc = DateTimeOffset.UnixEpoch
            },
            Worksheets =
            [
                new ExcelWorksheetWriteRequest
                {
                    Name = tableKey,
                    Title = title,
                    Columns = headers
                        .Select(header => new ExcelColumnDefinition(
                            header,
                            header,
                            TableFieldDataType.String,
                            PreserveStringText: true))
                        .ToList(),
                    Rows = []
                }
            ]
        }, cancellationToken);

        EnsureBounded(workbook.ContentBytes);
        if (workbook.WorksheetCount != 1)
        {
            throw new InvalidOperationException("The import template must contain exactly one worksheet.");
        }

        return new(
            workbook.ContentBytes,
            workbook.MimeType,
            workbook.FileExtension.TrimStart('.'));
    }

    private static void EnsureBounded(byte[] content)
    {
        if (content.LongLength > MaximumTemplateBytes)
        {
            throw new InvalidOperationException("The import template exceeds the Foundation size limit.");
        }
    }

    private static string EscapeCsv(string value) =>
        value.Contains(',', StringComparison.Ordinal) ||
        value.Contains('"', StringComparison.Ordinal) ||
        value.Contains('\r', StringComparison.Ordinal) ||
        value.Contains('\n', StringComparison.Ordinal)
            ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : value;
}
