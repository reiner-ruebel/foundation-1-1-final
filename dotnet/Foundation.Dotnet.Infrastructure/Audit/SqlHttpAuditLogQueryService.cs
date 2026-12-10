using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Audit;

public sealed class SqlHttpAuditLogQueryService(FoundationDbContext db) : IHttpAuditLogQueryService
{
    private const int MaxTake = 250;

    public async Task<PagedResult<HttpAuditLogListItem>> ListAsync(
        HttpAuditLogFilter filter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var requestedTake = filter.Take ?? 50;
        var skip = Math.Max(0, filter.Skip ?? 0);
        var take = Math.Clamp(requestedTake <= 0 ? 50 : requestedTake, 1, MaxTake);

        var query = ApplyFilters(db.HttpAuditLogs.AsNoTracking(), filter);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(log => log.StartedAtUtc)
            .Skip(skip)
            .Take(take)
            .Select(log => new HttpAuditLogListItem(
                log.Id,
                log.Direction,
                log.ApplicationName,
                log.EnvironmentName,
                log.CorrelationId,
                log.TraceId,
                log.StartedAtUtc,
                log.CompletedAtUtc,
                log.DurationMs,
                log.HttpMethod,
                log.Path,
                log.TargetUrl,
                log.StatusCode,
                log.Succeeded,
                log.UserName,
                log.CompanyName,
                log.ExceptionType))
            .ToListAsync(cancellationToken);

        return new PagedResult<HttpAuditLogListItem>(items, total, skip, take);
    }

    public Task<HttpAuditLogDetail?> GetAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        db.HttpAuditLogs
            .AsNoTracking()
            .Where(log => log.Id == id)
            .Select(log => new HttpAuditLogDetail(
                log.Id,
                log.Direction,
                log.ApplicationName,
                log.EnvironmentName,
                log.CorrelationId,
                log.TraceId,
                log.RequestId,
                log.ParentAuditLogId,
                log.StartedAtUtc,
                log.CompletedAtUtc,
                log.DurationMs,
                log.HttpMethod,
                log.Scheme,
                log.Host,
                log.Path,
                log.QueryString,
                log.RoutePattern,
                log.TargetUrl,
                log.StatusCode,
                log.Succeeded,
                log.UserId,
                log.UserName,
                log.CompanyId,
                log.CompanyName,
                log.OriginalActorUserId,
                log.EffectiveSubjectUserId,
                log.ImpersonationSessionId,
                log.ImpersonationStartedAtUtc,
                log.ImpersonationAbsoluteExpiresAtUtc,
                log.ImpersonationStartReason,
                log.ImpersonationCorrelationId,
                log.IsAuthenticated,
                log.RemoteIpAddress,
                log.UserAgent,
                log.ProviderName,
                log.EndpointName,
                log.RequestHeadersJson,
                log.ResponseHeadersJson,
                log.RequestBody,
                log.ResponseBody,
                log.RequestBodyTruncated,
                log.ResponseBodyTruncated,
                log.RequestHeadersRedacted,
                log.ResponseHeadersRedacted,
                log.RequestBodyRedacted,
                log.ResponseBodyRedacted,
                log.ExceptionType,
                log.ExceptionMessage,
                log.ExceptionStackTrace,
                log.CreatedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);

    private static IQueryable<HttpAuditLog> ApplyFilters(
        IQueryable<HttpAuditLog> query,
        HttpAuditLogFilter filter)
    {
        if (filter.FromUtc is not null)
        {
            query = query.Where(log => log.StartedAtUtc >= filter.FromUtc.Value);
        }

        if (filter.ToUtc is not null)
        {
            query = query.Where(log => log.StartedAtUtc <= filter.ToUtc.Value);
        }

        if (filter.Direction is not null)
        {
            query = query.Where(log => log.Direction == filter.Direction.Value);
        }

        if (filter.StatusCode is not null)
        {
            query = query.Where(log => log.StatusCode == filter.StatusCode.Value);
        }

        if (filter.Succeeded is not null)
        {
            query = query.Where(log => log.Succeeded == filter.Succeeded.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Path))
        {
            var value = filter.Path.Trim();
            query = query.Where(log => log.Path != null && log.Path.Contains(value));
        }

        if (!string.IsNullOrWhiteSpace(filter.TargetUrl))
        {
            var value = filter.TargetUrl.Trim();
            query = query.Where(log => log.TargetUrl != null && log.TargetUrl.Contains(value));
        }

        if (!string.IsNullOrWhiteSpace(filter.UserName))
        {
            var value = filter.UserName.Trim();
            query = query.Where(log => log.UserName != null && log.UserName.Contains(value));
        }

        if (!string.IsNullOrWhiteSpace(filter.CorrelationId))
        {
            var value = filter.CorrelationId.Trim();
            query = query.Where(log => log.CorrelationId != null && log.CorrelationId.Contains(value));
        }

        if (!string.IsNullOrWhiteSpace(filter.TraceId))
        {
            var value = filter.TraceId.Trim();
            query = query.Where(log => log.TraceId != null && log.TraceId.Contains(value));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(log =>
                (log.Path != null && log.Path.Contains(search)) ||
                (log.TargetUrl != null && log.TargetUrl.Contains(search)) ||
                (log.UserName != null && log.UserName.Contains(search)) ||
                (log.CorrelationId != null && log.CorrelationId.Contains(search)) ||
                (log.TraceId != null && log.TraceId.Contains(search)) ||
                (log.ExceptionMessage != null && log.ExceptionMessage.Contains(search)));
        }

        return query;
    }
}
