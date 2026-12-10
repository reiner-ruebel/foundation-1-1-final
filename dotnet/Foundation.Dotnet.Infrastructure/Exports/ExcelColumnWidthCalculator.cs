using Foundation.Dotnet.Application.Exports;

namespace Foundation.Dotnet.Infrastructure.Exports;

public static class ExcelColumnWidthCalculator
{
    public static IReadOnlyList<double> CalculateWidths(
        IReadOnlyList<ExcelColumnDefinition> columns,
        IEnumerable<IReadOnlyDictionary<string, object?>> rows,
        ExcelWorksheetOptions options)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(options);

        var visibleColumns = columns.Where(column => column.Visible).ToList();
        var widths = visibleColumns
            .Select(column => Clamp(column.Width ?? EstimateTextWidth(column.Title), options))
            .ToArray();

        // Width sampling is intentionally capped. Do not call library auto-fit or scan all rows.
        foreach (var row in rows.Take(Math.Max(0, options.WidthSampleRowLimit)))
        {
            for (var index = 0; index < visibleColumns.Count; index++)
            {
                var column = visibleColumns[index];
                if (!row.TryGetValue(column.Field, out var value) || value is null)
                {
                    continue;
                }

                if (value is ExcelCellValue cell)
                {
                    value = cell.Value;
                    if (value is null)
                    {
                        continue;
                    }
                }

                widths[index] = Math.Max(widths[index], Clamp(EstimateTextWidth(value), options));
            }
        }

        return widths;
    }

    private static double EstimateTextWidth(object value)
    {
        var length = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)?.Length ?? 0;
        return Math.Min(length + 2d, 48d);
    }

    private static double Clamp(double value, ExcelWorksheetOptions options) =>
        Math.Clamp(value, options.MinColumnWidth, options.MaxColumnWidth);
}
