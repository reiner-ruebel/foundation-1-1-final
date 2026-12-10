namespace Foundation.Dotnet.Application.ExternalApis;

public sealed class ExternalApiRequestOptions
{
    public IDictionary<string, string>? PathParameters { get; init; }

    public IDictionary<string, string?>? QueryParameters { get; init; }

    public IDictionary<string, string>? Headers { get; init; }

    public bool? CaptureRequestBody { get; init; }

    public bool? CaptureResponseBody { get; init; }

    public TimeSpan? Timeout { get; init; }

    public ExternalApiAuditContext? AuditContext { get; init; }
}

public sealed record ExternalApiAuditContext(
    Guid LogicalCallId,
    string? BusinessCorrelationId = null,
    int AttemptOrdinalOffset = 0);

public enum ExternalApiAttemptOutcome
{
    Succeeded = 1,
    Failed = 2,
    Cancelled = 3
}

public sealed record ExternalApiAttempt(
    int Ordinal,
    DateTime StartedUtc,
    DateTime CompletedUtc,
    ExternalApiAttemptOutcome Outcome,
    int? StatusCode,
    string? ErrorCode);

public interface IExternalApiAttemptsException
{
    IReadOnlyList<ExternalApiAttempt> Attempts { get; }
}

public sealed class ExternalApiRequestException(
    string message,
    IReadOnlyList<ExternalApiAttempt> attempts)
    : Exception(message), IExternalApiAttemptsException
{
    public IReadOnlyList<ExternalApiAttempt> Attempts { get; } = attempts;
}

public sealed class ExternalApiRequestCanceledException(
    string message,
    CancellationToken cancellationToken,
    IReadOnlyList<ExternalApiAttempt> attempts)
    : OperationCanceledException(message, cancellationToken), IExternalApiAttemptsException
{
    public IReadOnlyList<ExternalApiAttempt> Attempts { get; } = attempts;
}

public sealed class ExternalApiResponse<T>
{
    public bool IsSuccessStatusCode { get; init; }

    public int StatusCode { get; init; }

    public T? Body { get; init; }

    public string? RawBody { get; init; }

    public IReadOnlyDictionary<string, string[]> Headers { get; init; } =
        new Dictionary<string, string[]>();

    public TimeSpan Duration { get; init; }

    public string ProviderName { get; init; } = string.Empty;

    public string EndpointName { get; init; } = string.Empty;

    public string TargetUrl { get; init; } = string.Empty;

    public IReadOnlyList<ExternalApiAttempt> Attempts { get; init; } = [];
}

public interface IExternalApiClient
{
    Task<ExternalApiResponse<TResponse>> SendAsync<TRequest, TResponse>(
        string providerName,
        string endpointName,
        TRequest? request,
        ExternalApiRequestOptions? options = null,
        CancellationToken cancellationToken = default);

    Task<ExternalApiResponse<string>> SendRawAsync(
        string providerName,
        string endpointName,
        string? body = null,
        ExternalApiRequestOptions? options = null,
        CancellationToken cancellationToken = default);
}

public interface ITotpGenerator
{
    string GenerateCode(TotpOptions options, DateTimeOffset? now = null);
}
