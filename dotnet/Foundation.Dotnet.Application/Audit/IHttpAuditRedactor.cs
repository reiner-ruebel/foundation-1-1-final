namespace Foundation.Dotnet.Application.Audit;

public interface IHttpAuditRedactor
{
    HeaderRedactionResult RedactHeaders(
        IReadOnlyDictionary<string, IReadOnlyList<string>> headers,
        FoundationAuditOptions options);

    BodyRedactionResult RedactBody(
        string? body,
        string? contentType,
        FoundationAuditOptions options);
}
