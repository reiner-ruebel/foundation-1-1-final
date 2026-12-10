namespace Foundation.Dotnet.Application.Audit;

public static class FoundationAuditContextItems
{
    public const string SecurityEventName = "Foundation.Audit.SecurityEventName";

    public const string SuppressRequestBody = "Foundation.Audit.SuppressRequestBody";

    public const string SuppressResponseBody = "Foundation.Audit.SuppressResponseBody";

    public const string SuppressQueryString = "Foundation.Audit.SuppressQueryString";
}

/// <summary>
/// Endpoint metadata that suppresses body capture before request binding runs.
/// Use this for routes whose malformed payloads may contain credentials or
/// other secrets that must never enter HTTP audit storage.
/// </summary>
public sealed record FoundationAuditBodySuppressionMetadata(
    bool SuppressRequestBody = true,
    bool SuppressResponseBody = true);

/// <summary>Explicit request-only capture for a sign-in JSON contract.</summary>
public sealed record FoundationSignInAuditMetadata(
    IReadOnlyList<FoundationSignInAuditField> PreservedFields,
    IReadOnlyList<string> MaskedFields);

public sealed record FoundationSignInAuditField(string Name, FoundationSignInAuditFieldKind Kind);

public enum FoundationSignInAuditFieldKind { Text, Boolean, Integer }
