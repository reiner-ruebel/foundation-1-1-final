using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Foundation.Dotnet.Hosting.Identity;

public static class FoundationProductionAuthConfigurationGuard
{
    private const int MinimumSigningKeyLength = 32;

    private static readonly string[] LocalSigningKeyMarkers =
    [
        "local",
        "dev",
        "development",
        "change-before-production",
        "change_me",
        "changeme"
    ];

    public static void Validate(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        if (!IsProduction(configuration))
        {
            return;
        }

        var options = configuration
            .GetSection(FoundationIdentityOptions.SectionName)
            .Get<FoundationIdentityOptions>() ?? new FoundationIdentityOptions();

        if (!options.Enabled)
        {
            return;
        }

        var failures = new List<string>();
        ValidateTwoFactor(options, failures);
        ValidateSigningKey(options, failures);
        ValidatePasswordPolicy(options, failures);
        ValidateAuthAbuseGuard(options, failures);

        if (failures.Count > 0)
        {
            throw new InvalidOperationException(
                "Unsafe Foundation authentication configuration for Production: " +
                string.Join(" ", failures));
        }
    }

    private static void ValidateTwoFactor(
        FoundationIdentityOptions options,
        List<string> failures)
    {
        if (options.TwoFactor.AllowProductionBypass)
        {
            failures.Add("Foundation:Identity:TwoFactor:AllowProductionBypass must be false.");
        }

        if (options.TwoFactor.AllowDevelopmentBypass)
        {
            failures.Add("Foundation:Identity:TwoFactor:AllowDevelopmentBypass must be false.");
        }

        if (options.TwoFactor.BypassForSeedAdmin)
        {
            failures.Add("Foundation:Identity:TwoFactor:BypassForSeedAdmin must be false.");
        }

        if (!string.IsNullOrWhiteSpace(options.TwoFactor.DevelopmentBypassCode))
        {
            failures.Add("Foundation:Identity:TwoFactor:DevelopmentBypassCode must be empty.");
        }

        if (!options.TwoFactor.TotpHashMode.Equals("Sha512", StringComparison.OrdinalIgnoreCase))
        {
            failures.Add("Foundation:Identity:TwoFactor:TotpHashMode must be Sha512.");
        }

        if (options.TwoFactor.TotpStepSeconds != 30)
        {
            failures.Add("Foundation:Identity:TwoFactor:TotpStepSeconds must be 30.");
        }
    }

    private static void ValidateSigningKey(
        FoundationIdentityOptions options,
        List<string> failures)
    {
        var signingKey = FoundationSecretResolver.Resolve(options.Jwt.SigningKey);
        if (string.IsNullOrWhiteSpace(signingKey))
        {
            failures.Add("Foundation:Identity:Jwt:SigningKey must be configured.");
            return;
        }

        if (signingKey.Length < MinimumSigningKeyLength)
        {
            failures.Add($"Foundation:Identity:Jwt:SigningKey must be at least {MinimumSigningKeyLength} characters.");
        }

        if (LocalSigningKeyMarkers.Any(marker => signingKey.Contains(marker, StringComparison.OrdinalIgnoreCase)))
        {
            failures.Add("Foundation:Identity:Jwt:SigningKey must not be a local/development/default value.");
        }
    }

    private static void ValidatePasswordPolicy(
        FoundationIdentityOptions options,
        List<string> failures)
    {
        if (options.Password.EffectiveUserRequiredLength < 12)
        {
            failures.Add("Foundation:Identity:Password:UserRequiredLength must be at least 12.");
        }

        if (options.Password.EffectiveAdminRequiredLength < 15)
        {
            failures.Add("Foundation:Identity:Password:AdminRequiredLength must be at least 15.");
        }

        if (!options.Password.RequireDigit ||
            !options.Password.RequireLowercase ||
            !options.Password.RequireUppercase ||
            !options.Password.RequireNonAlphanumeric)
        {
            failures.Add("Foundation:Identity:Password must require uppercase, lowercase, digit, and special characters.");
        }

        if (!options.Password.DisallowedCharacters.Contains('$', StringComparison.Ordinal))
        {
            failures.Add("Foundation:Identity:Password:DisallowedCharacters must include '$'.");
        }

        if (!options.Password.DisallowedCharacters.Contains('§', StringComparison.Ordinal))
        {
            failures.Add("Foundation:Identity:Password:DisallowedCharacters must include '§'.");
        }
    }

    private static void ValidateAuthAbuseGuard(
        FoundationIdentityOptions options,
        List<string> failures)
    {
        if (!options.AuthAbuseGuard.Enabled)
        {
            failures.Add("Foundation:Identity:AuthAbuseGuard:Enabled must be true.");
        }

        if (options.AuthAbuseGuard.MaxFailedAttemptsPerIpPerWindow <= 0)
        {
            failures.Add("Foundation:Identity:AuthAbuseGuard:MaxFailedAttemptsPerIpPerWindow must be greater than zero.");
        }

        if (options.AuthAbuseGuard.BlockDurationMinutes <= 0)
        {
            failures.Add("Foundation:Identity:AuthAbuseGuard:BlockDurationMinutes must be greater than zero.");
        }

        if (!string.IsNullOrWhiteSpace(options.AuthAbuseGuard.DevelopmentIpOverrideHeader))
        {
            failures.Add("Foundation:Identity:AuthAbuseGuard:DevelopmentIpOverrideHeader must be empty in Production.");
        }
    }

    public static bool IsProduction(IConfiguration configuration)
    {
        var environmentName =
            configuration["ASPNETCORE_ENVIRONMENT"] ??
            configuration["DOTNET_ENVIRONMENT"] ??
            Environments.Production;

        return environmentName.Equals(Environments.Production, StringComparison.OrdinalIgnoreCase);
    }
}
