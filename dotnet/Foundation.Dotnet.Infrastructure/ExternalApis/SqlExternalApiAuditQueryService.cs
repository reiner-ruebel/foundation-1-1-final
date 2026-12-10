using System.Data;
using System.Text;
using Foundation.Dotnet.Application.ExternalApis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

internal sealed class SqlExternalApiAuditQueryService(
    FoundationExternalApiAuditDbContext db,
    TimeProvider timeProvider) : IExternalApiAuditQueryService
{
    public async Task<ExternalApiAuditAggregationResult> QueryAggregationAsync(
        ExternalApiAuditQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        Validate(request);
        if (request.Skip != 0 || request.Take != ExternalApiAuditQueryRequest.MaximumResultCount || request.Sorts.Count != 0)
        {
            throw new ArgumentException("External API audit aggregation requires the complete bounded matching snapshot.", nameof(request));
        }

        var query = ApplyFilters(db.Attempts.AsNoTracking(), request);
        IDbContextTransaction? transaction = null;
        if (db.Database.IsRelational())
        {
            transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        }

        try
        {
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            var summary = await ReadSummaryAsync(query, cancellationToken);
            await ValidateSnapshotMetadataAsync(query, nowUtc, cancellationToken);
            var items = await query
                .OrderBy(item => item.CompletedAtUtc)
                .ThenBy(item => item.LogicalCallId)
                .ThenBy(item => item.AttemptOrdinal)
                .ThenBy(item => item.Id)
                .Select(item => new ExternalApiAuditAggregationItem(
                    item.Id,
                    item.LogicalCallId,
                    item.AttemptOrdinal,
                    item.CompletedAtUtc,
                    item.Outcome,
                    item.RequestBodyState == ExternalApiAuditBodyState.Empty ||
                        item.RequestBodyState == ExternalApiAuditBodyState.Captured ||
                        item.RequestBodyState == ExternalApiAuditBodyState.Truncated ||
                        item.ResponseBodyState == ExternalApiAuditBodyState.Empty ||
                        item.ResponseBodyState == ExternalApiAuditBodyState.Captured ||
                        item.ResponseBodyState == ExternalApiAuditBodyState.Truncated,
                    item.RequestBodyTruncated || item.ResponseBodyTruncated))
                .ToListAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
            return new ExternalApiAuditAggregationResult(summary, items, summary.AttemptCount);
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<ExternalApiAuditQueryResult> QueryAsync(
        ExternalApiAuditQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        Validate(request);

        var query = ApplyFilters(db.Attempts.AsNoTracking(), request);
        IDbContextTransaction? transaction = null;
        if (db.Database.IsRelational())
        {
            transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        }

        try
        {
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            var summary = await ReadSummaryAsync(query, cancellationToken);
            var totalCount = summary.AttemptCount;

            var selectedQuery = ApplySorts(query, request.Sorts)
                .Skip(request.Skip)
                .Take(request.Take);
            await ValidateSnapshotMetadataAsync(query, nowUtc, cancellationToken);
            var evidenceBytes = await MeasureReturnedEvidenceBytesAsync(selectedQuery, nowUtc, cancellationToken);
            if (evidenceBytes > request.MaximumEvidenceBytes)
            {
                throw new InvalidOperationException(
                    $"The selected external API audit detail exceeds the supported {request.MaximumEvidenceBytes} evidence bytes; no partial result was returned.");
            }

            var entities = await ProjectDetail(selectedQuery, nowUtc)
                .ToListAsync(cancellationToken);
            var items = entities.Select(entity =>
            {
                var item = SqlExternalApiAuditAttemptStore.Map(entity, nowUtc);
                SqlExternalApiAuditAttemptStore.Validate(item, nowUtc);
                return item;
            }).ToList();

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new ExternalApiAuditQueryResult(
                summary,
                items,
                totalCount,
                request.Skip,
                request.Take);
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    private static async Task<ExternalApiAuditQuerySummary> ReadSummaryAsync(
        IQueryable<FoundationExternalApiAuditAttempt> query,
        CancellationToken cancellationToken)
    {
        var totalCount = await query.CountAsync(cancellationToken);
        if (totalCount > ExternalApiAuditQueryRequest.MaximumResultCount)
        {
            throw new InvalidOperationException(
                $"The selected external API audit range contains more than the supported {ExternalApiAuditQueryRequest.MaximumResultCount} attempts.");
        }
        var logicalCallCount = await query.Select(item => item.LogicalCallId).Distinct().CountAsync(cancellationToken);
        var succeededCount = await query.CountAsync(item => item.Outcome == ExternalApiAttemptOutcome.Succeeded, cancellationToken);
        var failedCount = await query.CountAsync(item => item.Outcome == ExternalApiAttemptOutcome.Failed, cancellationToken);
        var cancelledCount = await query.CountAsync(item => item.Outcome == ExternalApiAttemptOutcome.Cancelled, cancellationToken);
        var payloadEvidenceCount = await query.CountAsync(
            item => item.RequestBodyState == ExternalApiAuditBodyState.Empty ||
                item.RequestBodyState == ExternalApiAuditBodyState.Captured ||
                item.RequestBodyState == ExternalApiAuditBodyState.Truncated ||
                item.ResponseBodyState == ExternalApiAuditBodyState.Empty ||
                item.ResponseBodyState == ExternalApiAuditBodyState.Captured ||
                item.ResponseBodyState == ExternalApiAuditBodyState.Truncated,
            cancellationToken);
        var truncatedCount = await query.CountAsync(item => item.RequestBodyTruncated || item.ResponseBodyTruncated, cancellationToken);
        return new ExternalApiAuditQuerySummary(
            logicalCallCount,
            totalCount,
            succeededCount,
            failedCount,
            cancelledCount,
            payloadEvidenceCount,
            truncatedCount);
    }

    internal static void Validate(ExternalApiAuditQueryRequest request)
    {
        if (request.StartUtcInclusive.Kind != DateTimeKind.Utc ||
            request.EndUtcExclusive.Kind != DateTimeKind.Utc ||
            request.EndUtcExclusive <= request.StartUtcInclusive ||
            request.EndUtcExclusive - request.StartUtcInclusive > TimeSpan.FromDays(366) ||
            request.Skip < 0 ||
            request.Take is < 1 or > ExternalApiAuditQueryRequest.MaximumResultCount ||
            request.Skip > ExternalApiAuditQueryRequest.MaximumResultCount ||
            (long)request.Skip + request.Take > ExternalApiAuditQueryRequest.MaximumResultCount ||
            request.MaximumEvidenceBytes is < 1 or > ExternalApiAuditQueryRequest.MaximumReturnedEvidenceBytes)
        {
            throw new ArgumentException("External API audit range and paging must be bounded UTC values.", nameof(request));
        }

        ValidateStrings(request.ProviderNames, 128, nameof(request.ProviderNames));
        ValidateStrings(request.EndpointNames, 256, nameof(request.EndpointNames));
        if (request.Outcomes.Count > ExternalApiAuditQueryRequest.MaximumFilterValues ||
            request.Outcomes.Any(value => !Enum.IsDefined(value)) ||
            request.Outcomes.Distinct().Count() != request.Outcomes.Count ||
            request.StatusCodes.Count > ExternalApiAuditQueryRequest.MaximumFilterValues ||
            request.StatusCodes.Any(value => value is < 100 or > 599) ||
            request.StatusCodes.Distinct().Count() != request.StatusCodes.Count ||
            request.Sorts.Count > 3 ||
            request.Sorts.Any(sort => !Enum.IsDefined(sort.Field) || !Enum.IsDefined(sort.Direction)) ||
            request.Sorts.Select(sort => sort.Field).Distinct().Count() != request.Sorts.Count)
        {
            throw new ArgumentException("External API audit filters or sorts are invalid.", nameof(request));
        }

        if (request.AuditId == Guid.Empty || request.LogicalCallId == Guid.Empty ||
            request.BusinessCorrelationId?.Length > 128 ||
            (request.BusinessCorrelationContains && string.IsNullOrWhiteSpace(request.BusinessCorrelationId)))
        {
            throw new ArgumentException("External API audit identity filters are invalid.", nameof(request));
        }
    }

    private static IQueryable<FoundationExternalApiAuditAttempt> ApplyFilters(
        IQueryable<FoundationExternalApiAuditAttempt> query,
        ExternalApiAuditQueryRequest request)
    {
        query = query.Where(item =>
            item.CompletedAtUtc >= request.StartUtcInclusive &&
            item.CompletedAtUtc < request.EndUtcExclusive);
        if (request.ProviderNames.Count > 0)
        {
            query = query.Where(item => request.ProviderNames.Contains(item.ProviderName));
        }
        if (request.EndpointNames.Count > 0)
        {
            query = query.Where(item => request.EndpointNames.Contains(item.EndpointName));
        }
        if (request.Outcomes.Count > 0)
        {
            query = query.Where(item => request.Outcomes.Contains(item.Outcome));
        }
        if (request.StatusCodes.Count > 0)
        {
            query = query.Where(item => item.StatusCode != null && request.StatusCodes.Contains(item.StatusCode.Value));
        }
        if (request.AuditId is Guid auditId)
        {
            query = query.Where(item => item.Id == auditId);
        }
        if (request.LogicalCallId is Guid logicalCallId)
        {
            query = query.Where(item => item.LogicalCallId == logicalCallId);
        }
        if (!string.IsNullOrWhiteSpace(request.BusinessCorrelationId))
        {
            var correlation = request.BusinessCorrelationId;
            query = request.BusinessCorrelationContains
                ? query.Where(item => (item.BusinessCorrelationId ?? string.Empty).Contains(correlation))
                : query.Where(item => item.BusinessCorrelationId == correlation);
        }
        return query;
    }

    private static async Task ValidateSnapshotMetadataAsync(
        IQueryable<FoundationExternalApiAuditAttempt> query,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        await foreach (var entity in ProjectMetadata(query)
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken))
        {
            SqlExternalApiAuditAttemptStore.ValidateMetadata(entity, nowUtc);
        }
    }

    private static async Task<long> MeasureReturnedEvidenceBytesAsync(
        IQueryable<FoundationExternalApiAuditAttempt> query,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        long total = 0;
        await foreach (var entity in ProjectMetadata(query)
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken))
        {
            SqlExternalApiAuditAttemptStore.ValidateMetadata(entity, nowUtc);
            var model = SqlExternalApiAuditAttemptStore.Map(entity, nowUtc);
            total = checked(total + 256 + TextBytes(model) + BodyBytes(model.RequestBody) + BodyBytes(model.ResponseBody));
        }

        return total;
    }

    private static IQueryable<FoundationExternalApiAuditAttempt> ProjectMetadata(
        IQueryable<FoundationExternalApiAuditAttempt> query) =>
        query.Select(item => new FoundationExternalApiAuditAttempt
        {
            Id = item.Id,
            LogicalCallId = item.LogicalCallId,
            BusinessCorrelationId = item.BusinessCorrelationId,
            OriginalActorUserId = item.OriginalActorUserId,
            EffectiveSubjectUserId = item.EffectiveSubjectUserId,
            ImpersonationSessionId = item.ImpersonationSessionId,
            ImpersonationStartedAtUtc = item.ImpersonationStartedAtUtc,
            ImpersonationAbsoluteExpiresAtUtc = item.ImpersonationAbsoluteExpiresAtUtc,
            ImpersonationStartReason = item.ImpersonationStartReason,
            ImpersonationCorrelationId = item.ImpersonationCorrelationId,
            AttemptOrdinal = item.AttemptOrdinal,
            ProviderName = item.ProviderName,
            EndpointName = item.EndpointName,
            AuditManifestVersion = item.AuditManifestVersion,
            HttpMethod = item.HttpMethod,
            Scheme = item.Scheme,
            Host = item.Host,
            Path = item.Path,
            QueryNamesJson = item.QueryNamesJson,
            StartedAtUtc = item.StartedAtUtc,
            CompletedAtUtc = item.CompletedAtUtc,
            DurationMs = item.DurationMs,
            Outcome = item.Outcome,
            StatusCode = item.StatusCode,
            ErrorCode = item.ErrorCode,
            RequestHeadersJson = item.RequestHeadersJson,
            ResponseHeadersJson = item.ResponseHeadersJson,
            RequestBodyState = item.RequestBodyState,
            RequestBody = item.RequestBody == null ? null : string.Empty,
            RequestOriginalByteCount = item.RequestOriginalByteCount,
            RequestRedactedByteCount = item.RequestRedactedByteCount,
            RequestRedactedSha256 = item.RequestRedactedSha256,
            RequestBodyTruncated = item.RequestBodyTruncated,
            RequestPayloadExpiresAtUtc = item.RequestPayloadExpiresAtUtc,
            ResponseBodyState = item.ResponseBodyState,
            ResponseBody = item.ResponseBody == null ? null : string.Empty,
            ResponseOriginalByteCount = item.ResponseOriginalByteCount,
            ResponseRedactedByteCount = item.ResponseRedactedByteCount,
            ResponseRedactedSha256 = item.ResponseRedactedSha256,
            ResponseBodyTruncated = item.ResponseBodyTruncated,
            ResponsePayloadExpiresAtUtc = item.ResponsePayloadExpiresAtUtc,
            CreatedAtUtc = item.CreatedAtUtc
        });

    internal static IQueryable<FoundationExternalApiAuditAttempt> ProjectDetail(
        IQueryable<FoundationExternalApiAuditAttempt> query,
        DateTime nowUtc) =>
        query.Select(item => new FoundationExternalApiAuditAttempt
        {
            Id = item.Id,
            LogicalCallId = item.LogicalCallId,
            BusinessCorrelationId = item.BusinessCorrelationId,
            OriginalActorUserId = item.OriginalActorUserId,
            EffectiveSubjectUserId = item.EffectiveSubjectUserId,
            ImpersonationSessionId = item.ImpersonationSessionId,
            ImpersonationStartedAtUtc = item.ImpersonationStartedAtUtc,
            ImpersonationAbsoluteExpiresAtUtc = item.ImpersonationAbsoluteExpiresAtUtc,
            ImpersonationStartReason = item.ImpersonationStartReason,
            ImpersonationCorrelationId = item.ImpersonationCorrelationId,
            AttemptOrdinal = item.AttemptOrdinal,
            ProviderName = item.ProviderName,
            EndpointName = item.EndpointName,
            AuditManifestVersion = item.AuditManifestVersion,
            HttpMethod = item.HttpMethod,
            Scheme = item.Scheme,
            Host = item.Host,
            Path = item.Path,
            QueryNamesJson = item.QueryNamesJson,
            StartedAtUtc = item.StartedAtUtc,
            CompletedAtUtc = item.CompletedAtUtc,
            DurationMs = item.DurationMs,
            Outcome = item.Outcome,
            StatusCode = item.StatusCode,
            ErrorCode = item.ErrorCode,
            RequestHeadersJson = item.RequestHeadersJson,
            ResponseHeadersJson = item.ResponseHeadersJson,
            RequestBodyState = item.RequestBodyState,
            RequestBody = item.RequestPayloadExpiresAtUtc != null && item.RequestPayloadExpiresAtUtc <= nowUtc
                ? null
                : item.RequestBody,
            RequestOriginalByteCount = item.RequestOriginalByteCount,
            RequestRedactedByteCount = item.RequestRedactedByteCount,
            RequestRedactedSha256 = item.RequestRedactedSha256,
            RequestBodyTruncated = item.RequestBodyTruncated,
            RequestPayloadExpiresAtUtc = item.RequestPayloadExpiresAtUtc,
            ResponseBodyState = item.ResponseBodyState,
            ResponseBody = item.ResponsePayloadExpiresAtUtc != null && item.ResponsePayloadExpiresAtUtc <= nowUtc
                ? null
                : item.ResponseBody,
            ResponseOriginalByteCount = item.ResponseOriginalByteCount,
            ResponseRedactedByteCount = item.ResponseRedactedByteCount,
            ResponseRedactedSha256 = item.ResponseRedactedSha256,
            ResponseBodyTruncated = item.ResponseBodyTruncated,
            ResponsePayloadExpiresAtUtc = item.ResponsePayloadExpiresAtUtc,
            CreatedAtUtc = item.CreatedAtUtc
        });

    private static long TextBytes(ExternalApiAuditAttemptWriteModel model) =>
        Encoding.UTF8.GetByteCount(model.BusinessCorrelationId ?? string.Empty) +
        Encoding.UTF8.GetByteCount(model.ProviderName) +
        Encoding.UTF8.GetByteCount(model.EndpointName) +
        Encoding.UTF8.GetByteCount(model.AuditManifestVersion) +
        Encoding.UTF8.GetByteCount(model.HttpMethod) +
        Encoding.UTF8.GetByteCount(model.Scheme ?? string.Empty) +
        Encoding.UTF8.GetByteCount(model.Host ?? string.Empty) +
        Encoding.UTF8.GetByteCount(model.Path) +
        Encoding.UTF8.GetByteCount(model.QueryNamesJson) +
        Encoding.UTF8.GetByteCount(model.RequestHeadersJson) +
        Encoding.UTF8.GetByteCount(model.ResponseHeadersJson);

    private static long BodyBytes(ExternalApiAuditBodyEvidence body)
    {
        if (body.Content is null || body.State == ExternalApiAuditBodyState.Empty)
        {
            return 0;
        }

        return body.State == ExternalApiAuditBodyState.Truncated &&
            body.RedactedByteCount > ExternalApiAuditOptions.MaximumBodyBytes
                ? ExternalApiAuditOptions.MaximumBodyBytes
                : body.RedactedByteCount;
    }

    private static IOrderedQueryable<FoundationExternalApiAuditAttempt> ApplySorts(
        IQueryable<FoundationExternalApiAuditAttempt> query,
        IReadOnlyList<ExternalApiAuditQuerySort> sorts)
    {
        IOrderedQueryable<FoundationExternalApiAuditAttempt>? ordered = null;
        foreach (var sort in sorts)
        {
            var descending = sort.Direction == ExternalApiAuditQuerySortDirection.Descending;
            ordered = sort.Field switch
            {
                ExternalApiAuditQuerySortField.CompletedAtUtc => Order(ordered, query, item => item.CompletedAtUtc, descending),
                ExternalApiAuditQuerySortField.StartedAtUtc => Order(ordered, query, item => item.StartedAtUtc, descending),
                ExternalApiAuditQuerySortField.DurationMs => Order(ordered, query, item => item.DurationMs, descending),
                ExternalApiAuditQuerySortField.ProviderName => Order(ordered, query, item => item.ProviderName, descending),
                ExternalApiAuditQuerySortField.EndpointName => Order(ordered, query, item => item.EndpointName, descending),
                ExternalApiAuditQuerySortField.Outcome => Order(ordered, query, item => item.Outcome, descending),
                ExternalApiAuditQuerySortField.StatusCode => Order(ordered, query, item => item.StatusCode, descending),
                ExternalApiAuditQuerySortField.AttemptOrdinal => Order(ordered, query, item => item.AttemptOrdinal, descending),
                ExternalApiAuditQuerySortField.LogicalCallId => Order(ordered, query, item => item.LogicalCallId, descending),
                _ => throw new InvalidOperationException("External API audit sort is unsupported.")
            };
        }

        ordered ??= query.OrderByDescending(item => item.CompletedAtUtc);
        return ordered.ThenBy(item => item.LogicalCallId)
            .ThenBy(item => item.AttemptOrdinal)
            .ThenBy(item => item.Id);
    }

    private static IOrderedQueryable<FoundationExternalApiAuditAttempt> Order<TKey>(
        IOrderedQueryable<FoundationExternalApiAuditAttempt>? ordered,
        IQueryable<FoundationExternalApiAuditAttempt> source,
        System.Linq.Expressions.Expression<Func<FoundationExternalApiAuditAttempt, TKey>> selector,
        bool descending) =>
        ordered is null
            ? descending ? source.OrderByDescending(selector) : source.OrderBy(selector)
            : descending ? ordered.ThenByDescending(selector) : ordered.ThenBy(selector);

    private static void ValidateStrings(IReadOnlyList<string> values, int maximumLength, string name)
    {
        if (values.Count > ExternalApiAuditQueryRequest.MaximumFilterValues ||
            values.Any(value => string.IsNullOrWhiteSpace(value) || value.Length > maximumLength) ||
            values.Distinct(StringComparer.Ordinal).Count() != values.Count)
        {
            throw new ArgumentException($"{name} contains invalid values.", name);
        }
    }
}
