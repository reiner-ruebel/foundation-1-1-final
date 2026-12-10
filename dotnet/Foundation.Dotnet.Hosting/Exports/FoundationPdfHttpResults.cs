using System.Text;
using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Infrastructure.Exports;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Foundation.Dotnet.Hosting.Exports;

public static class FoundationPdfHttpResults
{
    /// <summary>
    /// Creates a no-store PDF attachment result and suppresses response-body audit capture.
    /// The consuming endpoint remains responsible for authorization and for setting
    /// <see cref="FoundationAuditContextItems.SuppressRequestBody"/> when its request contains sensitive data.
    /// This helper maps no route and performs no persistence.
    /// </summary>
    public static IResult Attachment(HttpContext httpContext, byte[] pdfBytes, string fileName)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(pdfBytes);

        if (pdfBytes.Length < 5 || !pdfBytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
        {
            throw new ArgumentException("The attachment content must be a valid PDF byte sequence.", nameof(pdfBytes));
        }

        var safeFileName = SanitizeFileName(fileName);
        httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
        return new PdfAttachmentResult(pdfBytes, safeFileName);
    }

    public static string SanitizeFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new ArgumentException("A PDF attachment filename is required.", nameof(fileName));
        }

        var builder = new StringBuilder(Math.Min(fileName.Length, 180));
        foreach (var character in fileName.Trim())
        {
            if (builder.Length >= 180)
            {
                break;
            }

            builder.Append(character switch
            {
                '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' => '_',
                _ when char.IsControl(character) => '_',
                _ => character
            });
        }

        var sanitized = builder.ToString().Trim(' ', '.');
        var lastDot = sanitized.LastIndexOf('.');
        if (lastDot > 0)
        {
            sanitized = sanitized[..lastDot];
        }

        sanitized = sanitized.Trim(' ', '.');
        if (string.IsNullOrWhiteSpace(sanitized))
        {
            sanitized = "document";
        }

        return $"{sanitized}.pdf";
    }

    private sealed class PdfAttachmentResult(byte[] bytes, string fileName) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            var response = httpContext.Response;
            response.StatusCode = StatusCodes.Status200OK;
            response.ContentType = MigraDocPdfDocumentWriter.PdfMimeType;
            response.ContentLength = bytes.Length;
            response.Headers[HeaderNames.CacheControl] = "no-store";
            response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
            response.Headers[HeaderNames.ContentDisposition] = BuildContentDisposition(fileName);
            await response.Body.WriteAsync(bytes, httpContext.RequestAborted);
        }

        private static string BuildContentDisposition(string value)
        {
            var ascii = new string(value.Select(character => character is >= ' ' and <= '~' ? character : '_').ToArray());
            var encoded = Uri.EscapeDataString(value);
            return FormattableString.Invariant($"attachment; filename=\"{ascii}\"; filename*=UTF-8''{encoded}");
        }
    }
}
