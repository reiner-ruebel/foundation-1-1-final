using Foundation.Dotnet.Application.OperatorNotifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.OperatorNotifications;

public sealed class FoundationOperatorNotificationDispatcher(
    IOptions<FoundationOperatorNotificationOptions> options,
    IFoundationOperatorEventManifestRegistry manifestRegistry,
    IFoundationOperatorNotificationReadinessEvaluator readinessEvaluator,
    IFoundationOperatorNotificationSuppressionStore suppressionStore,
    IEnumerable<IFoundationOperatorNotificationDeliveryAdapter> deliveryAdapters,
    ILogger<FoundationOperatorNotificationDispatcher> logger) : IFoundationOperatorNotificationDispatcher
{
    private const string DefaultDeduplicationKey = "default";

    public async Task<FoundationOperatorNotificationDispatchResult> DispatchAsync(
        FoundationOperatorNotificationDispatchRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            return await DispatchCoreAsync(request, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "FoundationOperatorNotification.DispatchFailed applicationId={ApplicationId} eventCode={EventCode}",
                request?.Event?.ApplicationId,
                request?.Event?.EventCode);

            return FailedResult(request, exception);
        }
    }

    private async Task<FoundationOperatorNotificationDispatchResult> DispatchCoreAsync(
        FoundationOperatorNotificationDispatchRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Event);
        cancellationToken.ThrowIfCancellationRequested();

        var eventRequest = request.Event;
        var applicationId = NormalizeRequired(eventRequest.ApplicationId, nameof(eventRequest.ApplicationId));
        var eventCode = NormalizeRequired(eventRequest.EventCode, nameof(eventRequest.EventCode));
        var environmentName = NormalizeOptional(eventRequest.EnvironmentName);
        var environmentMode = FoundationOperatorEnvironmentNormalizer.Normalize(environmentName);
        var occurredAtUtc = eventRequest.OccurredAtUtc ?? DateTimeOffset.UtcNow;
        var eventId = eventRequest.EventId ?? Guid.NewGuid();
        var definition = manifestRegistry.FindDefinition(applicationId, eventCode);

        if (definition is null)
        {
            var result = Result(
                FoundationOperatorNotificationDispatchStatus.UnknownEventCode,
                eventRecord: null,
                applicationId,
                eventCode,
                effectiveSeverity: eventRequest.Severity,
                environmentName,
                environmentMode,
                FoundationOperatorNotificationDeliveryMode.Disabled,
                suppressed: false,
                suppressionKey: string.Empty,
                suppressedUntilUtc: null,
                SuppressionWindow(),
                [$"Unknown Foundation operator event code '{applicationId}:{eventCode}'."],
                readiness: null);
            LogResult(result);
            return result;
        }

        var effectiveSeverity = eventRequest.Severity ?? definition.DefaultSeverity;
        var eventRecord = new FoundationOperatorEventRecord(
            EventId: eventId,
            ApplicationId: applicationId,
            EventCode: eventCode,
            OccurredAtUtc: occurredAtUtc,
            Severity: effectiveSeverity,
            Source: NormalizeOptional(eventRequest.Source),
            EnvironmentName: environmentName,
            NormalizedEnvironmentMode: environmentMode,
            Summary: NormalizeOptional(eventRequest.Summary) ?? definition.DisplayName,
            SafeDetails: CopySafeDetails(eventRequest.SafeDetails),
            UserId: NormalizeOptional(eventRequest.UserId),
            UserEmail: NormalizeOptional(eventRequest.UserEmail),
            CompanyId: NormalizeOptional(eventRequest.CompanyId),
            CompanyName: NormalizeOptional(eventRequest.CompanyName));

        var readiness = readinessEvaluator.Evaluate(new(
            applicationId,
            environmentName,
            effectiveSeverity,
            eventCode));
        var warnings = new List<string>(readiness.Warnings);

        if (!readiness.OperatorNotificationsEnabled ||
            !readiness.ApplicationNotificationsEnabled ||
            readiness.DeliveryMode == FoundationOperatorNotificationDeliveryMode.Disabled)
        {
            var result = Result(
                FoundationOperatorNotificationDispatchStatus.SkippedDisabled,
                eventRecord,
                applicationId,
                eventCode,
                effectiveSeverity,
                environmentName,
                environmentMode,
                readiness.DeliveryMode,
                suppressed: false,
                suppressionKey: string.Empty,
                suppressedUntilUtc: null,
                SuppressionWindow(),
                warnings,
                readiness);
            LogResult(result);
            return result;
        }

        if (!readiness.CanDispatch)
        {
            var result = Result(
                FoundationOperatorNotificationDispatchStatus.SkippedNotReady,
                eventRecord,
                applicationId,
                eventCode,
                effectiveSeverity,
                environmentName,
                environmentMode,
                readiness.DeliveryMode,
                suppressed: false,
                suppressionKey: string.Empty,
                suppressedUntilUtc: null,
                SuppressionWindow(),
                warnings,
                readiness);
            LogResult(result);
            return result;
        }

        var suppressionWindow = SuppressionWindow();
        var deduplicationKey = NormalizeOptional(request.DeduplicationKey) ?? DefaultDeduplicationKey;
        var suppression = suppressionStore.CheckAndRecord(new(
            applicationId,
            eventCode,
            environmentMode,
            deduplicationKey,
            occurredAtUtc,
            suppressionWindow));
        if (suppression.Suppressed)
        {
            warnings.Add(
                $"Duplicate Foundation operator event suppressed until {suppression.SuppressedUntilUtc:O}.");
            var result = Result(
                FoundationOperatorNotificationDispatchStatus.SuppressedDuplicate,
                eventRecord,
                applicationId,
                eventCode,
                effectiveSeverity,
                environmentName,
                environmentMode,
                readiness.DeliveryMode,
                suppressed: true,
                suppression.SuppressionKey,
                suppression.SuppressedUntilUtc,
                suppressionWindow,
                warnings,
                readiness);
            LogResult(result);
            return result;
        }

        if (readiness.DeliveryMode == FoundationOperatorNotificationDeliveryMode.NoSend)
        {
            var dispatched = Result(
                FoundationOperatorNotificationDispatchStatus.DispatchedNoSend,
                eventRecord,
                applicationId,
                eventCode,
                effectiveSeverity,
                environmentName,
                environmentMode,
                readiness.DeliveryMode,
                suppressed: false,
                suppression.SuppressionKey,
                suppression.SuppressedUntilUtc,
                suppressionWindow,
                warnings,
                readiness);
            LogResult(dispatched);
            return dispatched;
        }

        var deliveryAdapter = deliveryAdapters.FirstOrDefault(adapter => adapter.Mode == readiness.DeliveryMode);
        if (deliveryAdapter is null)
        {
            warnings.Add(
                $"Foundation operator notification delivery mode '{readiness.DeliveryMode}' is not implemented by the dispatcher.");
            var deliveryResult = new FoundationOperatorNotificationDeliveryResult(
                FoundationOperatorNotificationDeliveryStatus.NotImplemented,
                readiness.DeliveryMode,
                Delivered: false,
                ArtifactPath: null,
                ArtifactFileName: null,
                Warnings: []);
            var result = Result(
                FoundationOperatorNotificationDispatchStatus.DeliveryModeNotImplemented,
                eventRecord,
                applicationId,
                eventCode,
                effectiveSeverity,
                environmentName,
                environmentMode,
                readiness.DeliveryMode,
                suppressed: false,
                suppression.SuppressionKey,
                suppression.SuppressedUntilUtc,
                suppressionWindow,
                warnings,
                readiness,
                deliveryResult);
            LogResult(result);
            return result;
        }

        var successStatus = DispatchedStatusFor(readiness.DeliveryMode);
        var delivery = await deliveryAdapter.DeliverAsync(new(
                eventRecord,
                readiness,
                successStatus,
                suppression.SuppressionKey,
                deduplicationKey,
                DateTimeOffset.UtcNow),
            cancellationToken);
        warnings.AddRange(delivery.Warnings);

        var deliveryStatus = delivery.Delivered
            ? successStatus
            : FoundationOperatorNotificationDispatchStatus.Failed;
        var deliveryDispatchResult = Result(
            deliveryStatus,
            eventRecord,
            applicationId,
            eventCode,
            effectiveSeverity,
            environmentName,
            environmentMode,
            readiness.DeliveryMode,
            suppressed: false,
            suppression.SuppressionKey,
            suppression.SuppressedUntilUtc,
            suppressionWindow,
            warnings,
            readiness,
            delivery);
        LogResult(deliveryDispatchResult);
        return deliveryDispatchResult;
    }

    private TimeSpan SuppressionWindow() =>
        TimeSpan.FromMinutes(Math.Max(0, options.Value.Dispatch.SuppressionWindowMinutes));

    private void LogResult(FoundationOperatorNotificationDispatchResult result)
    {
        var level = result.Status == FoundationOperatorNotificationDispatchStatus.Failed
            ? LogLevel.Error
            : result.Status is FoundationOperatorNotificationDispatchStatus.DispatchedNoSend
                or FoundationOperatorNotificationDispatchStatus.DispatchedFile
                or FoundationOperatorNotificationDispatchStatus.DispatchedApplicationMail
                ? LogLevel.Information
                : LogLevel.Warning;

        logger.Log(
            level,
            "FoundationOperatorNotification.DispatchResult status={Status} applicationId={ApplicationId} eventCode={EventCode} severity={Severity} environmentMode={EnvironmentMode} deliveryMode={DeliveryMode} suppressed={Suppressed} warningCount={WarningCount}",
            result.Status.ToString(),
            result.ApplicationId,
            result.EventCode,
            result.EffectiveSeverity?.ToString(),
            result.EnvironmentMode.ToString(),
            result.DeliveryMode.ToString(),
            result.Suppressed,
            result.Warnings.Count);
    }

    private static FoundationOperatorNotificationDispatchStatus DispatchedStatusFor(
        FoundationOperatorNotificationDeliveryMode mode) =>
        mode switch
        {
            FoundationOperatorNotificationDeliveryMode.File =>
                FoundationOperatorNotificationDispatchStatus.DispatchedFile,
            FoundationOperatorNotificationDeliveryMode.ApplicationMail =>
                FoundationOperatorNotificationDispatchStatus.DispatchedApplicationMail,
            _ => FoundationOperatorNotificationDispatchStatus.DeliveryModeNotImplemented
        };

    private FoundationOperatorNotificationDispatchResult FailedResult(
        FoundationOperatorNotificationDispatchRequest? request,
        Exception exception)
    {
        var eventRequest = request?.Event;
        if (eventRequest is null)
        {
            return Result(
                FoundationOperatorNotificationDispatchStatus.Failed,
                eventRecord: null,
                applicationId: null,
                eventCode: null,
                effectiveSeverity: null,
                environmentName: null,
                FoundationOperatorEnvironmentMode.Unknown,
                FoundationOperatorNotificationDeliveryMode.Disabled,
                suppressed: false,
                suppressionKey: string.Empty,
                suppressedUntilUtc: null,
                SuppressionWindow(),
                [$"Foundation operator notification dispatch failed: {exception.GetType().Name}."],
                readiness: null);
        }

        var environmentName = NormalizeOptional(eventRequest.EnvironmentName);
        return Result(
            FoundationOperatorNotificationDispatchStatus.Failed,
            eventRecord: null,
            NormalizeOptional(eventRequest.ApplicationId),
            NormalizeOptional(eventRequest.EventCode),
            eventRequest.Severity,
            environmentName,
            FoundationOperatorEnvironmentNormalizer.Normalize(environmentName),
            FoundationOperatorNotificationDeliveryMode.Disabled,
            suppressed: false,
            suppressionKey: string.Empty,
            suppressedUntilUtc: null,
            SuppressionWindow(),
            [$"Foundation operator notification dispatch failed: {exception.GetType().Name}."],
            readiness: null);
    }

    private static FoundationOperatorNotificationDispatchResult Result(
        FoundationOperatorNotificationDispatchStatus status,
        FoundationOperatorEventRecord? eventRecord,
        string? applicationId,
        string? eventCode,
        FoundationOperatorEventSeverity? effectiveSeverity,
        string? environmentName,
        FoundationOperatorEnvironmentMode environmentMode,
        FoundationOperatorNotificationDeliveryMode deliveryMode,
        bool suppressed,
        string suppressionKey,
        DateTimeOffset? suppressedUntilUtc,
        TimeSpan suppressionWindow,
        IReadOnlyList<string> warnings,
        FoundationOperatorNotificationReadinessResult? readiness,
        FoundationOperatorNotificationDeliveryResult? delivery = null) =>
        new FoundationOperatorNotificationDispatchResult(
            status,
            eventRecord,
            applicationId,
            eventCode,
            effectiveSeverity,
            environmentName,
            environmentMode,
            deliveryMode,
            suppressed,
            suppressionKey,
            suppressedUntilUtc,
            suppressionWindow,
            warnings,
            readiness)
        {
            Delivery = delivery
        };

    private static string NormalizeRequired(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Foundation operator notification dispatch {name} must not be empty.");
        }

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Dictionary<string, string?> CopySafeDetails(
        IReadOnlyDictionary<string, string?>? safeDetails) =>
        safeDetails is null
            ? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string?>(safeDetails, StringComparer.OrdinalIgnoreCase);
}
