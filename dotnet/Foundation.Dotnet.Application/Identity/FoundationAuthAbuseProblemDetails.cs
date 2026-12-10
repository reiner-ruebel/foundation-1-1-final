namespace Foundation.Dotnet.Application.Identity;

/// <summary>
/// Documents the non-enumerating problem returned when an account-scoped authentication cooldown is active.
/// </summary>
public sealed class FoundationAuthAbuseProblemDetails
{
    public string Type { get; init; } = "https://foundation.dotnet/problems/auth-abuse-throttled";

    public string Title { get; init; } = "Too many authentication attempts";

    public int Status { get; init; } = 429;

    public string Detail { get; init; } = "Too many authentication attempts. Try again later.";

    /// <summary>
    /// The same whole-second retry delay advertised by the Retry-After response header.
    /// </summary>
    public required int RetryAfterSeconds { get; init; }
}
