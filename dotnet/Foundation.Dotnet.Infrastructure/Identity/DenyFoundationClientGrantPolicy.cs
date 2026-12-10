using Foundation.Dotnet.Application.Identity;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class DenyFoundationClientGrantPolicy : IFoundationClientGrantPolicy
{
    public Task<FoundationClientGrantEligibility?> ResolveAsync(Guid userId,
        CancellationToken cancellationToken = default) => Task.FromResult<FoundationClientGrantEligibility?>(null);
}
