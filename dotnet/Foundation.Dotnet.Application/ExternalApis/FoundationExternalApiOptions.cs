using System.Text.Json;
using System.Collections.Frozen;

namespace Foundation.Dotnet.Application.ExternalApis;

public sealed class FoundationExternalApiOptions
{
    public const string SectionName = "Foundation:ExternalApis";

    public bool Enabled { get; set; } = true;

    public int DefaultTimeoutSeconds { get; set; } = 100;

    public ExternalApiRetryOptions DefaultRetry { get; set; } = new();

    public ExternalApiAuditOptions DefaultAudit { get; set; } = new()
    {
        ManifestVersion = "foundation-default-v1"
    };

    public List<string> RedactedHeaders { get; set; } =
    [
        "Authorization",
        "Cookie",
        "Set-Cookie",
        "X-Api-Key",
        "Proxy-Authorization"
    ];

    public List<string> RedactedJsonFields { get; set; } =
    [
        "password",
        "apiKey",
        "accessToken",
        "refreshToken",
        "totpSecret",
        "secret",
        "clientSecret",
        "connectionString"
    ];

    public Dictionary<string, ExternalApiProviderOptions> Providers { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ExternalApiProviderOptions
{
    public string BaseUrl { get; set; } = string.Empty;

    public ExternalApiAuthMode AuthMode { get; set; } = ExternalApiAuthMode.None;

    public int? TimeoutSeconds { get; set; }

    public ExternalApiRetryOptions? Retry { get; set; }

    public ExternalApiAuditOptions? Audit { get; set; }

    public Dictionary<string, string> Headers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public ExternalApiAuthOptions Auth { get; set; } = new();

    public Dictionary<string, ExternalApiEndpointOptions> Endpoints { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ExternalApiEndpointOptions
{
    public string Method { get; set; } = "GET";

    public string Path { get; set; } = "/";

    public int? TimeoutSeconds { get; set; }

    public ExternalApiRetryOptions? Retry { get; set; }

    public ExternalApiAuditOptions? Audit { get; set; }

    public Dictionary<string, string> Headers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool CacheEnabled { get; set; }

    public string? CacheRegion { get; set; }

    public string? CacheVersion { get; set; }

    public string? CacheKeyStrategy { get; set; }
}

public sealed class ExternalApiRetryOptions
{
    public const int MaximumAttempts = 8;

    public bool Enabled { get; set; } = true;

    public int MaxAttempts { get; set; } = 3;

    public List<int> DelaySeconds { get; set; } = [1, 3, 10];

    public List<int> RetryStatusCodes { get; set; } = [408, 429, 500, 502, 503, 504];
}

public sealed class ExternalApiAuditOptions
{
    public const int MaximumBodyBytes = 262144;

    public static FrozenSet<string> SafeHeaderNames { get; } = new[]
    {
        "Accept",
        "Content-Type",
        "Content-Length",
        "Date",
        "Retry-After",
        "Cache-Control"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public bool Enabled { get; set; } = true;

    public string ManifestVersion { get; set; } = string.Empty;

    public bool CaptureRequestBody { get; set; } = true;

    public bool CaptureResponseBody { get; set; } = true;

    public int MaxRequestBodyBytes { get; set; } = 262144;

    public int MaxResponseBodyBytes { get; set; } = 262144;

    public List<string> IncludedHeaders { get; set; } =
    [
        "Accept",
        "Content-Type",
        "Content-Length",
        "Date",
        "Retry-After",
        "Cache-Control"
    ];

    public List<string> AllowedRequestJsonPointers { get; set; } = [];

    public List<string> AllowedResponseJsonPointers { get; set; } = [];
}

public sealed class ExternalApiAuthOptions
{
    public string? HeaderName { get; set; }

    public string? QueryParameterName { get; set; }

    public string? ApiKey { get; set; }

    public string? ApiKeySecretName { get; set; }

    public string? Username { get; set; }

    public string? Password { get; set; }

    public string? PasswordSecretName { get; set; }

    public string? AccessToken { get; set; }

    public string? AccessTokenSecretName { get; set; }

    public string? TokenEndpoint { get; set; }

    public string TokenMethod { get; set; } = "POST";

    public JsonElement? TokenPayloadTemplate { get; set; }

    public string? LoginEndpoint { get; set; }

    public string LoginMethod { get; set; } = "POST";

    public JsonElement? LoginPayloadTemplate { get; set; }

    public string? AccessTokenJsonPath { get; set; }

    public string? RefreshTokenJsonPath { get; set; }

    public string? ExpiresInJsonPath { get; set; }

    public string? ExpiresAtJsonPath { get; set; }

    public string? RefreshEndpoint { get; set; }

    public string RefreshMethod { get; set; } = "POST";

    public JsonElement? RefreshPayloadTemplate { get; set; }

    public string? RefreshAccessTokenJsonPath { get; set; }

    public string? RefreshRefreshTokenJsonPath { get; set; }

    public string? RefreshExpiresInJsonPath { get; set; }

    public TotpOptions Totp { get; set; } = new();
}

public sealed class TotpOptions
{
    public string? Secret { get; set; }

    public string? SecretSecretName { get; set; }

    public TotpSecretEncoding SecretEncoding { get; set; } = TotpSecretEncoding.Base32;

    public int Digits { get; set; } = 6;

    public int PeriodSeconds { get; set; } = 30;

    public TotpAlgorithm Algorithm { get; set; } = TotpAlgorithm.SHA512;

    public int TimeStepSkew { get; set; } = 1;
}
