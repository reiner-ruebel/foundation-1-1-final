namespace Foundation.Dotnet.Application.Identity;

public static class FoundationTokenPurposes
{
    public const string Interactive = "interactive";
    public const string Client = "client";
}

/// <summary>Explicit resource admission for a host-approved, user-bound client grant.</summary>
public sealed record FoundationClientEndpointMetadata;

public sealed record FoundationClientGrantEligibility(Guid CompanyId);

/// <summary>Host-owned eligibility; the default implementation permits no client grants.</summary>
public interface IFoundationClientGrantPolicy
{
    Task<FoundationClientGrantEligibility?> ResolveAsync(Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>Server-selected flow; native login DTOs cannot opt into this purpose.</summary>
public interface IFoundationClientAuthService
{
    Task<LoginResultDto> LoginClientAsync(LoginRequestDto request, CancellationToken cancellationToken = default);
    Task<LoginResultDto> CompleteClientTwoFactorLoginAsync(CompleteTwoFactorLoginRequestDto request,
        CancellationToken cancellationToken = default);
    Task<TokenResultDto> RefreshClientAsync(RefreshTokenRequestDto request, CancellationToken cancellationToken = default);
    Task LogoutClientAsync(RefreshTokenRequestDto request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Host-selected compatibility path for a reusable client refresh credential.
/// The host's client grant policy must still admit the current user and company.
/// Native and interactive refresh continue to rotate through their own services.
/// </summary>
public interface IFoundationReusableClientRefreshService
{
    Task<TokenResultDto> RefreshReusableClientAsync(RefreshTokenRequestDto request,
        CancellationToken cancellationToken = default);
}
