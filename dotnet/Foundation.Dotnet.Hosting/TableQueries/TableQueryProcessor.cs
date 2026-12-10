using System.Globalization;
using Foundation.Dotnet.Application.TableQueries;

namespace Foundation.Dotnet.Hosting.TableQueries;

public static class TableQueryProcessor
{
    public static TableQueryResultDto Apply(
        TableDefinitionDto definition,
        IEnumerable<IReadOnlyDictionary<string, object?>> rows,
        TableQueryRequest request,
        FoundationTableQueryOptions options)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(options);

        var columnsByField = definition.Columns.ToDictionary(
            column => column.Field,
            StringComparer.OrdinalIgnoreCase);
        var processing = definition.Processing ?? new TableQueryProcessingGuardrailsDto();
        var materializedRows = rows.ToList();
        var search = NormalizeSearch(request.Search);
        var filters = request.Filters ?? [];
        var sort = request.Sort ?? [];
        var facets = request.Facets ?? [];

        if (RequiresPostQueryProcessing(definition, filters, search))
        {
            EnsurePostQueryProcessingAllowed(
                definition,
                request.CompleteResult
                    ? processing with { MaxMaterializedRows = options.MaxExportRows }
                    : processing,
                materializedRows.Count);
        }

        foreach (var filter in filters)
        {
            ValidateFilter(definition, columnsByField, filter, options);
        }

        foreach (var sortCondition in sort)
        {
            ValidateRequestedSort(definition, columnsByField, sortCondition);
        }

        var requestedFacetDefinitions = ResolveFacetDefinitions(definition, columnsByField, facets);
        var stableSort = ResolveStableSort(definition, columnsByField, sort);

        var query = materializedRows.AsEnumerable();
        if (search is not null)
        {
            query = query.Where(row => MatchesSearch(row, definition, columnsByField, search));
        }

        var searchedRows = query.ToList();
        query = searchedRows;

        foreach (var filter in filters)
        {
            query = ApplyFilter(query, columnsByField, filter);
        }

        IOrderedEnumerable<IReadOnlyDictionary<string, object?>>? ordered = null;
        foreach (var sortCondition in sort.Concat(stableSort))
        {
            ordered = ApplySort(ordered ?? query.OrderBy(_ => 0), sortCondition, thenBy: ordered is not null);
        }

        query = ordered ?? query;

        var filteredRows = query.ToList();
        var total = filteredRows.Count;
        var skip = Math.Max(0, request.Skip);
        var paging = ResolvePaging(definition, options);
        var maximumTake = request.CompleteResult ? options.MaxExportRows : paging.MaxTake;
        var take = Math.Clamp(
            request.Take ?? paging.DefaultTake,
            1,
            Math.Max(1, maximumTake));

        var page = filteredRows.Skip(skip).Take(take).ToList();
        var facetResults = BuildFacets(definition, columnsByField, searchedRows, filters, requestedFacetDefinitions);

