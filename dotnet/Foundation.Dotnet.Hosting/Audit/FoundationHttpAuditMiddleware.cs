using Foundation.Dotnet.Application.Audit;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Diagnostics;
using System.Text;

namespace Foundation.Dotnet.Hosting.Audit;

internal sealed class FoundationHttpAuditMiddleware(
    RequestDelegate next,
    IOptionsMonitor<FoundationAuditOptions> options,
    IHostEnvironment environment,
    ILogger<FoundationHttpAuditMiddleware> logger,
    IHttpAuditRedactor redactor)
{
    private const int SignInMemoryBufferBytes = 16 * 1024;

    public async Task InvokeAsync(
        HttpContext httpContext,
        IHttpAuditWriter writer,
        ICurrentExecutionContext executionContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(executionContext);

        var auditOptions = options.CurrentValue;
        if (!FoundationAuditPathMatcher.ShouldAudit(httpContext.Request.Path.Value, auditOptions))
        {
            await next(httpContext);
            return;
        }

        var startedAtUtc = DateTime.UtcNow;
        var stopwatch = Stopwatch.StartNew();
        // Foundation hubs can keep the HTTP response open and flush frames as they
        // arrive. These routes can also carry transport credentials in the query.
        var foundationHubRequest = httpContext.Request.Path.StartsWithSegments("/hubs/foundation");
        var originalResponseBody = httpContext.Response.Body;
        var responseBuffer = auditOptions.CaptureResponseBody && !foundationHubRequest
            ? new MemoryStream()
            : null;
        CapturedBody? requestBody = null;
        CapturedBody? responseBody = null;
        HeaderRedactionResult? requestHeaders = null;
        HeaderRedactionResult? responseHeaders = null;
        Exception? exception = null;
        var endpoint = httpContext.GetEndpoint();
        var endpointBodySuppression = endpoint?.Metadata.GetMetadata<FoundationAuditBodySuppressionMetadata>();
        var signInAudit = HttpMethods.IsPost(httpContext.Request.Method)
            ? endpoint?.Metadata.GetMetadata<FoundationSignInAuditMetadata>()
            : null;
        var suppressMultipartRequestBody = IsMultipartContent(httpContext.Request.ContentType);
        // Includes malformed/method-mismatched requests which may not carry endpoint metadata.
        var clientAuthenticationPath = httpContext.Request.Path.StartsWithSegments("/api/foundation/auth/client");
        var suppressEndpointRequestBody = signInAudit is null &&
            (endpointBodySuppression?.SuppressRequestBody == true || clientAuthenticationPath || foundationHubRequest);
        var suppressEndpointResponseBody = signInAudit is not null ||
            endpointBodySuppression?.SuppressResponseBody == true || clientAuthenticationPath || foundationHubRequest;
        var signInCaptureLimit = Math.Min(auditOptions.MaxRequestBodyBytes, SignInMemoryBufferBytes);
        // An unbounded body could make EnableBuffering spill credentials to a temp file.
        var canCaptureSignInBody = httpContext.Request.ContentLength is > 0 &&
            httpContext.Request.ContentLength <= signInCaptureLimit &&
            !httpContext.Request.Headers.ContainsKey("Content-Encoding");

        if (auditOptions.CaptureRequestHeaders)
        {
            requestHeaders = redactor.RedactHeaders(ToHeaderDictionary(httpContext.Request.Headers), auditOptions);
        }

        if (auditOptions.CaptureRequestBody &&
            !suppressMultipartRequestBody &&
            !suppressEndpointRequestBody && (signInAudit is null || canCaptureSignInBody))
        {
            requestBody = await CaptureRequestBodyAsync(
                httpContext,
                signInAudit is null ? auditOptions.MaxRequestBodyBytes : signInCaptureLimit,
                strictUtf8: signInAudit is not null,
                httpContext.RequestAborted);
        }

        if (responseBuffer is not null)
        {
            httpContext.Response.Body = responseBuffer;
            httpContext.Features.Set(new FoundationDownloadAudit.Capture(responseBuffer, originalResponseBody, auditOptions.MaxResponseBodyBytes));
        }

        try
        {
            await next(httpContext);
        }
        catch (Exception caught)
        {
            exception = caught;
            throw;
        }
        finally
        {
            stopwatch.Stop();

            if (responseBuffer is not null)
            {
                responseBody = CaptureBufferedBody(responseBuffer, auditOptions.MaxResponseBodyBytes);
                httpContext.Response.Body = originalResponseBody;

                var streamed = httpContext.Features.Get<FoundationDownloadAudit.Capture>()?.Streaming == true;
                httpContext.Features.Set<FoundationDownloadAudit.Capture>(null);
                if (exception is null && !streamed)
                {
                    responseBuffer.Position = 0;
                    await responseBuffer.CopyToAsync(originalResponseBody);
                }
            }

            if (auditOptions.CaptureResponseHeaders)
            {
                responseHeaders = redactor.RedactHeaders(ToHeaderDictionary(httpContext.Response.Headers), auditOptions);
            }

            var completedAtUtc = DateTime.UtcNow;
            var suppressQueryString = signInAudit is not null || clientAuthenticationPath || foundationHubRequest ||
                ShouldSuppressBody(httpContext, FoundationAuditContextItems.SuppressQueryString);
            var statusCode = exception is null
                ? httpContext.Response.StatusCode
                : ResolveExceptionStatusCode(httpContext.Response.StatusCode);
            var suppressBlockedAuthBodies = ShouldSuppressBlockedAuthBodies(httpContext, statusCode, auditOptions);
            var suppressRequestBody = suppressMultipartRequestBody ||
                suppressEndpointRequestBody ||
                suppressBlockedAuthBodies ||
                (signInAudit is not null && requestBody?.Truncated == true) ||
                ShouldSuppressBody(httpContext, FoundationAuditContextItems.SuppressRequestBody);
            var suppressResponseBody = suppressEndpointResponseBody ||
                suppressBlockedAuthBodies ||
                ShouldSuppressBody(httpContext, FoundationAuditContextItems.SuppressResponseBody);
            var redactedRequestBody = suppressRequestBody
                ? new BodyRedactionResult("[suppressed]", true)
                : signInAudit is not null
                    ? FoundationSignInAuditRedactor.Redact(requestBody?.Body, httpContext.Request.ContentType, signInAudit)
                    : redactor.RedactBody(requestBody?.Body, httpContext.Request.ContentType, auditOptions);
            var redactedResponseBody = suppressResponseBody
                ? new BodyRedactionResult("[suppressed]", true)
                : redactor.RedactBody(
                    responseBody?.Body,
                    httpContext.Response.ContentType,
                    auditOptions);
            var securityEventName = ResolveSecurityEventName(httpContext);
            var impersonation = executionContext.ImpersonationContext;

            var model = new HttpAuditLogWriteModel
            {
                Id = Guid.NewGuid(),
                Direction = HttpAuditDirection.Inbound,
                ApplicationName = environment.ApplicationName,
                EnvironmentName = environment.EnvironmentName,
                CorrelationId = executionContext.CorrelationId,
                TraceId = executionContext.TraceId,
                RequestId = executionContext.RequestId,
                StartedAtUtc = startedAtUtc,
                CompletedAtUtc = completedAtUtc,
                DurationMs = stopwatch.ElapsedMilliseconds,
                HttpMethod = httpContext.Request.Method,
                Scheme = httpContext.Request.Scheme,
                Host = httpContext.Request.Host.Value,
                Path = httpContext.Request.Path.Value,
                QueryString = suppressQueryString ? null : httpContext.Request.QueryString.Value,
                RoutePattern = ResolveRoutePattern(httpContext),
                TargetUrl = BuildTargetUrl(httpContext, suppressQueryString),
                StatusCode = statusCode,
                Succeeded = exception is null && statusCode is >= StatusCodes.Status200OK and < StatusCodes.Status400BadRequest,
                UserId = executionContext.UserId,
                UserName = executionContext.UserName,
                CompanyId = executionContext.CompanyId,
                CompanyName = executionContext.CompanyName,
                OriginalActorUserId = impersonation?.OriginalActorUserId.ToString("D"),
                EffectiveSubjectUserId = impersonation?.EffectiveSubjectUserId.ToString("D"),
                ImpersonationSessionId = impersonation?.ImpersonationSessionId,
                ImpersonationStartedAtUtc = impersonation?.StartedAtUtc,
                ImpersonationAbsoluteExpiresAtUtc = impersonation?.AbsoluteExpiresAtUtc,
                ImpersonationStartReason = impersonation?.StartReason,
                ImpersonationCorrelationId = impersonation?.CorrelationId,
                IsAuthenticated = executionContext.IsAuthenticated,
                RemoteIpAddress = executionContext.RemoteIpAddress,
                UserAgent = executionContext.UserAgent,
                ProviderName = securityEventName is null ? null : "FoundationSecurity",
                EndpointName = ResolveEndpointName(httpContext),
                RequestHeadersJson = requestHeaders?.Json,
                ResponseHeadersJson = responseHeaders?.Json,
                RequestBody = redactedRequestBody.Body,
                ResponseBody = redactedResponseBody.Body,
                RequestBodyTruncated = !suppressRequestBody && requestBody?.Truncated == true,
                ResponseBodyTruncated = !suppressResponseBody && responseBody?.Truncated == true,
                RequestHeadersRedacted = requestHeaders?.Changed == true,
                ResponseHeadersRedacted = responseHeaders?.Changed == true,
                RequestBodyRedacted = redactedRequestBody.Changed,
                ResponseBodyRedacted = redactedResponseBody.Changed,
                ExceptionType = exception?.GetType().FullName ?? (securityEventName is null ? null : "SecurityEvent"),
                ExceptionMessage = signInAudit is not null ? securityEventName : exception?.Message ?? securityEventName,
                ExceptionStackTrace = signInAudit is null && ShouldStoreStackTrace(auditOptions)
                    ? exception?.ToString()
                    : null,
                CreatedAtUtc = completedAtUtc
            };

            try
            {
                await writer.WriteAsync(model, CancellationToken.None);
            }
            catch (Exception auditException)
            {
                logger.LogError(
                    auditException,
                    "Failed to write Foundation HTTP audit log for {Method} {Path}.",
                    httpContext.Request.Method,
                    httpContext.Request.Path);
            }

            responseBuffer?.Dispose();
        }
    }

    private bool ShouldStoreStackTrace(FoundationAuditOptions auditOptions) =>
        auditOptions.StoreExceptionStackTrace ||
        (auditOptions.StoreExceptionStackTraceInDevelopment &&
         (environment.IsDevelopment() || environment.IsStaging()));

    private static bool ShouldSuppressBlockedAuthBodies(
        HttpContext httpContext,
        int statusCode,
        FoundationAuditOptions auditOptions) =>
        auditOptions.SuppressBlockedAuthAttemptBodies &&
        statusCode == StatusCodes.Status429TooManyRequests &&
        httpContext.Request.Path.Value?.StartsWith("/api/foundation/auth/", StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsMultipartContent(string? contentType) =>
        contentType?.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) == true;

    private static bool ShouldSuppressBody(
        HttpContext httpContext,
        string contextItemName) =>
        httpContext.Items.TryGetValue(contextItemName, out var value) &&
        value is true;

    private static int ResolveExceptionStatusCode(int currentStatusCode) =>
        currentStatusCode >= StatusCodes.Status400BadRequest
            ? currentStatusCode
            : StatusCodes.Status500InternalServerError;

    private static string BuildTargetUrl(HttpContext httpContext, bool suppressQueryString) =>
        $"{httpContext.Request.Scheme}://{httpContext.Request.Host}{httpContext.Request.PathBase}{httpContext.Request.Path}" +
        (suppressQueryString ? string.Empty : httpContext.Request.QueryString.Value);

    private static string? ResolveRoutePattern(HttpContext httpContext) =>
        (httpContext.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;

    private static string? ResolveEndpointName(HttpContext httpContext) =>
        httpContext.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName;

    private static string? ResolveSecurityEventName(HttpContext httpContext) =>
        httpContext.Items.TryGetValue(FoundationAuditContextItems.SecurityEventName, out var value) &&
        value is string name &&
        !string.IsNullOrWhiteSpace(name)
            ? name
            : null;

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> ToHeaderDictionary(
        IHeaderDictionary headers) =>
        headers.ToDictionary(
            header => header.Key,
            header => (IReadOnlyList<string>)header.Value
                .Where(value => value is not null)
                .Select(value => value!)
                .ToArray(),
            StringComparer.OrdinalIgnoreCase);

    private static async Task<CapturedBody> CaptureRequestBodyAsync(
        HttpContext httpContext,
        int maxBytes,
        bool strictUtf8,
        CancellationToken cancellationToken)
    {
        if (strictUtf8)
            httpContext.Request.EnableBuffering(bufferThreshold: SignInMemoryBufferBytes);
        else
            httpContext.Request.EnableBuffering();

        var captured = await CaptureStreamPrefixAsync(
            httpContext.Request.Body,
            maxBytes,
            strictUtf8,
            cancellationToken);

        httpContext.Request.Body.Position = 0;

        return captured;
    }

    private static CapturedBody CaptureBufferedBody(
        MemoryStream stream,
        int maxBytes)
    {
        var bytes = stream.ToArray();
        var truncated = bytes.Length > maxBytes;
        var length = Math.Min(bytes.Length, maxBytes);

        return new CapturedBody(Encoding.UTF8.GetString(bytes, 0, length), truncated);
    }

    private static async Task<CapturedBody> CaptureStreamPrefixAsync(
        Stream stream,
        int maxBytes,
        bool strictUtf8,
        CancellationToken cancellationToken)
    {
        var limit = maxBytes + 1;
        var remaining = limit;
        var buffer = new byte[Math.Min(81920, limit)];

        await using var output = new MemoryStream();
        while (remaining > 0)
        {
            var read = await stream.ReadAsync(
                buffer.AsMemory(0, Math.Min(buffer.Length, remaining)),
                cancellationToken);
            if (read == 0)
            {
                break;
            }

            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            remaining -= read;
        }

        var bytes = output.ToArray();
        var truncated = bytes.Length > maxBytes;
        var length = Math.Min(bytes.Length, maxBytes);

        if (strictUtf8 && truncated)
            return new CapturedBody(null, true);

        try
        {
            var encoding = strictUtf8 ? new UTF8Encoding(false, true) : Encoding.UTF8;
            return new CapturedBody(encoding.GetString(bytes, 0, length), truncated);
        }
        catch (DecoderFallbackException)
        {
            return new CapturedBody(null, truncated);
        }
    }

    private sealed record CapturedBody(string? Body, bool Truncated);
}
