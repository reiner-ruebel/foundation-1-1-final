namespace Foundation.Dotnet.Application.Identity;

public enum FoundationAuthAbusePhase
{
    PasswordLogin = 1,
    TwoFactorLogin = 2,
    AccountActivation = 3,
    TwoFactorEnrollment = 4,
    TwoFactorReset = 5
}

public sealed record FoundationAuthAbuseDecision(
    bool IsBlocked,
    DateTime? BlockedUntilUtc,
    int? RetryAfterSeconds);

public interface IFoundationAuthAbuseGuard
{
    FoundationAuthAbuseDecision Check(
        string? remoteIpAddress,
        string? userKey,
        FoundationAuthAbusePhase phase);

    FoundationAuthAbuseDecision RecordFailure(
        string? remoteIpAddress,
        string? userKey,
        FoundationAuthAbusePhase phase,
        bool knownUser);

    void RecordSuccess(
        string? remoteIpAddress,
        string? userKey,
        FoundationAuthAbusePhase phase);
}
