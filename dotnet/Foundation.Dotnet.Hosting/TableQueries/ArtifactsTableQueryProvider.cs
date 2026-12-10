using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.TableQueries;
using Foundation.Dotnet.Infrastructure.Artifacts;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Globalization;
using System.Linq.Expressions;

namespace Foundation.Dotnet.Hosting.TableQueries;

public sealed class ArtifactsTableQueryProvider(
    IArtifactService artifactService,
    FoundationDbContext db,
    IOptions<FoundationTableQueryOptions> options) : ITableQueryProvider
{
    private IReadOnlyList<ArtifactMetadataDto>? _completeArtifacts;

    public const string Key = "foundation.artifacts";

    public string TableKey => Key;

    public Task<TableDefinitionDto> GetDefinitionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(GetDefinition());

    public async Task<TableQueryResultDto> QueryAsync(
        TableQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!request.CompleteResult)
        {
            return await QueryPageAsync(request, cancellationToken);
        }

        var artifactItems = await LoadCompleteArtifactsAsync(cancellationToken);

        var rows = ToRows(artifactItems);

        var definition = GetDefinition();
        definition = definition with
        {
            Processing = new(TableQueryProcessingMode.Mixed, options.Value.MaxExportRows)
        };

        return TableQueryProcessor.Apply(definition, rows, request, options.Value);
    }

    private async Task<TableQueryResultDto> QueryPageAsync(
        TableQueryRequest request,
        CancellationToken cancellationToken)
    {
        var definition = GetDefinition();
        // Reuse the public table contract validation before translating predicates to SQL.
        TableQueryProcessor.Apply(definition, Array.Empty<IReadOnlyDictionary<string, object?>>(), request, options.Value);
        var filters = request.Filters ?? [];
        var sort = request.Sort ?? [];

        var source = db.Artifacts.AsNoTracking();
        var filtered = source.AsQueryable();
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLowerInvariant();
            filtered = filtered.Where(artifact =>
                (artifact.Title != null && artifact.Title.ToLower().Contains(term)) ||
                (artifact.Group != null && artifact.Group.ToLower().Contains(term)) ||
                (artifact.FileName != null && artifact.FileName.ToLower().Contains(term)) ||
                (artifact.Producer != null && artifact.Producer.ToLower().Contains(term)));
        }

        foreach (var filter in filters)
        {
            filtered = filtered.Where(CreateFilter(filter));
        }

        var hasUserRestriction = !string.IsNullOrWhiteSpace(request.Search) || filters.Count > 0;
        var matchingCount = await filtered.CountAsync(cancellationToken);
        var unfilteredCount = hasUserRestriction
            ? await source.CountAsync(cancellationToken)
            : matchingCount;
        var skip = Math.Max(0, request.Skip);
        var take = Math.Clamp(request.Take ?? options.Value.DefaultTake, 1, options.Value.MaxTake);
        var ordered = ApplySort(filtered, sort);
        var artifacts = await ordered.Skip(skip).Take(take).ToListAsync(cancellationToken);
        var rows = artifacts.Select(artifact => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
        {
            ["id"] = artifact.Id,
            ["artifactType"] = artifact.ArtifactType.ToString(),
            ["storageKind"] = artifact.StorageKind.ToString(),
            ["status"] = artifact.Status.ToString(),
            ["title"] = artifact.Title,
            ["group"] = artifact.Group,
            ["fileName"] = artifact.FileName,
            ["producer"] = artifact.Producer,
            ["createdAtUtc"] = artifact.CreatedAtUtc,
            ["contentLength"] = artifact.ContentLength
        }).ToList();
        return new TableQueryResultDto(Key, definition.Title, definition.Columns, rows,
            matchingCount, skip, take, [], unfilteredCount);
    }

    private static IReadOnlyList<IReadOnlyDictionary<string, object?>> ToRows(
        IReadOnlyList<ArtifactMetadataDto> artifacts) => artifacts.Select(artifact =>
            (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
            {
                ["id"] = artifact.Id,
                ["artifactType"] = artifact.ArtifactType.ToString(),
                ["storageKind"] = artifact.StorageKind.ToString(),
                ["status"] = artifact.Status.ToString(),
                ["title"] = artifact.Title,
                ["group"] = artifact.Group,
                ["fileName"] = artifact.FileName,
                ["producer"] = artifact.Producer,
                ["createdAtUtc"] = artifact.CreatedAtUtc,
                ["contentLength"] = artifact.ContentLength
            }).ToList();

    private static IOrderedQueryable<Artifact> ApplySort(
        IQueryable<Artifact> source,
        IReadOnlyList<TableSortCondition> requested)
    {
        var sorts = requested.ToList();
        if (!sorts.Any(sort => sort.Field.Equals("createdAtUtc", StringComparison.OrdinalIgnoreCase)))
            sorts.Add(new TableSortCondition { Field = "createdAtUtc", Direction = TableSortDirection.Desc });
        if (!sorts.Any(sort => sort.Field.Equals("id", StringComparison.OrdinalIgnoreCase)))
            sorts.Add(new TableSortCondition { Field = "id" });

        IOrderedQueryable<Artifact>? ordered = null;
        foreach (var sort in sorts)
        {
            var property = PropertyName(sort.Field);
            var parameter = Expression.Parameter(typeof(Artifact), "artifact");
            Expression body = Expression.Property(parameter, property);
            if (property == nameof(Artifact.Id))
            {
                // Guid text order follows the table processor's Guid order; SQL
                // Server's native uniqueidentifier order uses different weights.
                body = Expression.Call(
                    Expression.Call(body, nameof(Guid.ToString), Type.EmptyTypes),
                    nameof(string.ToLower), Type.EmptyTypes);
            }
            var selector = Expression.Lambda(body, parameter);
            var method = ordered is null
                ? sort.Direction == TableSortDirection.Desc ? nameof(Queryable.OrderByDescending) : nameof(Queryable.OrderBy)
                : sort.Direction == TableSortDirection.Desc ? nameof(Queryable.ThenByDescending) : nameof(Queryable.ThenBy);
            var call = Expression.Call(typeof(Queryable), method,
                [typeof(Artifact), body.Type],
                (ordered ?? source).Expression, Expression.Quote(selector));
            ordered = (IOrderedQueryable<Artifact>)source.Provider.CreateQuery<Artifact>(call);
        }
        return ordered!;
    }

    private static Expression<Func<Artifact, bool>> CreateFilter(TableFilterCondition filter)
    {
        var parameter = Expression.Parameter(typeof(Artifact), "artifact");
        var member = Expression.Property(parameter, PropertyName(filter.Field));
        Expression predicate;
        if (member.Type == typeof(string))
            predicate = StringFilter(member, filter);
        else if (member.Type.IsEnum)
            predicate = EnumFilter(member, filter);
        else
            predicate = ScalarFilter(member, filter);
        return Expression.Lambda<Func<Artifact, bool>>(predicate, parameter);
    }

    private static Expression StringFilter(Expression member, TableFilterCondition filter)
    {
        var nullValue = Expression.Constant(null, typeof(string));
        var nonNull = Expression.NotEqual(member, nullValue);
        var lower = Expression.Call(member, nameof(string.ToLower), Type.EmptyTypes);
        Expression EqualsValue(string value) => Expression.AndAlso(nonNull,
            Expression.Equal(lower, Expression.Constant(value.ToLowerInvariant())));
        Expression ContainsValue(string value, string method) => value.Length == 0
            ? Expression.Constant(true)
            : Expression.AndAlso(nonNull,
                Expression.Call(lower, method, Type.EmptyTypes, Expression.Constant(value.ToLowerInvariant())));
        Expression CompareValue(string value, TableFilterOperator op) => op switch
        {
            TableFilterOperator.Equals => EqualsValue(value),
            TableFilterOperator.NotEquals => Expression.Not(EqualsValue(value)),
            TableFilterOperator.Contains => ContainsValue(value, nameof(string.Contains)),
            TableFilterOperator.StartsWith => ContainsValue(value, nameof(string.StartsWith)),
            TableFilterOperator.EndsWith => ContainsValue(value, nameof(string.EndsWith)),
            _ => throw new InvalidOperationException($"Unsupported string operator {op}.")
        };
        return filter.Operator switch
        {
            TableFilterOperator.IsNull => Expression.Equal(member, nullValue),
            TableFilterOperator.IsNotNull => nonNull,
            TableFilterOperator.In => filter.Values.Select(EqualsValue).Aggregate(Expression.OrElse),
            TableFilterOperator.NotIn => Expression.Not(filter.Values.Select(EqualsValue).Aggregate(Expression.OrElse)),
            _ => CompareValue(filter.Value!, filter.Operator)
        };
    }

    private static Expression EnumFilter(Expression member, TableFilterCondition filter)
    {
        var values = Enum.GetValues(member.Type).Cast<object>().ToArray();
        bool Matches(object value, string pattern, TableFilterOperator op)
        {
            var name = value.ToString()!;
            return op switch
            {
                TableFilterOperator.Equals or TableFilterOperator.In => name.Equals(pattern, StringComparison.OrdinalIgnoreCase),
                TableFilterOperator.Contains => name.Contains(pattern, StringComparison.OrdinalIgnoreCase),
                TableFilterOperator.StartsWith => name.StartsWith(pattern, StringComparison.OrdinalIgnoreCase),
                TableFilterOperator.EndsWith => name.EndsWith(pattern, StringComparison.OrdinalIgnoreCase),
                _ => false
            };
        }
        if (filter.Operator == TableFilterOperator.IsNull) return Expression.Constant(false);
        if (filter.Operator == TableFilterOperator.IsNotNull) return Expression.Constant(true);
        var patterns = filter.Operator is TableFilterOperator.In or TableFilterOperator.NotIn
            ? filter.Values : [filter.Value!];
        var positive = filter.Operator == TableFilterOperator.NotEquals
            ? TableFilterOperator.Equals : filter.Operator == TableFilterOperator.NotIn
                ? TableFilterOperator.In : filter.Operator;
        var matching = values.Where(value => patterns.Any(pattern => Matches(value, pattern, positive)))
            .Select(value => Expression.Equal(member, Expression.Constant(value, member.Type)))
            .Cast<Expression>().ToList();
        var result = matching.Count == 0 ? Expression.Constant(false) : matching.Aggregate(Expression.OrElse);
        return filter.Operator is TableFilterOperator.NotEquals or TableFilterOperator.NotIn
            ? Expression.Not(result) : result;
    }

    private static Expression ScalarFilter(Expression member, TableFilterCondition filter)
    {
        var type = Nullable.GetUnderlyingType(member.Type) ?? member.Type;
        object Parse(string value) => type == typeof(Guid) ? Guid.Parse(value) :
            type == typeof(DateTime) ? DateTime.Parse(value, CultureInfo.InvariantCulture) :
            type == typeof(long) ? long.Parse(value, CultureInfo.InvariantCulture) :
            throw new InvalidOperationException($"Unsupported artifact field type {type}.");
        Expression Constant(string value) => Expression.Convert(Expression.Constant(Parse(value), type), member.Type);
        Expression isNull = Nullable.GetUnderlyingType(member.Type) is null
            ? Expression.Constant(false)
            : Expression.Equal(member, Expression.Constant(null, member.Type));
        Expression GuidCompare(string value, TableFilterOperator op)
        {
            var text = Expression.Call(
                Expression.Call(member, nameof(Guid.ToString), Type.EmptyTypes),
                nameof(string.ToLower), Type.EmptyTypes);
            var comparison = Expression.Call(text,
                typeof(string).GetMethod(nameof(string.CompareTo), [typeof(string)])!,
                Expression.Constant(Guid.Parse(value).ToString()));
            var zero = Expression.Constant(0);
            return op switch
            {
                TableFilterOperator.GreaterThan => Expression.GreaterThan(comparison, zero),
                TableFilterOperator.GreaterOrEqual => Expression.GreaterThanOrEqual(comparison, zero),
                TableFilterOperator.LessThan => Expression.LessThan(comparison, zero),
                TableFilterOperator.LessOrEqual => Expression.LessThanOrEqual(comparison, zero),
                _ => throw new InvalidOperationException($"Unsupported Guid operator {op}.")
            };
        }
        Expression Compare(string value, TableFilterOperator op) => op switch
        {
            TableFilterOperator.Equals => Expression.Equal(member, Constant(value)),
            TableFilterOperator.NotEquals => Expression.NotEqual(member, Constant(value)),
            TableFilterOperator.GreaterThan or TableFilterOperator.GreaterOrEqual or
                TableFilterOperator.LessThan or TableFilterOperator.LessOrEqual when type == typeof(Guid)
                => GuidCompare(value, op),
            TableFilterOperator.GreaterThan => Expression.GreaterThan(member, Constant(value)),
            TableFilterOperator.GreaterOrEqual => Expression.GreaterThanOrEqual(member, Constant(value)),
            TableFilterOperator.LessThan => Expression.OrElse(isNull, Expression.LessThan(member, Constant(value))),
            TableFilterOperator.LessOrEqual => Expression.OrElse(isNull, Expression.LessThanOrEqual(member, Constant(value))),
            _ => throw new InvalidOperationException($"Unsupported scalar operator {op}.")
        };
        return filter.Operator switch
        {
            TableFilterOperator.IsNull => isNull,
            TableFilterOperator.IsNotNull => Expression.Not(isNull),
            TableFilterOperator.In => filter.Values.Select(value => Compare(value, TableFilterOperator.Equals)).Aggregate(Expression.OrElse),
            TableFilterOperator.NotIn => Expression.Not(filter.Values.Select(value => Compare(value, TableFilterOperator.Equals)).Aggregate(Expression.OrElse)),
            TableFilterOperator.Between => Expression.AndAlso(Compare(filter.Value!, TableFilterOperator.GreaterOrEqual),
                Compare(filter.ValueTo!, TableFilterOperator.LessOrEqual)),
            _ => Compare(filter.Value!, filter.Operator)
        };
    }

    private static string PropertyName(string field) => field.ToLowerInvariant() switch
    {
        "id" => nameof(Artifact.Id),
        "artifacttype" => nameof(Artifact.ArtifactType),
        "storagekind" => nameof(Artifact.StorageKind),
        "status" => nameof(Artifact.Status),
        "title" => nameof(Artifact.Title),
        "group" => nameof(Artifact.Group),
        "filename" => nameof(Artifact.FileName),
        "producer" => nameof(Artifact.Producer),
        "createdatutc" => nameof(Artifact.CreatedAtUtc),
        "contentlength" => nameof(Artifact.ContentLength),
        _ => throw new InvalidOperationException($"Unknown artifact field {field}.")
    };

    private async Task<IReadOnlyList<ArtifactMetadataDto>> LoadCompleteArtifactsAsync(
        CancellationToken cancellationToken)
    {
        if (_completeArtifacts is not null)
        {
            return _completeArtifacts;
        }

        var result = await artifactService.QueryAsync(new ArtifactQueryRequest
        {
            Skip = 0,
            Take = options.Value.MaxExportRows,
            CompleteResult = true
        }, cancellationToken);
        if (result.Skip != 0 || result.Take <= 0 || result.Take > options.Value.MaxExportRows ||
            result.TotalCount < 0 || result.TotalCount > options.Value.MaxExportRows ||
            result.Items.Count != result.TotalCount)
        {
            throw new InvalidOperationException("Foundation artifacts did not return one bounded complete-result snapshot.");
        }

        _completeArtifacts = result.Items;
        return _completeArtifacts;
    }

    private TableDefinitionDto GetDefinition() =>
        new(
            Key,
            "Foundation Artifacts",
            [
                new("id", "Id", TableFieldDataType.Guid, IsKey: true),
                new("artifactType", "Type", TableFieldDataType.String),
                new("storageKind", "Storage", TableFieldDataType.String),
                new("status", "Status", TableFieldDataType.String),
                new("title", "Title", TableFieldDataType.String),
                new("group", "Group", TableFieldDataType.String),
                new("fileName", "File Name", TableFieldDataType.String),
                new("producer", "Producer", TableFieldDataType.String),
                new("createdAtUtc", "Created", TableFieldDataType.DateTime, Format: "u"),
                new("contentLength", "Bytes", TableFieldDataType.Long)
            ],
            CanExport: true,
            KeyFields: ["id"],
            Processing: new(
                TableQueryProcessingMode.Mixed,
                options.Value.MaxTake),
            SearchEnabled: true,
            SearchFields: ["title", "group", "fileName", "producer"],
            StableSort:
            [
                new() { Field = "createdAtUtc", Direction = TableSortDirection.Desc },
                new() { Field = "id" }
            ],
            Paging: new(options.Value.DefaultTake, options.Value.MaxTake));
}
