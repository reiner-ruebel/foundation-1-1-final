using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.TableQueries;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Hosting.TableQueries;

public sealed class FoundationSemanticActivityTableQueryProvider(
    IFoundationSemanticActivityQueryService activityQuery,
    IOptions<FoundationTableQueryOptions> options) : ITableQueryProvider
{
    public const string Key = "foundation.identity.semantic-activity";
    private const int SemanticActivityMaxTake = 250;

    private static readonly TableFilterOperator[] EqualsOrInOperators =
    [
        TableFilterOperator.Equals,
        TableFilterOperator.In
    ];

    private static readonly TableFilterOperator[] EqualsOperators =
    [
        TableFilterOperator.Equals
    ];

    private static readonly TableFilterOperator[] DateRangeOperators =
    [
        TableFilterOperator.GreaterOrEqual,
        TableFilterOperator.LessOrEqual,
        TableFilterOperator.Between
    ];

    public string TableKey => Key;

    public Task<TableDefinitionDto> GetDefinitionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(GetDefinition(options.Value));

    public async Task<TableQueryResultDto> QueryAsync(
        TableQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var definition = GetDefinition(options.Value);
        var filter = ToSemanticFilter(request, definition);
        var result = await activityQuery.QueryAsync(filter, cancellationToken);
        var rows = result.Items.Select(item => new Dictionary<string, object?>
        {
            ["auditEventId"] = item.Id,
            ["occurredAtUtc"] = item.OccurredAtUtc,
            ["eventType"] = item.EventType,
            ["eventFamily"] = item.EventFamily,
            ["category"] = item.Category,
            ["outcome"] = item.Outcome,
            ["result"] = item.Outcome,
            ["actorUserId"] = item.Actor.UserId,
            ["actorUserName"] = item.Actor.DisplayName,
            ["actorCompanyId"] = item.Actor.CompanyId,
            ["targetType"] = item.Target.Type,
            ["targetId"] = item.Target.Id,
            ["targetDisplayName"] = item.Target.DisplayName,
            ["targetUserId"] = item.Target.UserId,
            ["companyId"] = item.Target.CompanyId,
            ["companyName"] = item.Target.CompanyName,
            ["reasonCode"] = item.ReasonCode,
            ["reasonText"] = item.ReasonText,
            ["failureReasonBucket"] = item.FailureReasonBucket,
            ["knownUser"] = item.KnownUser,
            ["authFlow"] = item.AuthFlow,
            ["authPhase"] = item.AuthPhase,
            ["correlationId"] = item.Linkage.CorrelationId,
            ["traceId"] = item.Linkage.TraceId,
            ["httpAuditLogId"] = item.Linkage.HttpAuditLogId,
            ["safeMetadata"] = item.SafeMetadata
        }).ToList<IReadOnlyDictionary<string, object?>>();

        return new TableQueryResultDto(
            definition.TableKey,
            definition.Title,
            definition.Columns,
            rows,
            result.TotalCount,
            result.Skip,
            result.Take);
    }

    private static FoundationSemanticActivityFilter ToSemanticFilter(
        TableQueryRequest request,
        TableDefinitionDto definition)
    {
        var filter = new FoundationSemanticActivityFilter
        {
            Search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim(),
            Skip = Math.Max(0, request.Skip),
            Take = request.Take,
            CompleteResult = request.CompleteResult,
            RequiredStableSort = request.RequiredStableSort
        };

        foreach (var condition in request.Filters ?? [])
        {
            ApplyFilter(filter, condition, definition.TableKey);
        }

        var sort = request.Sort?.FirstOrDefault();
        if (sort is not null)
        {
            filter.SortBy = ParseSortField(sort.Field, definition.TableKey);
            filter.SortDirection = sort.Direction;
        }

        return filter;
    }

    private static void ApplyFilter(
        FoundationSemanticActivityFilter filter,
        TableFilterCondition condition,
        string tableKey)
    {
        var field = NormalizeField(condition.Field);
        switch (field)
        {
            case "fromUtc":
                filter.OccurredFromUtc = ParseDateTime(RequireSingleValue(condition, tableKey));
                return;
            case "toUtc":
                filter.OccurredToUtc = ParseDateTime(RequireSingleValue(condition, tableKey));
                return;
            case "occurredAtUtc":
                ApplyOccurredAtFilter(filter, condition, tableKey);
                return;
            case "companyId":
                filter.CompanyIds = GetValues(condition, tableKey).Select(ParseGuid).ToArray();
                return;
            case "targetUserId":
                filter.TargetUserId = ParseGuid(RequireSingleValue(condition, tableKey));
                return;
            case "actorUserId":
                filter.ActorUserId = ParseGuid(RequireSingleValue(condition, tableKey));
                return;
            case "eventType":
                filter.EventType = RequireSingleValue(condition, tableKey);
                return;
            case "eventFamily":
                filter.EventFamily = RequireSingleValue(condition, tableKey);
                return;
            case "outcome":
            case "result":
                filter.Outcome = RequireSingleValue(condition, tableKey);
                return;
            case "targetType":
                filter.TargetType = RequireSingleValue(condition, tableKey);
                return;
            case "knownUser":
                filter.KnownUser = ParseBoolean(RequireSingleValue(condition, tableKey));
                return;
            case "failureReasonBucket":
                filter.FailureReasonBucket = RequireSingleValue(condition, tableKey);
                return;
            case "authFlow":
                filter.AuthFlow = RequireSingleValue(condition, tableKey);
                return;
            case "authPhase":
                filter.AuthPhase = RequireSingleValue(condition, tableKey);
                return;
            default:
                throw new InvalidOperationException($"Field '{condition.Field}' is not filterable for table '{tableKey}'.");
        }
    }

    private static void ApplyOccurredAtFilter(
        FoundationSemanticActivityFilter filter,
        TableFilterCondition condition,
        string tableKey)
    {
        switch (condition.Operator)
        {
            case TableFilterOperator.GreaterOrEqual:
            case TableFilterOperator.GreaterThan:
                filter.OccurredFromUtc = ParseDateTime(RequireSingleValue(condition, tableKey));
                return;
            case TableFilterOperator.LessOrEqual:
            case TableFilterOperator.LessThan:
                filter.OccurredToUtc = ParseDateTime(RequireSingleValue(condition, tableKey));
                return;
            case TableFilterOperator.Between:
                filter.OccurredFromUtc = ParseDateTime(RequireSingleValue(condition, tableKey));
                filter.OccurredToUtc = ParseDateTime(condition.ValueTo ?? throw new InvalidOperationException(
                    $"Filter '{condition.Field}' on table '{tableKey}' requires a ValueTo."));
                return;
            default:
                throw new InvalidOperationException($"Operator '{condition.Operator}' is not supported for field '{condition.Field}'.");
        }
    }

    private static FoundationSemanticActivitySortField ParseSortField(string field, string tableKey) =>
        NormalizeField(field) switch
        {
            "occurredAtUtc" => FoundationSemanticActivitySortField.OccurredAtUtc,
            "eventType" => FoundationSemanticActivitySortField.EventType,
            "eventFamily" => FoundationSemanticActivitySortField.EventFamily,
            "outcome" or "result" => FoundationSemanticActivitySortField.Outcome,
            _ => throw new InvalidOperationException($"Field '{field}' is not sortable for table '{tableKey}'.")
        };

    private static IReadOnlyList<string> GetValues(TableFilterCondition condition, string tableKey) =>
        condition.Operator switch
        {
            TableFilterOperator.Equals => [RequireSingleValue(condition, tableKey)],
            TableFilterOperator.In => condition.Values
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .ToArray(),
            _ => throw new InvalidOperationException($"Operator '{condition.Operator}' is not supported for field '{condition.Field}'.")
        };

    private static string RequireSingleValue(TableFilterCondition condition, string tableKey)
    {
        if (!string.IsNullOrWhiteSpace(condition.Value))
        {
            return condition.Value.Trim();
        }

        if (condition.Values.Count == 1 && !string.IsNullOrWhiteSpace(condition.Values[0]))
        {
            return condition.Values[0].Trim();
        }

        throw new InvalidOperationException($"Filter '{condition.Field}' on table '{tableKey}' requires a single value.");
    }

    private static DateTime ParseDateTime(string value)
    {
        if (DateTime.TryParse(value, out var parsed))
        {
            return parsed.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc)
                : parsed.ToUniversalTime();
        }

        throw new InvalidOperationException($"Date-time filter value '{value}' is not valid.");
    }

    private static Guid ParseGuid(string value)
    {
        if (Guid.TryParse(value, out var parsed))
        {
            return parsed;
        }

        throw new InvalidOperationException("GUID filter value is not valid.");
    }

    private static bool ParseBoolean(string value)
    {
        if (bool.TryParse(value.Trim(), out var parsed))
        {
            return parsed;
        }

        throw new InvalidOperationException($"Boolean filter value '{value}' is not valid.");
    }

    private static string NormalizeField(string field) =>
        field.Trim();

    private static TableDefinitionDto GetDefinition(FoundationTableQueryOptions tableOptions) =>
        new(
            Key,
            "Foundation Semantic Identity Activity",
            [
                new("auditEventId", "Event Id", TableFieldDataType.Guid, Filterable: false, IsKey: true),
                new("occurredAtUtc", "Occurred", TableFieldDataType.DateTime, Filterable: true, Format: "u", FilterOperators: DateRangeOperators),
                new("fromUtc", "From", TableFieldDataType.DateTime, Sortable: false, VisibleByDefault: false, FilterOperators: DateRangeOperators),
                new("toUtc", "To", TableFieldDataType.DateTime, Sortable: false, VisibleByDefault: false, FilterOperators: DateRangeOperators),
                new("eventFamily", "Family", TableFieldDataType.String, FilterOperators: EqualsOperators),
                new("eventType", "Event Type", TableFieldDataType.String, FilterOperators: EqualsOperators),
                new("category", "Category", TableFieldDataType.String, Filterable: false, Sortable: false),
                new("outcome", "Outcome", TableFieldDataType.String, FilterOperators: EqualsOperators),
                new("result", "Result", TableFieldDataType.String, VisibleByDefault: false, FilterOperators: EqualsOperators),
                new("actorUserId", "Actor User Id", TableFieldDataType.Guid, FilterOperators: EqualsOperators),
                new("actorUserName", "Actor", TableFieldDataType.String, Filterable: false),
                new("actorCompanyId", "Actor Company Id", TableFieldDataType.Guid, Filterable: false, VisibleByDefault: false),
                new("targetType", "Target Type", TableFieldDataType.String, FilterOperators: EqualsOperators),
                new("targetId", "Target Id", TableFieldDataType.String, Filterable: false, VisibleByDefault: false),
                new("targetDisplayName", "Target", TableFieldDataType.String, Filterable: false),
                new("targetUserId", "Target User Id", TableFieldDataType.Guid, FilterOperators: EqualsOperators),
                new("companyId", "Company Id", TableFieldDataType.Guid, FilterOperators: EqualsOrInOperators),
                new("companyName", "Company", TableFieldDataType.String, Filterable: false),
                new("knownUser", "Known User", TableFieldDataType.Boolean, FilterOperators: EqualsOperators),
                new("failureReasonBucket", "Failure Bucket", TableFieldDataType.String, FilterOperators: EqualsOperators),
                new("authFlow", "Auth Flow", TableFieldDataType.String, FilterOperators: EqualsOperators, VisibleByDefault: false),
                new("authPhase", "Auth Phase", TableFieldDataType.String, FilterOperators: EqualsOperators, VisibleByDefault: false),
                new("reasonCode", "Reason Code", TableFieldDataType.String, Filterable: false, VisibleByDefault: false),
                new("reasonText", "Reason", TableFieldDataType.String, Filterable: false, VisibleByDefault: false),
                new("correlationId", "Correlation Id", TableFieldDataType.String, Filterable: false, VisibleByDefault: false),
                new("traceId", "Trace Id", TableFieldDataType.String, Filterable: false, VisibleByDefault: false),
                new("httpAuditLogId", "HTTP Audit Log Id", TableFieldDataType.Guid, Filterable: false, VisibleByDefault: false),
                new("safeMetadata", "Safe Metadata", TableFieldDataType.Json, Filterable: false, Sortable: false, VisibleByDefault: false)
            ],
            CanExport: true,
            KeyFields: ["auditEventId"],
            Facets:
            [
                new("eventFamily", "Family", TableFieldDataType.String, Multiple: false),
                new("eventType", "Event Type", TableFieldDataType.String, Multiple: false),
                new("outcome", "Outcome", TableFieldDataType.String, Multiple: false),
                new("targetType", "Target Type", TableFieldDataType.String, Multiple: false),
                new("knownUser", "Known User", TableFieldDataType.Boolean, Multiple: false)
            ],
            RequiredPermissionName: FoundationPermissionNames.IdentityAuditView,
            Processing: new(TableQueryProcessingMode.ServerSide),
            SearchEnabled: true,
            SearchFields:
            [
                "eventType",
                "eventFamily",
                "outcome",
                "actorUserName",
                "targetType",
                "targetDisplayName",
                "reasonCode",
                "reasonText",
                "failureReasonBucket",
                "authFlow",
                "authPhase",
                "correlationId",
                "traceId"
            ],
            StableSort:
            [
                new() { Field = "occurredAtUtc", Direction = TableSortDirection.Desc },
                new() { Field = "auditEventId" }
            ],
            Paging: new(
                Math.Min(tableOptions.DefaultTake, SemanticActivityMaxTake),
                Math.Min(tableOptions.MaxTake, SemanticActivityMaxTake)));
}
