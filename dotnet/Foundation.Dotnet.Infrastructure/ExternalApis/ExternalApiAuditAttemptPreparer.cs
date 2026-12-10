using Foundation.Dotnet.Application.ExternalApis;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

public sealed class ExternalApiAuditPreparedAttempt
{
    internal ExternalApiAuditPreparedAttempt(ExternalApiAuditAttemptWriteModel model)
    {
        Model = model;
    }

    internal ExternalApiAuditAttemptWriteModel Model { get; }

    public Guid Id => Model.Id;

    public Guid LogicalCallId => Model.LogicalCallId;

    public int AttemptOrdinal => Model.AttemptOrdinal;

    public ExternalApiAuditAttemptWriteModel ToRedactedDebtPayload() => Model;
}

public interface IExternalApiAuditAttemptPreparer
{
    ExternalApiAuditPreparedAttempt Prepare(
        ExternalApiAuditAttemptCaptureModel capture,
        ExternalApiAuditOptions auditManifest,
        FoundationExternalApiOptions externalOptions);
}

public interface IExternalApiAuditAttemptStore
{
    Task WriteAsync(
        ExternalApiAuditPreparedAttempt prepared,
        CancellationToken cancellationToken = default);

    Task<ExternalApiAuditAttemptWriteModel?> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<int> ExpirePayloadsAsync(
        int maximumRecords,
        CancellationToken cancellationToken = default);
}

public sealed record ExternalApiAuditEvidenceDebtEnqueueRequest(
    Guid Id,
    ExternalApiAuditPreparedAttempt PreparedAttempt,
    int MaximumAttempts,
    TimeSpan FirstRetryDelay,
    ExternalApiAuditDebtFailureCode FailureCode);

public sealed record ExternalApiAuditEvidenceDebtClaim(
    Guid Id,
    ExternalApiAuditPreparedAttempt PreparedAttempt,
    ExternalApiAuditEvidenceDebtState State,
    int AttemptCount,
    int MaximumAttempts,
    Guid LeaseToken,
    DateTime LeaseExpiresAtUtc,
    ExternalApiAuditDebtFailureCode FailureCode,
    bool RequiresPermanentGap);

public interface IExternalApiAuditEvidenceDebtStore
{
    Task EnqueueAsync(
        ExternalApiAuditEvidenceDebtEnqueueRequest request,
        CancellationToken cancellationToken = default);

    Task<ExternalApiAuditEvidenceDebtClaim?> ClaimNextAsync(
        string workerId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task<int> ExpirePayloadsAsync(
        int maximumRecords,
        CancellationToken cancellationToken = default);

    Task MarkRetryAsync(
        Guid id,
        Guid leaseToken,
        ExternalApiAuditDebtFailureCode failureCode,
        TimeSpan retryDelay,
        CancellationToken cancellationToken = default);

    Task MarkRecoveredAsync(
        Guid id,
        Guid leaseToken,
        CancellationToken cancellationToken = default);

    Task MarkPermanentGapAsync(
        Guid id,
        Guid leaseToken,
        ExternalApiAuditDebtFailureCode failureCode,
        CancellationToken cancellationToken = default);
}

public sealed class ExternalApiAuditAttemptPreparer : IExternalApiAuditAttemptPreparer
{
    private readonly ExternalApiAuditRedactor redactor = new();

    public ExternalApiAuditPreparedAttempt Prepare(
        ExternalApiAuditAttemptCaptureModel capture,
        ExternalApiAuditOptions auditManifest,
        FoundationExternalApiOptions externalOptions)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(auditManifest);
        ArgumentNullException.ThrowIfNull(externalOptions);
        if (!auditManifest.Enabled || string.IsNullOrWhiteSpace(auditManifest.ManifestVersion))
        {
            throw new InvalidOperationException("An enabled, explicitly versioned audit manifest is required.");
        }

        var write = new ExternalApiAuditAttemptWriteModel
        {
            Id = capture.Id,
            LogicalCallId = capture.LogicalCallId,
            BusinessCorrelationId = capture.BusinessCorrelationId,
            OriginalActorUserId = capture.OriginalActorUserId,
            EffectiveSubjectUserId = capture.EffectiveSubjectUserId,
            ImpersonationSessionId = capture.ImpersonationSessionId,
            ImpersonationStartedAtUtc = capture.ImpersonationStartedAtUtc,
            ImpersonationAbsoluteExpiresAtUtc = capture.ImpersonationAbsoluteExpiresAtUtc,
            ImpersonationStartReason = capture.ImpersonationStartReason,
            ImpersonationCorrelationId = capture.ImpersonationCorrelationId,
            AttemptOrdinal = capture.AttemptOrdinal,
            ProviderName = capture.ProviderName,
            EndpointName = capture.EndpointName,
            AuditManifestVersion = auditManifest.ManifestVersion,
            HttpMethod = capture.HttpMethod,
            Scheme = capture.Scheme,
            Host = capture.Host,
            Path = capture.Path,
            QueryNamesJson = redactor.CaptureQueryNames(capture.QueryNames),
            StartedAtUtc = capture.StartedAtUtc,
            CompletedAtUtc = capture.CompletedAtUtc,
            DurationMs = capture.DurationMs,
            Outcome = capture.Outcome,
            StatusCode = capture.StatusCode,
            ErrorCode = capture.ErrorCode,
            RequestHeadersJson = redactor.RedactHeaders(
                capture.RequestHeaders,
                auditManifest.IncludedHeaders,
                externalOptions.RedactedHeaders),
            ResponseHeadersJson = redactor.RedactHeaders(
                capture.ResponseHeaders,
                auditManifest.IncludedHeaders,
                externalOptions.RedactedHeaders),
            RequestBody = redactor.RedactBody(
                capture.RequestBody,
                capture.RequestAvailable && auditManifest.CaptureRequestBody,
                auditManifest.MaxRequestBodyBytes,
                auditManifest.AllowedRequestJsonPointers,
                externalOptions.RedactedJsonFields,
                capture.CompletedAtUtc),
            ResponseBody = redactor.RedactBody(
                capture.ResponseBody,
                capture.ResponseAvailable && auditManifest.CaptureResponseBody,
                auditManifest.MaxResponseBodyBytes,
                auditManifest.AllowedResponseJsonPointers,
                externalOptions.RedactedJsonFields,
                capture.CompletedAtUtc),
            CreatedAtUtc = capture.CreatedAtUtc
        };

        SqlExternalApiAuditAttemptStore.Validate(write);
        return new ExternalApiAuditPreparedAttempt(write);
    }

    internal ExternalApiAuditPreparedAttempt Rehydrate(
        ExternalApiAuditAttemptWriteModel redactedModel,
        DateTime trustedUtcNow)
    {
        ArgumentNullException.ThrowIfNull(redactedModel);
        SqlExternalApiAuditAttemptStore.Validate(redactedModel, trustedUtcNow);
        return new ExternalApiAuditPreparedAttempt(redactedModel);
    }
}
