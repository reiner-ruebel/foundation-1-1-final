using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;

namespace Foundation.Dotnet.Infrastructure.Audit;

public sealed class SqlHttpAuditWriter(FoundationDbContext db) : IHttpAuditWriter
{
    public async Task WriteAsync(
        HttpAuditLogWriteModel model,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);

        db.HttpAuditLogs.Add(Map(model));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static HttpAuditLog Map(HttpAuditLogWriteModel model) =>
        new()
        {
            Id = model.Id,
            Direction = model.Direction,
            ApplicationName = Truncate(model.ApplicationName, 128),
            EnvironmentName = Truncate(model.EnvironmentName, 64),
            CorrelationId = Truncate(model.CorrelationId, 128),
            TraceId = Truncate(model.TraceId, 128),
            RequestId = Truncate(model.RequestId, 128),
            ParentAuditLogId = model.ParentAuditLogId,
            StartedAtUtc = model.StartedAtUtc,
            CompletedAtUtc = model.CompletedAtUtc,
            DurationMs = model.DurationMs,
            HttpMethod = Truncate(model.HttpMethod, 16),
            Scheme = Truncate(model.Scheme, 16),
            Host = Truncate(model.Host, 512),
            Path = Truncate(model.Path, 2048),
            QueryString = Truncate(model.QueryString, 4000),
            RoutePattern = Truncate(model.RoutePattern, 2048),
            TargetUrl = Truncate(model.TargetUrl, 4000),
            StatusCode = model.StatusCode,
            Succeeded = model.Succeeded,
            UserId = Truncate(model.UserId, 128),
            UserName = Truncate(model.UserName, 256),
            CompanyId = Truncate(model.CompanyId, 128),
            CompanyName = Truncate(model.CompanyName, 256),
            OriginalActorUserId = Truncate(model.OriginalActorUserId, 128),
            EffectiveSubjectUserId = Truncate(model.EffectiveSubjectUserId, 128),
            ImpersonationSessionId = model.ImpersonationSessionId,
            ImpersonationStartedAtUtc = model.ImpersonationStartedAtUtc,
            ImpersonationAbsoluteExpiresAtUtc = model.ImpersonationAbsoluteExpiresAtUtc,
            ImpersonationStartReason = Truncate(model.ImpersonationStartReason, 64),
            ImpersonationCorrelationId = Truncate(model.ImpersonationCorrelationId, 128),
            IsAuthenticated = model.IsAuthenticated,
            RemoteIpAddress = Truncate(model.RemoteIpAddress, 128),
            UserAgent = Truncate(model.UserAgent, 1024),
            ProviderName = Truncate(model.ProviderName, 128),
            EndpointName = Truncate(model.EndpointName, 256),
            RequestHeadersJson = model.RequestHeadersJson,
            ResponseHeadersJson = model.ResponseHeadersJson,
            RequestBody = model.RequestBody,
            ResponseBody = model.ResponseBody,
            RequestBodyTruncated = model.RequestBodyTruncated,
            ResponseBodyTruncated = model.ResponseBodyTruncated,
            RequestHeadersRedacted = model.RequestHeadersRedacted,
            ResponseHeadersRedacted = model.ResponseHeadersRedacted,
            RequestBodyRedacted = model.RequestBodyRedacted,
            ResponseBodyRedacted = model.ResponseBodyRedacted,
            ExceptionType = Truncate(model.ExceptionType, 512),
            ExceptionMessage = Truncate(model.ExceptionMessage, 2048),
            ExceptionStackTrace = model.ExceptionStackTrace,
            CreatedAtUtc = model.CreatedAtUtc
        };

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value[..maxLength];
    }
}