        return new TableQueryResultDto(
            definition.TableKey,
            definition.Title,
            definition.Columns,
            page,
            total,
            skip,
            take,
            facetResults);
    }

    private static bool RequiresPostQueryProcessing(
        TableDefinitionDto definition,
        IReadOnlyCollection<TableFilterCondition> filters,
        string? search) =>
        !string.IsNullOrWhiteSpace(search) ||
        filters.Count > 0 ||
        (definition.Facets?.Count ?? 0) > 0;

    private static void EnsurePostQueryProcessingAllowed(
        TableDefinitionDto definition,
        TableQueryProcessingGuardrailsDto processing,
        int materializedRowCount)
    {
        if (processing.ProcessingMode == TableQueryProcessingMode.ServerSide)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' does not declare post-query filtering, search, or facet processing support.");
        }

        if (processing.MaxMaterializedRows is null)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' must declare MaxMaterializedRows for post-query processing.");
        }

        if (materializedRowCount > processing.MaxMaterializedRows.Value)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' materialized {materializedRowCount} rows, which exceeds its post-query guardrail of {processing.MaxMaterializedRows.Value} rows.");
        }
    }

    private static string? NormalizeSearch(string? search) =>
        string.IsNullOrWhiteSpace(search) ? null : search.Trim();

    private static void ValidateRequestedSort(
        TableDefinitionDto definition,
        IReadOnlyDictionary<string, TableColumnDefinitionDto> columnsByField,
        TableSortCondition sort)
    {
        if (string.IsNullOrWhiteSpace(sort.Field) ||
            !columnsByField.TryGetValue(sort.Field, out var column) ||
            !column.Sortable)
        {
            throw new InvalidOperationException($"Field '{sort.Field}' is not sortable for table '{definition.TableKey}'.");
        }
    }

    private static void ValidateFilter(
        TableDefinitionDto definition,
        IReadOnlyDictionary<string, TableColumnDefinitionDto> columnsByField,
        TableFilterCondition filter,
        FoundationTableQueryOptions options)
    {
        if (string.IsNullOrWhiteSpace(filter.Field) ||
            !columnsByField.TryGetValue(filter.Field, out var column) ||
            !column.Filterable)
        {
            throw new InvalidOperationException($"Field '{filter.Field}' is not filterable for table '{definition.TableKey}'.");
        }

        var processing = definition.Processing ?? new TableQueryProcessingGuardrailsDto();
        if (column.IsCalculated && !processing.AllowsCalculatedFieldFiltering)
        {
            throw new InvalidOperationException($"Field '{filter.Field}' is calculated and is not enabled for post-query filtering on table '{definition.TableKey}'.");
        }

        var allowedOperators = GetAllowedFilterOperators(column);
        if (!allowedOperators.Contains(filter.Operator))
        {
            throw new InvalidOperationException($"Filter operator '{filter.Operator}' is not allowed for field '{filter.Field}' on table '{definition.TableKey}'.");
        }

        ValidateFilterValues(definition, column, filter, options);
    }

    private static IReadOnlyCollection<TableFilterOperator> GetAllowedFilterOperators(TableColumnDefinitionDto column) =>
        column.FilterOperators is { Count: > 0 }
            ? column.FilterOperators
            : GetDefaultFilterOperators(column.DataType);

    private static IReadOnlyCollection<TableFilterOperator> GetDefaultFilterOperators(TableFieldDataType dataType) =>
        dataType switch
        {
            TableFieldDataType.Boolean => new[]
            {
                TableFilterOperator.Equals,
                TableFilterOperator.NotEquals,
                TableFilterOperator.In,
                TableFilterOperator.NotIn,
                TableFilterOperator.IsNull,
                TableFilterOperator.IsNotNull
            },
            TableFieldDataType.String or TableFieldDataType.Json or TableFieldDataType.Other => new[]
            {
                TableFilterOperator.Equals,
                TableFilterOperator.NotEquals,
                TableFilterOperator.Contains,
                TableFilterOperator.StartsWith,
                TableFilterOperator.EndsWith,
                TableFilterOperator.In,
                TableFilterOperator.NotIn,
                TableFilterOperator.IsNull,
                TableFilterOperator.IsNotNull
            },
            _ => new[]
            {
                TableFilterOperator.Equals,
                TableFilterOperator.NotEquals,
                TableFilterOperator.GreaterThan,
                TableFilterOperator.GreaterOrEqual,
                TableFilterOperator.LessThan,
                TableFilterOperator.LessOrEqual,
                TableFilterOperator.In,
                TableFilterOperator.NotIn,
                TableFilterOperator.IsNull,
                TableFilterOperator.IsNotNull,
                TableFilterOperator.Between
            }
        };

    private static void ValidateFilterValues(
        TableDefinitionDto definition,
        TableColumnDefinitionDto column,
        TableFilterCondition filter,
        FoundationTableQueryOptions options)
    {
        var maxValues = column.MaxFilterValues ?? options.MaxFilterValues;
        switch (filter.Operator)
        {
            case TableFilterOperator.IsNull:
            case TableFilterOperator.IsNotNull:
                return;

            case TableFilterOperator.In:
            case TableFilterOperator.NotIn:
                if (filter.Values is null || filter.Values.Count == 0)
                {
                    throw new InvalidOperationException($"Filter field '{filter.Field}' on table '{definition.TableKey}' requires at least one value.");
                }

                if (filter.Values.Count > maxValues)
                {
                    throw new InvalidOperationException($"Filter field '{filter.Field}' on table '{definition.TableKey}' has {filter.Values.Count} values, which exceeds the maximum of {maxValues}.");
                }

                foreach (var value in filter.Values)
                {
                    ValidateFilterValue(definition, column, filter.Field, value, options);
                }

                return;

            case TableFilterOperator.Between:
                ValidateFilterValue(definition, column, filter.Field, filter.Value, options);
                ValidateFilterValue(definition, column, filter.Field, filter.ValueTo, options);
                return;

            default:
                ValidateFilterValue(definition, column, filter.Field, filter.Value, options);
                return;
        }
    }

    private static void ValidateFilterValue(
        TableDefinitionDto definition,
        TableColumnDefinitionDto column,
        string field,
        string? value,
        FoundationTableQueryOptions options)
    {
        if (value is null)
        {
            throw new InvalidOperationException($"Filter field '{field}' on table '{definition.TableKey}' requires a value.");
        }

        if (value.Length > options.MaxFilterValueLength)
        {
            throw new InvalidOperationException($"Filter field '{field}' on table '{definition.TableKey}' has a value longer than the maximum of {options.MaxFilterValueLength} characters.");
        }

        try
        {
            switch (column.DataType)
            {
                case TableFieldDataType.Integer:
                    _ = int.Parse(value, CultureInfo.InvariantCulture);
                    break;
                case TableFieldDataType.Long:
                    _ = long.Parse(value, CultureInfo.InvariantCulture);
                    break;
                case TableFieldDataType.Decimal:
                    _ = decimal.Parse(value, CultureInfo.InvariantCulture);
                    break;
                case TableFieldDataType.Boolean:
                    _ = bool.Parse(value);
                    break;
                case TableFieldDataType.Guid:
                    _ = Guid.Parse(value);
                    break;
                case TableFieldDataType.Date:
                case TableFieldDataType.DateTime:
                    _ = DateTime.Parse(value, CultureInfo.InvariantCulture);
                    break;
            }
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or ArgumentException)
        {
            throw new InvalidOperationException($"Filter value for field '{field}' on table '{definition.TableKey}' is not valid for data type '{column.DataType}'.", exception);
        }
    }

    private static IReadOnlyList<TableFacetDefinitionDto> ResolveFacetDefinitions(
        TableDefinitionDto definition,
        IReadOnlyDictionary<string, TableColumnDefinitionDto> columnsByField,
        IReadOnlyList<TableFacetRequest> requestedFacets)
    {
        if (definition.Facets is null || definition.Facets.Count == 0)
        {
            if (requestedFacets.Count > 0)
            {
                throw new InvalidOperationException($"Table '{definition.TableKey}' does not expose facetable fields.");
            }

            return [];
        }

        var facetsByField = definition.Facets.ToDictionary(
            facet => facet.Field,
            StringComparer.OrdinalIgnoreCase);
        foreach (var facet in definition.Facets)
        {
            if (!columnsByField.ContainsKey(facet.Field))
            {
                throw new InvalidOperationException($"Facet field '{facet.Field}' is not registered for table '{definition.TableKey}'.");
            }
        }

        if (requestedFacets.Count == 0)
        {
            return definition.Facets;
        }

        var resolved = new List<TableFacetDefinitionDto>(requestedFacets.Count);
        foreach (var request in requestedFacets)
        {
            if (string.IsNullOrWhiteSpace(request.Field) ||
                !facetsByField.TryGetValue(request.Field, out var facet))
            {
                throw new InvalidOperationException($"Field '{request.Field}' is not facetable for table '{definition.TableKey}'.");
            }

            if (!resolved.Any(item => string.Equals(item.Field, facet.Field, StringComparison.OrdinalIgnoreCase)))
            {
                resolved.Add(facet);
            }
        }

        return resolved;
    }

    private static IReadOnlyList<TableSortCondition> ResolveStableSort(
        TableDefinitionDto definition,
        IReadOnlyDictionary<string, TableColumnDefinitionDto> columnsByField,
        IReadOnlyList<TableSortCondition> requestedSort)
    {
        var stableSort = definition.StableSort is { Count: > 0 }
            ? definition.StableSort
            : definition.KeyFields?.Select(field => new TableSortCondition { Field = field }).ToList();

        if (stableSort is null || stableSort.Count == 0)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' must declare StableSort or KeyFields for deterministic paging.");
        }

        var requestedFields = requestedSort
            .Select(sort => sort.Field)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resolved = new List<TableSortCondition>();
        foreach (var sort in stableSort)
        {
            if (string.IsNullOrWhiteSpace(sort.Field) ||
                !columnsByField.ContainsKey(sort.Field))
            {
                throw new InvalidOperationException($"Stable sort field '{sort.Field}' is not registered for table '{definition.TableKey}'.");
            }

            if (!requestedFields.Contains(sort.Field))
            {
                resolved.Add(sort);
            }
        }

        return resolved;
    }

    private static TablePagingDefinitionDto ResolvePaging(
        TableDefinitionDto definition,
        FoundationTableQueryOptions options)
    {
        var paging = definition.Paging ?? new TablePagingDefinitionDto(options.DefaultTake, options.MaxTake);
        if (paging.DefaultTake <= 0 || paging.MaxTake <= 0 || paging.DefaultTake > paging.MaxTake)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' declares invalid paging defaults.");
        }

        return paging;
    }

    private static bool MatchesSearch(
        IReadOnlyDictionary<string, object?> row,
        TableDefinitionDto definition,
        IReadOnlyDictionary<string, TableColumnDefinitionDto> columnsByField,
        string search)
    {
        if (!definition.SearchEnabled || definition.SearchFields is null || definition.SearchFields.Count == 0)
        {
            throw new InvalidOperationException($"Table '{definition.TableKey}' does not support global search.");
        }

        foreach (var field in definition.SearchFields)
        {
            if (!columnsByField.ContainsKey(field))
            {
                throw new InvalidOperationException($"Search field '{field}' is not registered for table '{definition.TableKey}'.");
            }

            if (row.TryGetValue(field, out var actual) &&
                ToText(actual).Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<TableFacetResultDto> BuildFacets(
        TableDefinitionDto definition,
        IReadOnlyDictionary<string, TableColumnDefinitionDto> columnsByField,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> searchedRows,
        IReadOnlyList<TableFilterCondition> filters,
        IReadOnlyList<TableFacetDefinitionDto> requestedFacets)
    {
        if (requestedFacets.Count == 0)
        {
            return [];
        }

        var results = new List<TableFacetResultDto>(requestedFacets.Count);
        foreach (var facet in requestedFacets)
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var labels = (facet.Options ?? [])
                .GroupBy(option => option.Value, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group => group.First().Label,
                    StringComparer.OrdinalIgnoreCase);
            var facetRows = searchedRows.AsEnumerable();
            foreach (var filter in filters.Where(filter => !string.Equals(filter.Field, facet.Field, StringComparison.OrdinalIgnoreCase)))
            {
                facetRows = ApplyFilter(facetRows, columnsByField, filter);
            }

            foreach (var row in facetRows)
            {
                if (!row.TryGetValue(facet.Field, out var actual))
                {
                    continue;
                }

                foreach (var value in GetFacetValues(actual, facet))
                {
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        continue;
                    }

                    counts[value] = counts.GetValueOrDefault(value) + 1;
                    labels.TryAdd(value, value);
                }
            }

            foreach (var option in facet.Options ?? [])
            {
                counts.TryAdd(option.Value, 0);
            }

            results.Add(new TableFacetResultDto(
                facet.Field,
                facet.Title,
                counts
                    .OrderByDescending(item => item.Value)
                    .ThenBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(item => new TableFacetValueCountDto(
                        item.Key,
                        labels[item.Key],
                        item.Value,
                        IsFacetValueSelected(facet, item.Key, filters)))
                    .ToList()));
        }

        return results;
    }

    private static IEnumerable<string> GetFacetValues(object? actual, TableFacetDefinitionDto facet)
    {
        if (actual is null)
        {
            yield break;
        }

        if (!facet.Multiple)
        {
            yield return ToText(actual);
            yield break;
        }

        if (actual is IEnumerable<string> values)
        {
            foreach (var value in values)
            {
                yield return value;
            }

            yield break;
        }

        foreach (var value in ToText(actual).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            yield return value;
        }
    }

    private static bool IsFacetValueSelected(
        TableFacetDefinitionDto facet,
        string value,
        IReadOnlyList<TableFilterCondition> filters)
    {
        foreach (var filter in filters.Where(filter => string.Equals(filter.Field, facet.Field, StringComparison.OrdinalIgnoreCase)))
        {
            switch (filter.Operator)
            {
                case TableFilterOperator.Equals
                    when Compare(value, filter.Value, facet.DataType) == 0:
                    return true;
                case TableFilterOperator.In
                    when filter.Values.Any(selected => Compare(value, selected, facet.DataType) == 0):
                    return true;
            }
        }

        return false;
    }

    private static IEnumerable<IReadOnlyDictionary<string, object?>> ApplyFilter(
        IEnumerable<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyDictionary<string, TableColumnDefinitionDto> columnsByField,
        TableFilterCondition filter)
    {
        var column = columnsByField[filter.Field];
        return rows.Where(row => MatchesFilter(row, column, filter));
    }

    private static IOrderedEnumerable<IReadOnlyDictionary<string, object?>> ApplySort(
        IOrderedEnumerable<IReadOnlyDictionary<string, object?>> rows,
        TableSortCondition sort,
        bool thenBy)
    {
        object? Key(IReadOnlyDictionary<string, object?> row) =>
            row.TryGetValue(sort.Field, out var value) ? value : null;

        if (sort.Direction == TableSortDirection.Desc)
        {
            return thenBy ? rows.ThenByDescending(Key) : rows.OrderByDescending(Key);
        }

        return thenBy ? rows.ThenBy(Key) : rows.OrderBy(Key);
    }

    private static bool MatchesFilter(
        IReadOnlyDictionary<string, object?> row,
        TableColumnDefinitionDto column,
        TableFilterCondition filter)
    {
        row.TryGetValue(column.Field, out var actual);

        return filter.Operator switch
        {
            TableFilterOperator.Equals => Compare(actual, filter.Value, column.DataType) == 0,
            TableFilterOperator.NotEquals => Compare(actual, filter.Value, column.DataType) != 0,
            TableFilterOperator.Contains => ToText(actual).Contains(filter.Value ?? string.Empty, StringComparison.OrdinalIgnoreCase),
            TableFilterOperator.StartsWith => ToText(actual).StartsWith(filter.Value ?? string.Empty, StringComparison.OrdinalIgnoreCase),
            TableFilterOperator.EndsWith => ToText(actual).EndsWith(filter.Value ?? string.Empty, StringComparison.OrdinalIgnoreCase),
            TableFilterOperator.GreaterThan => Compare(actual, filter.Value, column.DataType) > 0,
            TableFilterOperator.GreaterOrEqual => Compare(actual, filter.Value, column.DataType) >= 0,
            TableFilterOperator.LessThan => Compare(actual, filter.Value, column.DataType) < 0,
            TableFilterOperator.LessOrEqual => Compare(actual, filter.Value, column.DataType) <= 0,
            TableFilterOperator.In => filter.Values.Any(value => Compare(actual, value, column.DataType) == 0),
            TableFilterOperator.NotIn => filter.Values.All(value => Compare(actual, value, column.DataType) != 0),
            TableFilterOperator.IsNull => actual is null,
            TableFilterOperator.IsNotNull => actual is not null,
            TableFilterOperator.Between => Compare(actual, filter.Value, column.DataType) >= 0 &&
                                           Compare(actual, filter.ValueTo, column.DataType) <= 0,
            _ => false
        };
    }

    private static int Compare(
        object? actual,
        string? expected,
        TableFieldDataType dataType)
    {
        if (actual is null && expected is null)
        {
            return 0;
        }

        if (actual is null)
        {
            return -1;
        }

        if (expected is null)
        {
            return 1;
        }

        return dataType switch
        {
            TableFieldDataType.Integer => Convert.ToInt32(actual, CultureInfo.InvariantCulture)
                .CompareTo(int.Parse(expected, CultureInfo.InvariantCulture)),
            TableFieldDataType.Long => Convert.ToInt64(actual, CultureInfo.InvariantCulture)
                .CompareTo(long.Parse(expected, CultureInfo.InvariantCulture)),
            TableFieldDataType.Decimal => Convert.ToDecimal(actual, CultureInfo.InvariantCulture)
                .CompareTo(decimal.Parse(expected, CultureInfo.InvariantCulture)),
            TableFieldDataType.Boolean => Convert.ToBoolean(actual, CultureInfo.InvariantCulture)
                .CompareTo(bool.Parse(expected)),
            TableFieldDataType.Guid => Guid.Parse(actual.ToString()!).CompareTo(Guid.Parse(expected)),
            TableFieldDataType.Date or TableFieldDataType.DateTime => Convert.ToDateTime(actual, CultureInfo.InvariantCulture)
                .CompareTo(DateTime.Parse(expected, CultureInfo.InvariantCulture)),
            _ => string.Compare(ToText(actual), expected, StringComparison.OrdinalIgnoreCase)
        };
    }

    private static string ToText(object? value) => value?.ToString() ?? string.Empty;
}
