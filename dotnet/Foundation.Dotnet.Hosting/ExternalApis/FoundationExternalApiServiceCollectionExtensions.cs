using Foundation.Dotnet.Application.ExternalApis;
using Foundation.Dotnet.Application.OperatorNotifications;
using Foundation.Dotnet.Infrastructure.ExternalApis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Foundation.Dotnet.Hosting.ExternalApis;

public static class FoundationExternalApiServiceCollectionExtensions
{
    public static IServiceCollection AddFoundationExternalApis(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<FoundationExternalApiOptions>()
            .BindConfiguration(FoundationExternalApiOptions.SectionName)
            .Validate(options => options.DefaultTimeoutSeconds > 0, "Foundation:ExternalApis:DefaultTimeoutSeconds must be greater than zero.")
            // The configuration binder can omit a dictionary item when an enum conversion fails.
            .Validate(options => configuration.GetSection($"{FoundationExternalApiOptions.SectionName}:Providers")
                .GetChildren().All(section => options.Providers.ContainsKey(section.Key)),
                "A configured external API provider could not be bound. Check the provider settings and TOTP algorithm.")
            .Validate(options => options.Providers.Values.All(provider => provider.Auth.Totp.Algorithm == TotpAlgorithm.SHA512),
                "External provider TOTP requires SHA-512.")
            .Validate(HasValidRetryAttempts, $"Every enabled Foundation external API retry maximum must be between 1 and {ExternalApiRetryOptions.MaximumAttempts}.")
            .Validate(HasValidAuditManifests, $"Every enabled Foundation external API audit manifest must be versioned, use valid JSON pointers, and bound each body between 1 and {ExternalApiAuditOptions.MaximumBodyBytes} bytes.")
            .ValidateOnStart();

        services.AddHttpClient("FoundationExternalApis");
        services.AddSingleton<ITotpGenerator, TotpGenerator>();
        services.AddSingleton<IExternalApiAuditRedactor, ExternalApiAuditRedactor>();
        services.AddSingleton<IExternalApiAuditAttemptPreparer, ExternalApiAuditAttemptPreparer>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddFoundationExternalApiAuditEvidenceDebt();
        services.TryAddScoped<ExternalApiAuditEvidenceDebtProcessor>();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IFoundationOperatorEventManifestProvider, FoundationExternalApiAuditOperatorEventManifestProvider>());
        services.AddScoped<IExternalApiClient, ConfiguredExternalApiClient>();
        services.AddHostedService<ExternalApiAuditEvidenceDebtWorker>();

        return services;
    }

    private static bool HasValidRetryAttempts(FoundationExternalApiOptions options)
    {
        static bool Valid(ExternalApiRetryOptions retry) =>
            !retry.Enabled || retry.MaxAttempts is >= 1 and <= ExternalApiRetryOptions.MaximumAttempts;

        if (!Valid(options.DefaultRetry))
        {
            return false;
        }

        return options.Providers.Values.All(provider =>
            (provider.Retry is null || Valid(provider.Retry)) &&
            provider.Endpoints.Values.All(endpoint => endpoint.Retry is null || Valid(endpoint.Retry)));
    }

    private static bool HasValidAuditManifests(FoundationExternalApiOptions options)
    {
        static bool Valid(ExternalApiAuditOptions audit)
        {
            if (!audit.Enabled)
            {
                return true;
            }

            return !string.IsNullOrWhiteSpace(audit.ManifestVersion) &&
                audit.ManifestVersion.Length <= 64 &&
                audit.MaxRequestBodyBytes is >= 1 and <= ExternalApiAuditOptions.MaximumBodyBytes &&
                audit.MaxResponseBodyBytes is >= 1 and <= ExternalApiAuditOptions.MaximumBodyBytes &&
                audit.IncludedHeaders.All(header =>
                    IsSafeName(header) && ExternalApiAuditOptions.SafeHeaderNames.Contains(header)) &&
                audit.AllowedRequestJsonPointers.All(IsJsonPointer) &&
                audit.AllowedResponseJsonPointers.All(IsJsonPointer);
        }

        return Valid(options.DefaultAudit) && options.Providers.Values.All(provider =>
            (provider.Audit is null || Valid(provider.Audit)) &&
            provider.Endpoints.Values.All(endpoint => endpoint.Audit is null || Valid(endpoint.Audit)));
    }

    private static bool IsSafeName(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 128 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool IsJsonPointer(string value)
    {
        if (string.IsNullOrEmpty(value) || value[0] != '/' ||
            (value.Length > 1 && value.EndsWith("/", StringComparison.Ordinal)) ||
            value.Contains("//", StringComparison.Ordinal))
        {
            return false;
        }

        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != '~')
            {
                continue;
            }

            if (++index >= value.Length || value[index] is not ('0' or '1'))
            {
                return false;
            }
        }

        return true;
    }
}
