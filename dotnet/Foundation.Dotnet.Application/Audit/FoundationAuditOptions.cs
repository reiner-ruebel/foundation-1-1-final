namespace Foundation.Dotnet.Application.Audit;

public sealed class FoundationAuditOptions
{
    public const string SectionName = "Foundation:Audit";

    public bool Enabled { get; set; } = true;

    public bool CaptureRequestBody { get; set; } = true;

    public bool CaptureResponseBody { get; set; } = true;

    public bool CaptureRequestHeaders { get; set; } = true;

    public bool CaptureResponseHeaders { get; set; } = true;

    public int MaxRequestBodyBytes { get; set; } = 262144;

    public int MaxResponseBodyBytes { get; set; } = 262144;

    public List<string> ExcludedPaths { get; set; } =
    [
        "/health",
        "/swagger",
        "/openapi"
    ];

    public List<string> IncludedPaths { get; set; } = [];

    public List<string> RedactedHeaders { get; set; } =
    [
        "Authorization",
        "Cookie",
        "Set-Cookie",
        "X-Api-Key",
        "Proxy-Authorization"
    ];

    public List<string> SuppressedHeaders { get; set; } =
    [
        "Content-Security-Policy"
    ];

    public List<string> RedactedJsonFields { get; set; } =
    [
        "password",
        "currentPassword",
        "newPassword",
        "token",
        "resetToken",
        "accessToken",
        "refreshToken",
        "totpSecret",
        "apiKey",
        "secret",
        "authorization",
        "connectionString"
    ];

    public List<string> SuppressedJsonFields { get; set; } = [];

    public bool StoreExceptionStackTrace { get; set; }

    public bool StoreExceptionStackTraceInDevelopment { get; set; } = true;

    public bool SuppressBlockedAuthAttemptBodies { get; set; } = true;

    public bool AllowProductionBodyCapture { get; set; }
}
