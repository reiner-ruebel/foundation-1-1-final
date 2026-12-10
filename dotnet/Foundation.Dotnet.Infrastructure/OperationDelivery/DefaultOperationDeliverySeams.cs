using Foundation.Dotnet.Application.OperationDelivery;
using System.Security.Claims;

namespace Foundation.Dotnet.Infrastructure.OperationDelivery;

public sealed class DefaultFoundationOperationDeliveryEvidenceAuthorizer : IFoundationOperationDeliveryEvidenceAuthorizer
{
    public Task<bool> CanReadAsync(
        ClaimsPrincipal principal,
        FoundationOperationDeliveryEvidenceCandidate candidate,
        CancellationToken cancellationToken = default) => Task.FromResult(false);
}

public sealed class DefaultFoundationOperationDeliveryActionResolver : IFoundationOperationDeliveryActionResolver
{
    public Task<string?> ResolveAsync(
        Guid operationId,
        string actionReference,
        CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
}
