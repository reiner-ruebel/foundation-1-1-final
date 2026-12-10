using System.Globalization;
using System.Text.Json;
using Foundation.Dotnet.Application.TableQueries;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Hosting.TableQueries;

public sealed class FoundationTableCompleteResultReader(
    IOptions<FoundationTableQueryOptions> options)
{
    private readonly FoundationTableQueryOptions _options = options.Value;

    public async Task<TableQueryResultDto> ReadAsync(
        ITableQueryProvider provider,
        TableDefinitionDto definition,
        TableQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(request);

        if (_options.MaxExportRows <= 0 || _options.MaxExportRows >= int.MaxValue)
        {
            throw new InvalidOperationException("The complete-result row limit is invalid.");
        }

        var keyFields = definition.KeyFields?.Where(field => !string.IsNullOrWhiteSpace(field)).ToList() ?? [];
        if (keyFields.Count == 0)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' must declare key fields for complete-result export.");
        }

        var columns = definition.Columns.ToDictionary(column => column.Field, StringComparer.OrdinalIgnoreCase);
        if (keyFields.Any(field => !columns.ContainsKey(field)))
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' declares an invalid complete-result key.");
        }

        var orderedSort = ResolveOrderedSort(definition, request.Sort ?? [], columns);
        var definitionFingerprint = JsonSerializer.Serialize(definition);
        var columnFingerprint = JsonSerializer.Serialize(definition.Columns);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        var identities = new HashSet<string>(StringComparer.Ordinal);
        IReadOnlyDictionary<string, object?>? previousRow = null;
        cancellationToken.ThrowIfCancellationRequested();
        var result = await provider.QueryAsync(new TableQueryRequest
        {
            Search = request.Search,
            Filters = request.Filters ?? [],
            Sort = request.Sort ?? [],
            RequiredStableSort = orderedSort.Skip((request.Sort ?? []).Count).ToList(),
            Skip = 0,
            Take = _options.MaxExportRows,
            CompleteResult = true
        }, cancellationToken);

        ValidateResultEnvelope(definition, result, columnFingerprint, _options.MaxExportRows);
        var currentDefinition = await provider.GetDefinitionAsync(cancellationToken);
        if (!string.Equals(
                definitionFingerprint,
                JsonSerializer.Serialize(currentDefinition),
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' changed during complete-result export.");
        }

        foreach (var row in result.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = CreateIdentity(definition.TableKey, row, keyFields, columns);
            if (!identities.Add(identity))
            {
                throw new InvalidOperationException($"Table '{definition.TableKey}' returned duplicate row identity during export.");
            }

            if (previousRow is not null && CompareRows(previousRow, row, orderedSort, columns) > 0)
            {
                throw new InvalidOperationException($"Table '{definition.TableKey}' changed order during complete-result export.");
            }

            rows.Add(row);
            previousRow = row;
        }

        if (rows.Count != result.TotalCount)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' did not return its complete filtered result.");
        }

        return new TableQueryResultDto(
            definition.TableKey,
            definition.Title,
            definition.Columns,
            rows,
            rows.Count,
            0,
            rows.Count,
            []);
    }

    private static void ValidateResultEnvelope(
        TableDefinitionDto definition,
        TableQueryResultDto result,
        string columnFingerprint,
        int maximumRows)
    {
        if (!string.Equals(result.TableKey, definition.TableKey, StringComparison.Ordinal) ||
            !string.Equals(result.Title, definition.Title, StringComparison.Ordinal) ||
            !string.Equals(columnFingerprint, JsonSerializer.Serialize(result.Columns), StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' changed shape during complete-result export.");
        }

        if (result.Skip != 0 || result.Take <= 0 || result.Take > maximumRows || result.Rows.Count > result.Take)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' returned an invalid complete result.");
        }

        if (result.TotalCount < 0 || result.TotalCount > maximumRows)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' exceeds the configured complete-result row limit.");
        }
    }

    private static IReadOnlyList<TableSortCondition> ResolveOrderedSort(
        TableDefinitionDto definition,
        IReadOnlyList<TableSortCondition> requestedSort,
        IReadOnlyDictionary<string, TableColumnDefinitionDto> columns)
    {
        var ordered = new List<TableSortCondition>();
        foreach (var sort in requestedSort)
        {
            if (string.IsNullOrWhiteSpace(sort.Field) || !columns.ContainsKey(sort.Field))
            {
                throw new InvalidOperationException($"Table '{definition.TableKey}' received an invalid export sort.");
            }

            ordered.Add(sort);
        }

        var requestedFields = requestedSort
            .Select(sort => sort.Field)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stableSort = definition.StableSort is { Count: > 0 }
            ? definition.StableSort
            : definition.KeyFields?.Select(field => new TableSortCondition { Field = field }).ToList() ?? [];

        foreach (var sort in stableSort.Where(sort => !requestedFields.Contains(sort.Field)))
        {
            if (string.IsNullOrWhiteSpace(sort.Field) || !columns.ContainsKey(sort.Field))
            {
                throw new InvalidOperationException($"Table '{definition.TableKey}' declares an invalid stable export sort.");
            }

            ordered.Add(sort);
        }

        if (ordered.Count == 0)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' must declare stable ordering for complete-result export.");
        }

        return ordered;
    }

    private static string CreateIdentity(
        string tableKey,
        IReadOnlyDictionary<string, object?> row,
        IReadOnlyList<string> keyFields,
        IReadOnlyDictionary<string, TableColumnDefinitionDto> columns)
    {
        var values = new List<string>(keyFields.Count);
        foreach (var field in keyFields)
        {
            if (!row.TryGetValue(field, out var value) || value is null)
            {
                throw new InvalidOperationException($"Table '{tableKey}' returned a row without complete identity.");
            }

            values.Add(CanonicalValue(value, columns[field].DataType));
        }

        return JsonSerializer.Serialize(values);
    }

    private static int CompareRows(
        IReadOnlyDictionary<string, object?> left,
        IReadOnlyDictionary<string, object?> right,
        IReadOnlyList<TableSortCondition> sort,
        IReadOnlyDictionary<string, TableColumnDefinitionDto> columns)
    {
        foreach (var condition in sort)
        {
            left.TryGetValue(condition.Field, out var leftValue);
            right.TryGetValue(condition.Field, out var rightValue);
            var comparison = CompareValues(leftValue, rightValue, columns[condition.Field].DataType);
            if (comparison != 0)
            {
                return condition.Direction == TableSortDirection.Desc ? -comparison : comparison;
            }
        }

        return 0;
    }

    private static int CompareValues(object? left, object? right, TableFieldDataType dataType)
    {
        if (left is null || right is null)
        {
            return left is null ? right is null ? 0 : -1 : 1;
        }

        return dataType switch
        {
            TableFieldDataType.Integer => Convert.ToInt32(left, CultureInfo.InvariantCulture)
                .CompareTo(Convert.ToInt32(right, CultureInfo.InvariantCulture)),
            TableFieldDataType.Long => Convert.ToInt64(left, CultureInfo.InvariantCulture)
                .CompareTo(Convert.ToInt64(right, CultureInfo.InvariantCulture)),
            TableFieldDataType.Decimal => Convert.ToDecimal(left, CultureInfo.InvariantCulture)
                .CompareTo(Convert.ToDecimal(right, CultureInfo.InvariantCulture)),
            TableFieldDataType.Boolean => Convert.ToBoolean(left, CultureInfo.InvariantCulture)
                .CompareTo(Convert.ToBoolean(right, CultureInfo.InvariantCulture)),
            TableFieldDataType.Guid => Guid.Parse(left.ToString()!).CompareTo(Guid.Parse(right.ToString()!)),
            TableFieldDataType.Date or TableFieldDataType.DateTime => Convert.ToDateTime(left, CultureInfo.InvariantCulture)
                .CompareTo(Convert.ToDateTime(right, CultureInfo.InvariantCulture)),
            _ => string.Compare(left.ToString(), right.ToString(), StringComparison.OrdinalIgnoreCase)
        };
    }

    private static string CanonicalValue(object value, TableFieldDataType dataType) =>
        dataType switch
        {
            TableFieldDataType.Integer => Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            TableFieldDataType.Long => Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            TableFieldDataType.Decimal => Convert.ToDecimal(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            TableFieldDataType.Boolean => Convert.ToBoolean(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            TableFieldDataType.Guid => Guid.Parse(value.ToString()!).ToString("D"),
            TableFieldDataType.Date or TableFieldDataType.DateTime => Convert.ToDateTime(value, CultureInfo.InvariantCulture)
                .ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            _ => value.ToString()?.ToUpperInvariant() ?? string.Empty
        };
}
