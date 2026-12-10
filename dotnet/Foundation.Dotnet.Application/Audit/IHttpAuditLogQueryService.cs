namespace Foundation.Dotnet.Application.Audit;

public interface IHttpAuditLogQueryService
{
    Task<PagedResult<HttpAuditLogListItem>> ListAsync(
        HttpAuditLogFilter filter,
        CancellationToken cancellationToken);

    Task<HttpAuditLogDetail?> GetAsync(Guid id, CancellationToken cancellationToken);
}
