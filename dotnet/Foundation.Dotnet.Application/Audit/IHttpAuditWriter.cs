namespace Foundation.Dotnet.Application.Audit;

public interface IHttpAuditWriter
{
    Task WriteAsync(HttpAuditLogWriteModel model, CancellationToken cancellationToken);
}
