using System.Globalization;
using System.Text;
using System.Text.Json;
using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.Exports;
using Foundation.Dotnet.Application.TableQueries;

namespace Foundation.Dotnet.Hosting.TableQueries;

public sealed record FoundationTableExportContent(
    string Format,
    string MimeType,
    string Extension,
    ArtifactType ArtifactType,
    string? ContentText,
    byte[]? ContentBytes)
{
    public string Content =>
        ContentText ?? Encoding.UTF8.GetString(ContentBytes ?? []);
}

public static class FoundationTableExportWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public static FoundationTableExportContent Write(
        string format,
        TableQueryResultDto result,
        DateTime exportedUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        ArgumentNullException.ThrowIfNull(result);

        var projected = ProjectResult(result, CancellationToken.None);
        return NormalizeFormat(format) switch
        {
            "json" => new FoundationTableExportContent(
                "json",
                "application/json",
                "json",
                ArtifactType.Json,
                WriteJson(projected, exportedUtc, int.MaxValue, CancellationToken.None),
                null),
            "csv" => new FoundationTableExportContent(
                "csv",
                "text/csv",
                "csv",
                ArtifactType.Csv,
                WriteCsv(projected, int.MaxValue, CancellationToken.None),
                null),
            var unsupported => throw new InvalidOperationException($"Table export format '{unsupported}' is not supported.")
        };
    }

    public static async Task<FoundationTableExportContent> WriteAsync(
        string format,
        TableQueryResultDto result,
        DateTime exportedUtc,
        IExcelWorkbookWriter excelWorkbookWriter,
        int maximumBytes = int.MaxValue,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(excelWorkbookWriter);

        if (maximumBytes <= 0)
        {
            throw new InvalidOperationException("The table export byte limit is invalid.");
        }

        var projected = ProjectResult(result, cancellationToken);
        return NormalizeFormat(format) switch
        {
            "json" => new FoundationTableExportContent(
                "json",
                "application/json",
                "json",
                ArtifactType.Json,
                WriteJson(projected, exportedUtc, maximumBytes, cancellationToken),
                null),
            "csv" => new FoundationTableExportContent(
                "csv",
                "text/csv",
                "csv",
                ArtifactType.Csv,
                WriteCsv(projected, maximumBytes, cancellationToken),
                null),
            "xlsx" => await WriteExcelAsync(projected, exportedUtc, excelWorkbookWriter, maximumBytes, cancellationToken),
            var unsupported => throw new InvalidOperationException($"Table export format '{unsupported}' is not supported.")
        };
    }

    private static async Task<FoundationTableExportContent> WriteExcelAsync(
        TableQueryResultDto result,
        DateTime exportedUtc,
        IExcelWorkbookWriter excelWorkbookWriter,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        var workbook = await excelWorkbookWriter.WriteAsync(new ExcelWorkbookWriteRequest
        {
            MaximumBytes = maximumBytes,
            Options = new ExcelWorkbookOptions
            {
                Creator = "FoundationTableExport",
                CreatedUtc = exportedUtc
            },
            Worksheets =
            [
                new ExcelWorksheetWriteRequest
                {
                    Name = result.TableKey,
                    Title = result.Title,
                    Columns = result.Columns
                        .Select(column => new ExcelColumnDefinition(
                            column.Field,
                            column.ExportHeader ?? column.Field,
                            column.DataType,
                            Visible: true,
                            column.Format,
                            column.Width))
                        .ToList(),
                    Rows = result.Rows
                }
            ]
        }, cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        if (workbook.ContentBytes.LongLength > maximumBytes)
        {
            throw new InvalidOperationException("The table export exceeds the configured byte limit.");
        }

        return new FoundationTableExportContent(
            "xlsx",
            workbook.MimeType,
            workbook.FileExtension.TrimStart('.'),
            ArtifactType.Excel,
            null,
            workbook.ContentBytes);
    }

    public static string NormalizeFormat(string format) =>
        format.Trim().ToLowerInvariant();

    public static string CreateSafeFileName(string tableKey, DateTime exportedUtc, string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);

        return $"{CreateSafeTableKey(tableKey)}-{exportedUtc:yyyyMMdd-HHmmss}.{extension.TrimStart('.')}";
    }

    internal static string CreateSafeTableKey(string tableKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableKey);

        var builder = new StringBuilder();
        foreach (var c in tableKey)
        {
            builder.Append(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '-');
        }

        return builder.ToString();
    }

    private static string WriteJson(
        TableQueryResultDto result,
        DateTime exportedUtc,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        using var stream = new BoundedMemoryStream(maximumBytes, cancellationToken);
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("tableKey", result.TableKey);
            writer.WriteString("title", result.Title);
            writer.WriteString("exportedUtc", exportedUtc);
            writer.WriteNumber("rowCount", result.Rows.Count);
            writer.WritePropertyName("columns");
            JsonSerializer.Serialize(writer, result.Columns, JsonOptions);
            writer.WritePropertyName("rows");
            writer.WriteStartArray();
            foreach (var row in result.Rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                JsonSerializer.Serialize(writer, row, JsonOptions);
                writer.Flush();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string WriteCsv(
        TableQueryResultDto result,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        var builder = new StringBuilder(Math.Min(maximumBytes, 64 * 1024));
        var currentBytes = 0;
        AppendBoundedLine(
            builder,
            string.Join(",", result.Columns.Select(column => Escape(column.ExportHeader ?? column.Field))),
            maximumBytes,
            ref currentBytes);

        foreach (var row in result.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AppendBoundedLine(
                builder,
                string.Join(",", result.Columns.Select(column =>
                    Escape(FormatCsvValue(row.TryGetValue(column.Field, out var value) ? value : null)))),
                maximumBytes,
                ref currentBytes);
        }

        return builder.ToString();
    }

    private static TableQueryResultDto ProjectResult(
        TableQueryResultDto result,
        CancellationToken cancellationToken)
    {
        var columns = result.Columns.Where(column => column.IncludeInExport).ToList();
        var projectedRows = new List<IReadOnlyDictionary<string, object?>>(result.Rows.Count);
        foreach (var row in result.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var projected = new Dictionary<string, object?>(columns.Count, StringComparer.Ordinal);
            foreach (var column in columns)
            {
                row.TryGetValue(column.Field, out var value);
                var normalized = NormalizeExportValue(value, column);
                projected[column.Field] = normalized;
            }

            projectedRows.Add(projected);
        }

        return result with { Columns = columns, Rows = projectedRows };
    }

    private static object? NormalizeExportValue(object? value, TableColumnDefinitionDto column)
    {
        var normalized = NormalizeValue(value, column.DataType);
        if (normalized is null || column.ValueOptions is not { Count: > 0 })
        {
            return normalized;
        }

        var optionKey = Convert.ToString(normalized, CultureInfo.InvariantCulture) ?? string.Empty;
        return column.ValueOptions.FirstOrDefault(option =>
                   string.Equals(option.Value, optionKey, StringComparison.OrdinalIgnoreCase))?.Label
               ?? normalized;
    }

    private static object? NormalizeValue(object? value, TableFieldDataType dataType)
    {
        if (value is null)
        {
            return null;
        }

        return dataType switch
        {
            TableFieldDataType.Integer => Convert.ToInt32(value, CultureInfo.InvariantCulture),
            TableFieldDataType.Long => Convert.ToInt64(value, CultureInfo.InvariantCulture),
            TableFieldDataType.Decimal => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
            TableFieldDataType.Boolean => Convert.ToBoolean(value, CultureInfo.InvariantCulture),
            TableFieldDataType.Guid => value is Guid guid ? guid : Guid.Parse(value.ToString()!),
            TableFieldDataType.Date or TableFieldDataType.DateTime => value switch
            {
                DateTime dateTime => dateTime,
                DateTimeOffset dateTimeOffset => dateTimeOffset.UtcDateTime,
                _ => DateTime.Parse(value.ToString()!, CultureInfo.InvariantCulture)
            },
            _ when value is IEnumerable<string> values => string.Join(", ", values),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }

    private static void AppendBoundedLine(
        StringBuilder builder,
        string line,
        int maximumBytes,
        ref int currentBytes)
    {
        var addedBytes = Encoding.UTF8.GetByteCount(line) + Encoding.UTF8.GetByteCount(Environment.NewLine);
        if (currentBytes > maximumBytes - addedBytes)
        {
            throw new InvalidOperationException("The table export exceeds the configured byte limit.");
        }

        builder.AppendLine(line);
        currentBytes += addedBytes;
    }

    private sealed class BoundedMemoryStream(int maximumBytes, CancellationToken cancellationToken) : MemoryStream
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

        private void EnsureCapacity(int count)
        {
            if (Length > maximumBytes - count)
            {
                throw new InvalidOperationException("The table export exceeds the configured byte limit.");
            }
        }
    }

    private static string Format(object? value) =>
        value switch
        {
            null => string.Empty,
            DateTime dateTime => dateTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };

    private static string FormatCsvValue(object? value)
    {
        if (value is not string text)
        {
            return Format(value);
        }

        var firstContentIndex = 0;
        while (firstContentIndex < text.Length && char.IsWhiteSpace(text[firstContentIndex]))
        {
            firstContentIndex++;
        }

        return firstContentIndex < text.Length && text[firstContentIndex] is '=' or '+' or '-' or '@'
            ? $"'{text}"
            : text;
    }

    private static string Escape(string value)
    {
        var mustQuote = value.Contains(',', StringComparison.Ordinal) ||
                        value.Contains('"', StringComparison.Ordinal) ||
                        value.Contains('\r', StringComparison.Ordinal) ||
                        value.Contains('\n', StringComparison.Ordinal);

        var escaped = value.Replace("\"", "\"\"", StringComparison.Ordinal);
        return mustQuote ? $"\"{escaped}\"" : escaped;
    }
}
