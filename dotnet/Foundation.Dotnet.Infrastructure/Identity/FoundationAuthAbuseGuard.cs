using Foundation.Dotnet.Application.Identity;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class InMemoryFoundationAuthAbuseGuard(
    IOptions<FoundationIdentityOptions> options) : IFoundationAuthAbuseGuard
{
    private readonly ConcurrentDictionary<string, CounterState> counters = new(StringComparer.OrdinalIgnoreCase);

    public FoundationAuthAbuseDecision Check(
        string? remoteIpAddress,
        string? userKey,
        FoundationAuthAbusePhase phase)
    {
        var guardOptions = options.Value.AuthAbuseGuard;
        if (!guardOptions.Enabled || (IsTwoFactorPhase(phase) && !guardOptions.ApplyToTwoFactor))
        {
            return NotBlocked();
        }

        var now = DateTime.UtcNow;
        var policy = ResolvePolicy(guardOptions, phase);
        foreach (var key in BuildKeys(remoteIpAddress, userKey, phase, includeUser: true, policy.EnforceIpLimit))
        {
            if (counters.TryGetValue(key, out var state) && state.BlockedUntilUtc > now)
            {
                return Blocked(state.BlockedUntilUtc.Value, now);
            }
        }

        return NotBlocked();
    }

    public FoundationAuthAbuseDecision RecordFailure(
        string? remoteIpAddress,
        string? userKey,
        FoundationAuthAbusePhase phase,
        bool knownUser)
    {
        var guardOptions = options.Value.AuthAbuseGuard;
        if (!guardOptions.Enabled ||
            (IsTwoFactorPhase(phase) && !guardOptions.ApplyToTwoFactor) ||
            (knownUser && !guardOptions.ApplyToKnownUsers) ||
            (!knownUser && !guardOptions.ApplyToUnknownUsers))
        {
            return NotBlocked();
        }

        var now = DateTime.UtcNow;
        var policy = ResolvePolicy(guardOptions, phase);
        var window = TimeSpan.FromSeconds(policy.LoginWindowSeconds);
        var blockDuration = TimeSpan.FromMinutes(policy.BlockDurationMinutes);

        FoundationAuthAbuseDecision decision = NotBlocked();
        foreach (var key in BuildKeys(remoteIpAddress, userKey, phase, includeUser: true, policy.EnforceIpLimit))
        {
            var limit = key.StartsWith("ip:", StringComparison.OrdinalIgnoreCase)
                ? policy.MaxFailedAttemptsPerIpPerWindow
                : policy.MaxFailedAttemptsPerUserPerWindow;

            var state = counters.AddOrUpdate(
                key,
                _ => CounterState.Create(now, window),
                (_, existing) => existing.ResetIfExpired(now, window));

            var updated = state.Increment(now, limit, blockDuration);
            counters[key] = updated;
            if (updated.BlockedUntilUtc > now)
            {
                decision = Blocked(updated.BlockedUntilUtc.Value, now);
            }
        }

        return decision;
    }

    public void RecordSuccess(
        string? remoteIpAddress,
        string? userKey,
        FoundationAuthAbusePhase phase)
    {
        if (!options.Value.AuthAbuseGuard.Enabled)
        {
            return;
        }

        var policy = ResolvePolicy(options.Value.AuthAbuseGuard, phase);
        foreach (var key in BuildKeys(remoteIpAddress, userKey, phase, includeUser: true, policy.EnforceIpLimit))
        {
            counters.TryRemove(key, out _);
        }
    }

    private static ResolvedPolicy ResolvePolicy(
        FoundationIdentityAuthAbuseGuardOptions guardOptions,
        FoundationAuthAbusePhase phase)
    {
        var overrideOptions = phase switch
        {
            FoundationAuthAbusePhase.PasswordLogin => guardOptions.PasswordLogin,
            FoundationAuthAbusePhase.TwoFactorLogin => guardOptions.TwoFactorLogin,
            FoundationAuthAbusePhase.TwoFactorEnrollment => guardOptions.TwoFactorEnrollment,
            FoundationAuthAbusePhase.TwoFactorReset => guardOptions.TwoFactorReset,
            FoundationAuthAbusePhase.AccountActivation => guardOptions.AccountActivation,
            _ => throw new ArgumentOutOfRangeException(nameof(phase), phase, "Unsupported authentication abuse phase.")
        };

        return new ResolvedPolicy(
            overrideOptions.EnforceIpLimit ?? true,
            Math.Max(1, overrideOptions.LoginWindowSeconds ?? guardOptions.LoginWindowSeconds),
            Math.Max(1, overrideOptions.MaxFailedAttemptsPerIpPerWindow ?? guardOptions.MaxFailedAttemptsPerIpPerWindow),
            Math.Max(1, overrideOptions.MaxFailedAttemptsPerUserPerWindow ?? guardOptions.MaxFailedAttemptsPerUserPerWindow),
            Math.Max(1, overrideOptions.BlockDurationMinutes ?? guardOptions.BlockDurationMinutes));
    }

    private static bool IsTwoFactorPhase(FoundationAuthAbusePhase phase) =>
        phase is FoundationAuthAbusePhase.TwoFactorLogin
            or FoundationAuthAbusePhase.TwoFactorEnrollment
            or FoundationAuthAbusePhase.TwoFactorReset;

    private static IEnumerable<string> BuildKeys(
        string? remoteIpAddress,
        string? userKey,
        FoundationAuthAbusePhase phase,
        bool includeUser,
        bool includeIp)
    {
        if (includeIp)
        {
            var normalizedIp = string.IsNullOrWhiteSpace(remoteIpAddress) ? "unknown" : remoteIpAddress.Trim();
            yield return $"ip:{phase}:{normalizedIp}";
        }

        if (includeUser && !string.IsNullOrWhiteSpace(userKey))
        {
            yield return $"user:{phase}:{userKey.Trim().ToUpperInvariant()}";
        }
    }

    private static FoundationAuthAbuseDecision NotBlocked() => new(false, null, null);

    private static FoundationAuthAbuseDecision Blocked(DateTime blockedUntilUtc, DateTime now)
    {
        var retryAfter = Math.Max(1, (int)Math.Ceiling((blockedUntilUtc - now).TotalSeconds));
        return new FoundationAuthAbuseDecision(true, blockedUntilUtc, retryAfter);
    }

    private sealed record ResolvedPolicy(
        bool EnforceIpLimit,
        int LoginWindowSeconds,
        int MaxFailedAttemptsPerIpPerWindow,
        int MaxFailedAttemptsPerUserPerWindow,
        int BlockDurationMinutes);

    private sealed record CounterState(
        DateTime WindowStartedAtUtc,
        DateTime WindowExpiresAtUtc,
        int Count,
        DateTime? BlockedUntilUtc)
    {
        public static CounterState Create(DateTime now, TimeSpan window) =>
            new(now, now.Add(window), 0, null);

        public CounterState ResetIfExpired(DateTime now, TimeSpan window) =>
            WindowExpiresAtUtc <= now && (BlockedUntilUtc is null || BlockedUntilUtc <= now)
                ? Create(now, window)
                : this;

        public CounterState Increment(DateTime now, int limit, TimeSpan blockDuration)
        {
            if (BlockedUntilUtc > now)
            {
                return this;
            }

            var nextCount = Count + 1;
            return nextCount >= limit
                ? this with { Count = nextCount, BlockedUntilUtc = now.Add(blockDuration) }
                : this with { Count = nextCount };
        }
    }
}
