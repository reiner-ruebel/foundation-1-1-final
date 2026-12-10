using Foundation.Dotnet.Application.Identity;

namespace Foundation.Dotnet.Application.Audit;

public interface ICurrentExecutionContext
{
    string? CorrelationId { get; }

    string? TraceId { get; }

    string? RequestId { get; }

    string? UserId { get; }

    string? UserName { get; }

    string? CompanyId { get; }

    string? CompanyName { get; }

    bool IsAuthenticated { get; }

    string? RemoteIpAddress { get; }

    string? UserAgent { get; }

    FoundationImpersonationContextDto? ImpersonationContext => null;
}
