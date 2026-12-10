using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.ExternalApis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

public sealed class ConfiguredExternalApiClient(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<FoundationExternalApiOptions> options,
    IConfiguration configuration,
    ITotpGenerator totpGenerator,
    IServiceProvider serviceProvider,
    ILogger<ConfiguredExternalApiClient> logger) : IExternalApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly ConcurrentDictionary<string, TokenState> TokenCache = new(StringComparer.OrdinalIgnoreCase);

    public async Task<ExternalApiResponse<TResponse>> SendAsync<TRequest, TResponse>(
        string providerName,
        string endpointName,
        TRequest? request,
        ExternalApiRequestOptions? requestOptions = null,
        CancellationToken cancellationToken = default)
    {
        var body = request is null ? null : JsonSerializer.Serialize(request, JsonOptions);
        var raw = await SendRawAsync(providerName, endpointName, body, requestOptions, cancellationToken);
        var typed = DeserializeBody<TResponse>(raw.RawBody);

        return new ExternalApiResponse<TResponse>
        {
            IsSuccessStatusCode = raw.IsSuccessStatusCode,
            StatusCode = raw.StatusCode,
            Body = typed,
            RawBody = raw.RawBody,
            Headers = raw.Headers,
            Duration = raw.Duration,
            ProviderName = raw.ProviderName,
            EndpointName = raw.EndpointName,
            TargetUrl = raw.TargetUrl,
            Attempts = raw.Attempts
        };
    }

    public async Task<ExternalApiResponse<string>> SendRawAsync(
        string providerName,
        string endpointName,
        string? body = null,
        ExternalApiRequestOptions? requestOptions = null,
        CancellationToken cancellationToken = default)
    {
        var currentOptions = options.CurrentValue;
        if (!currentOptions.Enabled)
        {
            throw new InvalidOperationException("Foundation external APIs are disabled.");
        }

        var provider = ResolveProvider(currentOptions, providerName);
        var endpoint = ResolveEndpoint(provider, providerName, endpointName);
        var targetUrl = BuildTargetUrl(provider, endpoint, requestOptions);
        var method = new HttpMethod(endpoint.Method);
        var retry = endpoint.Retry ?? provider.Retry ?? currentOptions.DefaultRetry;
        var timeout = ResolveTimeout(currentOptions, provider, endpoint, requestOptions);
        var audit = endpoint.Audit ?? provider.Audit ?? currentOptions.DefaultAudit;
        var auditContext = ResolveAuditContext(requestOptions?.AuditContext, retry);
        var stopwatch = Stopwatch.StartNew();
        HttpResponseMessage? response = null;
        string? rawBody = null;
        Exception? exception = null;
        IReadOnlyList<ExternalApiAttempt> attempts = [];

        try
        {
            var execution = await ExecuteWithRetryAsync(
                retry,
                timeout,
                () => CreateRequestAsync(providerName, provider, endpoint, targetUrl, method, body, requestOptions, cancellationToken),
                providerName,
                endpointName,
                body,
                audit,
                currentOptions,
                auditContext,
                cancellationToken);
            response = execution.Response;
            attempts = execution.Attempts;
            rawBody = await response.Content.ReadAsStringAsync(cancellationToken);

            return new ExternalApiResponse<string>
            {
                IsSuccessStatusCode = response.IsSuccessStatusCode,
                StatusCode = (int)response.StatusCode,
                Body = rawBody,
                RawBody = rawBody,
                Headers = ReadHeaders(response),
                Duration = stopwatch.Elapsed,
                ProviderName = providerName,
                EndpointName = endpointName,
                TargetUrl = targetUrl.ToString(),
                Attempts = attempts
            };
        }
        catch (Exception caught)
        {
            exception = caught;
            throw;
        }
        finally
        {
            stopwatch.Stop();
            await TryWriteAuditAsync(
                providerName,
                endpointName,
                targetUrl,
                method,
                body,
                response,
                rawBody,
                exception,
                stopwatch.Elapsed,
                audit,
                currentOptions,
                cancellationToken);
        }
    }

    private async Task<ExternalApiExecutionResult> ExecuteWithRetryAsync(
        ExternalApiRetryOptions retry,
        TimeSpan timeout,
        Func<Task<HttpRequestMessage>> requestFactory,
        string providerName,
        string endpointName,
        string? requestBody,
        ExternalApiAuditOptions audit,
        FoundationExternalApiOptions externalOptions,
        ExternalApiAuditContext auditContext,
        CancellationToken cancellationToken)
    {
        var maxAttempts = retry.Enabled ? retry.MaxAttempts : 1;
        if (maxAttempts is < 1 or > ExternalApiRetryOptions.MaximumAttempts)
        {
            throw new InvalidOperationException(
                $"External API retry maximum must be between 1 and {ExternalApiRetryOptions.MaximumAttempts}.");
        }

        var attempts = new List<ExternalApiAttempt>(maxAttempts);
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            HttpRequestMessage request;
            try
            {
                request = await requestFactory();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw new ExternalApiRequestCanceledException(
                    "The external API request was cancelled before the endpoint request was sent.",
                    cancellationToken,
                    Array.AsReadOnly(attempts.ToArray()));
            }
            catch (Exception)
            {
                throw new ExternalApiRequestException(
                    "The external API request could not be prepared.",
                    Array.AsReadOnly(attempts.ToArray()));
            }

            using (request)
            {
                HttpClient client;
                try
                {
                    client = httpClientFactory.CreateClient("FoundationExternalApis");
                }
                catch (Exception)
                {
                    throw new ExternalApiRequestException(
                        "The external API request client could not be prepared.",
                        Array.AsReadOnly(attempts.ToArray()));
                }

                var startedUtc = DateTime.UtcNow;
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(timeout);
                try
                {
                    var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token);
                    var completedUtc = DateTime.UtcNow;
                    var physicalAttempt = new ExternalApiAttempt(
                        attempt,
                        startedUtc,
                        completedUtc,
                        response.IsSuccessStatusCode ? ExternalApiAttemptOutcome.Succeeded : ExternalApiAttemptOutcome.Failed,
                        (int)response.StatusCode,
                        response.IsSuccessStatusCode ? null : "HttpNonSuccess");
                    attempts.Add(physicalAttempt);
                    var responseEvidence = await TryReadResponseBodyAsync(response);
                    await TryWriteAttemptAuditAsync(
                        providerName,
                        endpointName,
                        request,
                        requestBody,
                        response,
                        responseEvidence.Body,
                        responseEvidence.Available,
                        physicalAttempt,
                        audit,
                        externalOptions,
                        auditContext);
                    if (attempt >= maxAttempts || !retry.RetryStatusCodes.Contains((int)response.StatusCode))
                    {
                        return new ExternalApiExecutionResult(response, Array.AsReadOnly(attempts.ToArray()));
                    }

                    response.Dispose();
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    var physicalAttempt = new ExternalApiAttempt(
                        attempt,
                        startedUtc,
                        DateTime.UtcNow,
                        ExternalApiAttemptOutcome.Cancelled,
                        null,
                        "Cancelled");
                    attempts.Add(physicalAttempt);
                    await TryWriteAttemptAuditAsync(
                        providerName,
                        endpointName,
                        request,
                        requestBody,
                        response: null,
                        responseBody: null,
                        responseBodyAvailable: false,
                        physicalAttempt,
                        audit,
                        externalOptions,
                        auditContext);
                    throw new ExternalApiRequestCanceledException(
                        "The external API request was cancelled.",
                        cancellationToken,
                        Array.AsReadOnly(attempts.ToArray()));
                }
                catch (Exception exception)
                {
                    var physicalAttempt = new ExternalApiAttempt(
                        attempt,
                        startedUtc,
                        DateTime.UtcNow,
                        ExternalApiAttemptOutcome.Failed,
                        null,
                        SafeErrorCode(exception));
                    attempts.Add(physicalAttempt);
                    await TryWriteAttemptAuditAsync(
                        providerName,
                        endpointName,
                        request,
                        requestBody,
                        response: null,
                        responseBody: null,
                        responseBodyAvailable: false,
                        physicalAttempt,
                        audit,
                        externalOptions,
                        auditContext);

                    if (attempt >= maxAttempts || !retry.Enabled)
                    {
                        throw new ExternalApiRequestException(
                            "The external API request failed.",
                            Array.AsReadOnly(attempts.ToArray()));
                    }
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(ResolveDelay(retry, attempt)), cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw new ExternalApiRequestCanceledException(
                    "The external API request was cancelled during retry backoff.",
                    cancellationToken,
                    Array.AsReadOnly(attempts.ToArray()));
            }
        }

        throw new InvalidOperationException("External API retry execution reached an unexpected state.");
    }

    private static string SafeErrorCode(Exception exception)
    {
        var name = exception is OperationCanceledException ? "Timeout" : exception.GetType().Name;
        return name.Length <= 128 ? name : name[..128];
    }

    private static ExternalApiAuditContext ResolveAuditContext(
        ExternalApiAuditContext? requested,
        ExternalApiRetryOptions retry)
    {
        var context = requested ?? new ExternalApiAuditContext(Guid.NewGuid());
        var maximumCallAttempts = retry.Enabled ? retry.MaxAttempts : 1;
        var correlationId = string.IsNullOrWhiteSpace(context.BusinessCorrelationId)
            ? null
            : context.BusinessCorrelationId.Trim();
        if (context.LogicalCallId == Guid.Empty ||
            context.AttemptOrdinalOffset < 0 ||
            context.AttemptOrdinalOffset > ExternalApiAuditAttemptWriteModel.MaximumAttemptOrdinal - maximumCallAttempts ||
            correlationId?.Length > 128)
        {
            throw new ArgumentException("The external API audit context is invalid.", nameof(requested));
        }

        return context with { BusinessCorrelationId = correlationId };
    }

    private async Task TryWriteAttemptAuditAsync(
        string providerName,
        string endpointName,
        HttpRequestMessage request,
        string? requestBody,
        HttpResponseMessage? response,
        string? responseBody,
        bool responseBodyAvailable,
        ExternalApiAttempt physicalAttempt,
        ExternalApiAuditOptions audit,
        FoundationExternalApiOptions externalOptions,
        ExternalApiAuditContext auditContext)
    {
        if (!audit.Enabled)
        {
            return;
        }

        ExternalApiAuditPreparedAttempt prepared;
        try
        {
            using var scope = serviceProvider.CreateScope();
            var preparer = scope.ServiceProvider.GetService<IExternalApiAuditAttemptPreparer>();
            if (preparer is null)
            {
                logger.LogWarning(
                    "Foundation outbound attempt audit preparation is unavailable for {ProviderName}/{EndpointName}.",
                    providerName,
                    endpointName);
                return;
            }

            var executionContext = scope.ServiceProvider.GetService<ICurrentExecutionContext>();
            var impersonation = executionContext?.ImpersonationContext;
            var uri = request.RequestUri;
            prepared = preparer.Prepare(
                new ExternalApiAuditAttemptCaptureModel
                {
                    LogicalCallId = auditContext.LogicalCallId,
                    BusinessCorrelationId = auditContext.BusinessCorrelationId ?? executionContext?.CorrelationId,
                    OriginalActorUserId = impersonation?.OriginalActorUserId,
                    EffectiveSubjectUserId = impersonation?.EffectiveSubjectUserId,
                    ImpersonationSessionId = impersonation?.ImpersonationSessionId,
                    ImpersonationStartedAtUtc = impersonation?.StartedAtUtc,
                    ImpersonationAbsoluteExpiresAtUtc = impersonation?.AbsoluteExpiresAtUtc,
                    ImpersonationStartReason = impersonation?.StartReason,
                    ImpersonationCorrelationId = impersonation?.CorrelationId,
                    AttemptOrdinal = auditContext.AttemptOrdinalOffset + physicalAttempt.Ordinal,
                    ProviderName = providerName,
                    EndpointName = endpointName,
                    HttpMethod = request.Method.Method,
                    Scheme = uri?.Scheme,
                    Host = uri?.Host,
                    Path = uri?.AbsolutePath ?? "/",
                    QueryNames = QueryNames(uri),
                    StartedAtUtc = physicalAttempt.StartedUtc,
                    CompletedAtUtc = physicalAttempt.CompletedUtc,
                    DurationMs = Math.Max(0L, (long)(physicalAttempt.CompletedUtc - physicalAttempt.StartedUtc).TotalMilliseconds),
                    Outcome = physicalAttempt.Outcome,
                    StatusCode = physicalAttempt.StatusCode,
                    ErrorCode = AuditErrorCode(physicalAttempt),
                    RequestHeaders = Headers(request.Headers, request.Content?.Headers),
                    ResponseHeaders = Headers(response?.Headers, response?.Content.Headers),
                    RequestBody = request.Content is null ? null : requestBody,
                    ResponseBody = responseBody,
                    RequestAvailable = request.Content is not null,
                    ResponseAvailable = responseBodyAvailable,
                    CreatedAtUtc = physicalAttempt.CompletedUtc
                },
                audit,
                externalOptions);

            var store = scope.ServiceProvider.GetService<IExternalApiAuditAttemptStore>();
            if (store is null)
            {
                await TryEnqueueEvidenceDebtAsync(
                    scope.ServiceProvider,
                    prepared,
                    ExternalApiAuditDebtFailureCode.AuditStoreUnavailable,
                    providerName,
                    endpointName);
                return;
            }

            try
            {
                await store.WriteAsync(prepared, CancellationToken.None);
                return;
            }
            catch (Exception exception)
            {
                var failureCode = exception is ArgumentException or InvalidOperationException
                    ? ExternalApiAuditDebtFailureCode.AuditStoreRejected
                    : ExternalApiAuditDebtFailureCode.AuditStoreUnavailable;
                await TryEnqueueEvidenceDebtAsync(scope.ServiceProvider, prepared, failureCode, providerName, endpointName);
            }
        }
        catch (Exception)
        {
            logger.LogWarning(
                "Foundation outbound attempt audit preparation failed safely for {ProviderName}/{EndpointName}.",
                providerName,
                endpointName);
        }
    }

    private async Task TryEnqueueEvidenceDebtAsync(
        IServiceProvider scopedServices,
        ExternalApiAuditPreparedAttempt prepared,
        ExternalApiAuditDebtFailureCode failureCode,
        string providerName,
        string endpointName)
    {
        try
        {
            var debtStore = scopedServices.GetService<IExternalApiAuditEvidenceDebtStore>();
            if (debtStore is null)
            {
                logger.LogWarning(
                    "Foundation outbound audit evidence-debt storage is unavailable for {ProviderName}/{EndpointName}.",
                    providerName,
                    endpointName);
                return;
            }

            await debtStore.EnqueueAsync(
                new ExternalApiAuditEvidenceDebtEnqueueRequest(
                    prepared.Id,
                    prepared,
                    ExternalApiAuditEvidenceDebtPolicy.DefaultMaximumAttempts,
                    ExternalApiAuditEvidenceDebtPolicy.DefaultInitialRetryDelay,
                    failureCode),
                CancellationToken.None);
        }
        catch (Exception)
        {
            logger.LogWarning(
                "Foundation outbound audit evidence debt could not be persisted for {ProviderName}/{EndpointName}.",
                providerName,
                endpointName);
        }
    }

    private static async Task<ResponseBodyEvidence> TryReadResponseBodyAsync(HttpResponseMessage response)
    {
        try
        {
            return new(true, await response.Content.ReadAsStringAsync(CancellationToken.None));
        }
        catch (Exception)
        {
            return new(false, null);
        }
    }

    private static IReadOnlyCollection<string> QueryNames(Uri? uri)
    {
        if (uri is null || string.IsNullOrEmpty(uri.Query))
        {
            return [];
        }

        return uri.Query[1..]
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(item => item.Split('=', 2)[0])
            .Select(Uri.UnescapeDataString)
            .ToArray();
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Headers(
        HttpHeaders? headers,
        HttpHeaders? contentHeaders)
    {
        var values = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        if (headers is not null)
        {
            foreach (var header in headers)
            {
                values[header.Key] = header.Value.ToArray();
            }
        }

        if (contentHeaders is not null)
        {
            foreach (var header in contentHeaders)
            {
                values[header.Key] = header.Value.ToArray();
            }
        }

        return values;
    }

    private static ExternalApiAuditErrorCode AuditErrorCode(ExternalApiAttempt attempt) =>
        attempt.Outcome switch
        {
            ExternalApiAttemptOutcome.Succeeded => ExternalApiAuditErrorCode.None,
            ExternalApiAttemptOutcome.Cancelled => ExternalApiAuditErrorCode.Cancelled,
            _ when attempt.StatusCode is not null => ExternalApiAuditErrorCode.HttpNonSuccess,
            _ when string.Equals(attempt.ErrorCode, "Timeout", StringComparison.Ordinal) => ExternalApiAuditErrorCode.Timeout,
            _ => ExternalApiAuditErrorCode.TransportFailure
        };

    private sealed record ResponseBodyEvidence(bool Available, string? Body);

    private async Task<HttpRequestMessage> CreateRequestAsync(
        string providerName,
        ExternalApiProviderOptions provider,
        ExternalApiEndpointOptions endpoint,
        Uri targetUrl,
        HttpMethod method,
        string? body,
        ExternalApiRequestOptions? requestOptions,
        CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(method, targetUrl);
        foreach (var (name, value) in provider.Headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        foreach (var (name, value) in endpoint.Headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        if (requestOptions?.Headers is not null)
        {
            foreach (var (name, value) in requestOptions.Headers)
            {
                request.Headers.Remove(name);
                request.Headers.TryAddWithoutValidation(name, value);
            }
        }

        if (body is not null && method != HttpMethod.Get && method != HttpMethod.Head)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        await ApplyAuthAsync(providerName, provider, request, cancellationToken);
        return request;
    }

    private async Task ApplyAuthAsync(
        string providerName,
        ExternalApiProviderOptions provider,
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var auth = provider.Auth;
        switch (provider.AuthMode)
        {
            case ExternalApiAuthMode.None:
                return;
            case ExternalApiAuthMode.ApiKeyHeader:
                request.Headers.TryAddWithoutValidation(
                    string.IsNullOrWhiteSpace(auth.HeaderName) ? "X-Api-Key" : auth.HeaderName,
                    ResolveSecret(auth.ApiKey, auth.ApiKeySecretName));
                return;
            case ExternalApiAuthMode.ApiKeyQuery:
                AddQueryParameter(
                    request,
                    string.IsNullOrWhiteSpace(auth.QueryParameterName) ? "api_key" : auth.QueryParameterName,
                    ResolveSecret(auth.ApiKey, auth.ApiKeySecretName));
                return;
            case ExternalApiAuthMode.Basic:
                var username = ResolveSecret(auth.Username, null) ?? string.Empty;
                var password = ResolveSecret(auth.Password, auth.PasswordSecretName) ?? string.Empty;
                var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
                return;
            case ExternalApiAuthMode.BearerStaticToken:
                request.Headers.Authorization = new AuthenticationHeaderValue(
                    "Bearer",
                    ResolveSecret(auth.AccessToken, auth.AccessTokenSecretName));
                return;
            case ExternalApiAuthMode.BearerTokenEndpoint:
            case ExternalApiAuthMode.TotpLogin:
                request.Headers.Authorization = new AuthenticationHeaderValue(
                    "Bearer",
                    await GetBearerTokenAsync(providerName, provider, cancellationToken));
                return;
            default:
                throw new NotSupportedException($"External API auth mode '{provider.AuthMode}' is not supported in v1.");
        }
    }

    private async Task<string> GetBearerTokenAsync(
        string providerName,
        ExternalApiProviderOptions provider,
        CancellationToken cancellationToken)
    {
        var cacheKey = $"{providerName}:{provider.AuthMode}:{provider.BaseUrl}";
        if (TokenCache.TryGetValue(cacheKey, out var cached) && cached.ExpiresAtUtc > DateTimeOffset.UtcNow.AddSeconds(30))
        {
            return cached.AccessToken;
        }

        if (cached?.RefreshToken is not null && !string.IsNullOrWhiteSpace(provider.Auth.RefreshEndpoint))
        {
            try
            {
                var refreshed = await AcquireTokenAsync(provider, useRefresh: true, cached.RefreshToken, cancellationToken);
                TokenCache[cacheKey] = refreshed;
                return refreshed.AccessToken;
            }
            catch (Exception refreshException)
            {
                logger.LogWarning(refreshException, "External API token refresh failed for provider {ProviderName}; attempting login.", providerName);
            }
        }

        var token = await AcquireTokenAsync(provider, useRefresh: false, refreshToken: null, cancellationToken);
        TokenCache[cacheKey] = token;
        return token.AccessToken;
    }

    private async Task<TokenState> AcquireTokenAsync(
        ExternalApiProviderOptions provider,
        bool useRefresh,
        string? refreshToken,
        CancellationToken cancellationToken)
    {
        var auth = provider.Auth;
        var endpoint = useRefresh
            ? auth.RefreshEndpoint
            : provider.AuthMode == ExternalApiAuthMode.BearerTokenEndpoint ? auth.TokenEndpoint : auth.LoginEndpoint;
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new InvalidOperationException("External API token endpoint is not configured.");
        }

        var method = new HttpMethod(useRefresh ? auth.RefreshMethod : provider.AuthMode == ExternalApiAuthMode.BearerTokenEndpoint ? auth.TokenMethod : auth.LoginMethod);
        var template = useRefresh
            ? auth.RefreshPayloadTemplate
            : provider.AuthMode == ExternalApiAuthMode.BearerTokenEndpoint ? auth.TokenPayloadTemplate : auth.LoginPayloadTemplate;
        var variables = BuildTemplateVariables(auth, refreshToken);
        var payload = RenderTemplate(template, variables);
        var request = new HttpRequestMessage(method, BuildUri(provider.BaseUrl, endpoint));
        if (payload is not null && method != HttpMethod.Get && method != HttpMethod.Head)
        {
            request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        }

        var client = httpClientFactory.CreateClient("FoundationExternalApis");
        using var response = await client.SendAsync(request, cancellationToken);
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"External API token endpoint returned {(int)response.StatusCode}.");
        }

        var accessPath = useRefresh
            ? auth.RefreshAccessTokenJsonPath ?? auth.AccessTokenJsonPath
            : auth.AccessTokenJsonPath;
        var refreshPath = useRefresh
            ? auth.RefreshRefreshTokenJsonPath ?? auth.RefreshTokenJsonPath
            : auth.RefreshTokenJsonPath;
        var expiresInPath = useRefresh
            ? auth.RefreshExpiresInJsonPath ?? auth.ExpiresInJsonPath
            : auth.ExpiresInJsonPath;

        var accessToken = ExtractJsonString(raw, accessPath)
            ?? throw new InvalidOperationException("External API token response did not contain an access token.");
        var newRefreshToken = ExtractJsonString(raw, refreshPath) ?? refreshToken;
        var expiresAt = ResolveTokenExpiry(raw, expiresInPath, auth.ExpiresAtJsonPath);

        return new TokenState(accessToken, newRefreshToken, expiresAt);
    }

    private Dictionary<string, string> BuildTemplateVariables(ExternalApiAuthOptions auth, string? refreshToken)
    {
        var username = ResolveSecret(auth.Username, null) ?? string.Empty;
        var totpSecret = ResolveSecret(auth.Totp.Secret, auth.Totp.SecretSecretName);
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["username"] = username,
            ["password"] = ResolveSecret(auth.Password, auth.PasswordSecretName) ?? string.Empty,
            ["refreshToken"] = refreshToken ?? string.Empty,
            ["totpCode"] = string.IsNullOrWhiteSpace(totpSecret) ? string.Empty : totpGenerator.GenerateCode(auth.Totp)
        };
    }

    private static string? RenderTemplate(JsonElement? template, IReadOnlyDictionary<string, string> variables)
    {
        if (template is null)
        {
            return null;
        }

        var node = JsonNode.Parse(template.Value.GetRawText());
        ReplaceTemplateValues(node, variables);
        return node?.ToJsonString(JsonOptions);
    }

    private static void ReplaceTemplateValues(JsonNode? node, IReadOnlyDictionary<string, string> variables)
    {
        if (node is JsonObject obj)
        {
            foreach (var property in obj.ToList())
            {
                if (property.Value is JsonValue value &&
                    value.TryGetValue<string>(out var text))
                {
                    obj[property.Key] = ReplaceVariables(text, variables);
                }
                else
                {
                    ReplaceTemplateValues(property.Value, variables);
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                ReplaceTemplateValues(item, variables);
            }
        }
    }

    private static string ReplaceVariables(string value, IReadOnlyDictionary<string, string> variables)
    {
        var result = value;
        foreach (var (name, replacement) in variables)
        {
            result = result.Replace("{{" + name + "}}", replacement, StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }

    private static DateTimeOffset ResolveTokenExpiry(
        string raw,
        string? expiresInPath,
        string? expiresAtPath)
    {
        if (ExtractJsonString(raw, expiresAtPath) is { } expiresAtText &&
            DateTimeOffset.TryParse(expiresAtText, out var expiresAt))
        {
            return expiresAt.ToUniversalTime();
        }

        if (ExtractJsonString(raw, expiresInPath) is { } expiresInText &&
            int.TryParse(expiresInText, out var seconds))
        {
            return DateTimeOffset.UtcNow.AddSeconds(Math.Max(1, seconds));
        }

        return DateTimeOffset.UtcNow.AddMinutes(30);
    }

    private static string? ExtractJsonString(string raw, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        using var document = JsonDocument.Parse(raw);
        var current = document.RootElement;
        foreach (var segment in path.Trim().TrimStart('$').TrimStart('.').Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out current))
            {
                return null;
            }
        }

        return current.ValueKind == JsonValueKind.String
            ? current.GetString()
            : current.GetRawText().Trim('"');
    }

    private async Task TryWriteAuditAsync(
        string providerName,
        string endpointName,
        Uri targetUrl,
        HttpMethod method,
        string? requestBody,
        HttpResponseMessage? response,
        string? responseBody,
        Exception? exception,
        TimeSpan duration,
        ExternalApiAuditOptions audit,
        FoundationExternalApiOptions externalOptions,
        CancellationToken cancellationToken)
    {
        if (!audit.Enabled)
        {
            return;
        }

        try
        {
            using var scope = serviceProvider.CreateScope();
            var writer = scope.ServiceProvider.GetService<IHttpAuditWriter>();
            if (writer is null)
            {
                return;
            }

            var context = scope.ServiceProvider.GetService<ICurrentExecutionContext>();
            var now = DateTime.UtcNow;
            await writer.WriteAsync(new HttpAuditLogWriteModel
            {
                Direction = HttpAuditDirection.Outbound,
                ProviderName = providerName,
                EndpointName = endpointName,
                TargetUrl = targetUrl.ToString(),
                HttpMethod = method.Method,
                Scheme = targetUrl.Scheme,
                Host = targetUrl.Host,
                Path = targetUrl.AbsolutePath,
                QueryString = targetUrl.Query,
                StartedAtUtc = now - duration,
                CompletedAtUtc = now,
                DurationMs = (long)duration.TotalMilliseconds,
                StatusCode = response is null ? null : (int)response.StatusCode,
                Succeeded = response?.IsSuccessStatusCode == true,
                CorrelationId = context?.CorrelationId,
                TraceId = context?.TraceId,
                RequestId = context?.RequestId,
                UserId = context?.UserId,
                UserName = context?.UserName,
                CompanyId = context?.CompanyId,
                CompanyName = context?.CompanyName,
                IsAuthenticated = context?.IsAuthenticated == true,
                RequestHeadersJson = RedactHeaders(response?.RequestMessage?.Headers, response?.RequestMessage?.Content?.Headers, externalOptions),
                ResponseHeadersJson = RedactHeaders(response?.Headers, response?.Content.Headers, externalOptions),
                RequestBody = audit.CaptureRequestBody ? RedactBody(TruncateUtf16(requestBody, audit.MaxRequestBodyBytes), externalOptions) : null,
                ResponseBody = audit.CaptureResponseBody ? RedactBody(TruncateUtf16(responseBody, audit.MaxResponseBodyBytes), externalOptions) : null,
                RequestBodyTruncated = requestBody is not null && Encoding.UTF8.GetByteCount(requestBody) > audit.MaxRequestBodyBytes,
                ResponseBodyTruncated = responseBody is not null && Encoding.UTF8.GetByteCount(responseBody) > audit.MaxResponseBodyBytes,
                RequestHeadersRedacted = true,
                ResponseHeadersRedacted = true,
                RequestBodyRedacted = true,
                ResponseBodyRedacted = true,
                ExceptionType = exception?.GetType().FullName,
                ExceptionMessage = exception?.Message,
                CreatedAtUtc = now
            }, CancellationToken.None);
        }
        catch (Exception auditException)
        {
            logger.LogWarning(auditException, "Failed to write outbound external API audit log.");
        }
    }

    private static string? RedactHeaders(
        HttpHeaders? headers,
        HttpHeaders? contentHeaders,
        FoundationExternalApiOptions options)
    {
        var values = new SortedDictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        if (headers is not null)
        {
            foreach (var header in headers)
            {
                values[header.Key] = options.RedactedHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase)
                    ? ["****"]
                    : [.. header.Value];
            }
        }

        if (contentHeaders is not null)
        {
            foreach (var header in contentHeaders)
            {
                values[header.Key] = options.RedactedHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase)
                    ? ["****"]
                    : [.. header.Value];
            }
        }

        return JsonSerializer.Serialize(values, JsonOptions);
    }

    private static string? RedactBody(string? body, FoundationExternalApiOptions options)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return body;
        }

        try
        {
            var node = JsonNode.Parse(body);
            RedactJsonNode(node, options.RedactedJsonFields.ToHashSet(StringComparer.OrdinalIgnoreCase));
            return node?.ToJsonString(JsonOptions) ?? body;
        }
        catch (JsonException)
        {
            return body;
        }
    }

    private static void RedactJsonNode(JsonNode? node, ISet<string> fields)
    {
        if (node is JsonObject obj)
        {
            foreach (var property in obj.ToList())
            {
                if (fields.Contains(property.Key))
                {
                    obj[property.Key] = "****";
                }
                else
                {
                    RedactJsonNode(property.Value, fields);
                }
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                RedactJsonNode(item, fields);
            }
        }
    }

    private static string? TruncateUtf16(string? value, int maxBytes)
    {
        if (value is null || Encoding.UTF8.GetByteCount(value) <= maxBytes)
        {
            return value;
        }

        var bytes = Encoding.UTF8.GetBytes(value);
        return Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, maxBytes));
    }

    private static T? DeserializeBody<T>(string? raw)
    {
        if (typeof(T) == typeof(string))
        {
            return (T?)(object?)raw;
        }

        return string.IsNullOrWhiteSpace(raw)
            ? default
            : JsonSerializer.Deserialize<T>(raw, JsonOptions);
    }

    private static ExternalApiProviderOptions ResolveProvider(
        FoundationExternalApiOptions options,
        string providerName)
    {
        if (!options.Providers.TryGetValue(providerName, out var provider))
        {
            throw new InvalidOperationException($"External API provider '{providerName}' is not configured.");
        }

        if (string.IsNullOrWhiteSpace(provider.BaseUrl))
        {
            throw new InvalidOperationException($"External API provider '{providerName}' has no BaseUrl.");
        }

        return provider;
    }

    private static ExternalApiEndpointOptions ResolveEndpoint(
        ExternalApiProviderOptions provider,
        string providerName,
        string endpointName)
    {
        if (!provider.Endpoints.TryGetValue(endpointName, out var endpoint))
        {
            throw new InvalidOperationException($"External API endpoint '{endpointName}' is not configured for provider '{providerName}'.");
        }

        return endpoint;
    }

    private static Uri BuildTargetUrl(
        ExternalApiProviderOptions provider,
        ExternalApiEndpointOptions endpoint,
        ExternalApiRequestOptions? options)
    {
        var path = ExternalApiTemplateHelper.ApplyPathParameters(endpoint.Path, options?.PathParameters);
        var uri = BuildUri(provider.BaseUrl, path);
        var result = uri.ToString();
        if (options?.QueryParameters is not null)
        {
            foreach (var (key, value) in options.QueryParameters)
            {
                if (value is not null)
                {
                    result = AppendQueryParameter(result, key, value);
                }
            }
        }

        return new Uri(result);
    }

    private static Uri BuildUri(string baseUrl, string path)
    {
        if (Uri.TryCreate(path, UriKind.Absolute, out var absolute))
        {
            return absolute;
        }

        return new Uri(new Uri(baseUrl.TrimEnd('/') + "/"), path.TrimStart('/'));
    }

    private static void AddQueryParameter(HttpRequestMessage request, string name, string? value)
    {
        var builder = new UriBuilder(request.RequestUri!);
        request.RequestUri = new Uri(AppendQueryParameter(builder.Uri.ToString(), name, value ?? string.Empty));
    }

    private string? ResolveSecret(string? value, string? secretName)
    {
        if (!string.IsNullOrWhiteSpace(secretName))
        {
            return configuration[secretName];
        }

        if (value is not null &&
            value.StartsWith("${", StringComparison.Ordinal) &&
            value.EndsWith('}'))
        {
            var name = value[2..^1];
            return Environment.GetEnvironmentVariable(name) ?? configuration[name];
        }

        return value;
    }

    private static TimeSpan ResolveTimeout(
        FoundationExternalApiOptions options,
        ExternalApiProviderOptions provider,
        ExternalApiEndpointOptions endpoint,
        ExternalApiRequestOptions? requestOptions) =>
        requestOptions?.Timeout ??
        TimeSpan.FromSeconds(endpoint.TimeoutSeconds ?? provider.TimeoutSeconds ?? options.DefaultTimeoutSeconds);

    private static int ResolveDelay(ExternalApiRetryOptions retry, int attempt)
    {
        if (retry.DelaySeconds.Count == 0)
        {
            return 1;
        }

        var index = Math.Clamp(attempt - 1, 0, retry.DelaySeconds.Count - 1);
        return Math.Max(0, retry.DelaySeconds[index]);
    }

    private static string AppendQueryParameter(string url, string name, string value)
    {
        var separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return string.Concat(
            url,
            separator,
            Uri.EscapeDataString(name),
            "=",
            Uri.EscapeDataString(value));
    }

    private static IReadOnlyDictionary<string, string[]> ReadHeaders(HttpResponseMessage response)
    {
        var headers = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in response.Headers)
        {
            headers[header.Key] = [.. header.Value];
        }

        foreach (var header in response.Content.Headers)
        {
            headers[header.Key] = [.. header.Value];
        }

        return headers;
    }

    private sealed record TokenState(
        string AccessToken,
        string? RefreshToken,
        DateTimeOffset ExpiresAtUtc);

    private sealed record ExternalApiExecutionResult(
        HttpResponseMessage Response,
        IReadOnlyList<ExternalApiAttempt> Attempts);
}
