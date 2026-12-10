using Foundation.Dotnet.Application.ExternalApis;
using Foundation.Dotnet.Application.OperatorNotifications;
using Foundation.Dotnet.Infrastructure.ExternalApis;

namespace Foundation.Dotnet.Hosting.ExternalApis;

internal sealed class ExternalApiAuditEvidenceDebtProcessor(
    IExternalApiAuditEvidenceDebtStore debtStore,
    IExternalApiAuditAttemptStore attemptStore,
    IFoundationOperatorNotificationDispatcher notificationDispatcher)
{
    public async Task<bool> ProcessNextAsync(
        string workerId,
        CancellationToken cancellationToken = default)
    {
        var claim = await debtStore.ClaimNextAsync(
            workerId,
            ExternalApiAuditEvidenceDebtPolicy.DefaultLeaseDuration,
            cancellationToken);
        if (claim is null)
        {
            return false;
        }

        if (claim.RequiresPermanentGap)
        {
            await debtStore.MarkPermanentGapAsync(
                claim.Id,
                claim.LeaseToken,
                ExternalApiAuditDebtFailureCode.RetryExhausted,
                cancellationToken);
            await DispatchPermanentGapAsync(claim, CancellationToken.None);
            return true;
        }

        try
        {
            await attemptStore.WriteAsync(claim.PreparedAttempt, cancellationToken);
            await debtStore.MarkRecoveredAsync(claim.Id, claim.LeaseToken, cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var failureCode = exception is ArgumentException or InvalidOperationException
                ? ExternalApiAuditDebtFailureCode.AuditStoreRejected
                : ExternalApiAuditDebtFailureCode.AuditStoreUnavailable;
            if (claim.AttemptCount < claim.MaximumAttempts)
            {
                await debtStore.MarkRetryAsync(
                    claim.Id,
                    claim.LeaseToken,
                    failureCode,
                    ExternalApiAuditEvidenceDebtPolicy.RetryDelay(claim.AttemptCount),
                    cancellationToken);
                return true;
            }

            await debtStore.MarkPermanentGapAsync(
                claim.Id,
                claim.LeaseToken,
                ExternalApiAuditDebtFailureCode.RetryExhausted,
                cancellationToken);
            await DispatchPermanentGapAsync(claim, CancellationToken.None);
            return true;
        }
    }

    private async Task DispatchPermanentGapAsync(
        ExternalApiAuditEvidenceDebtClaim claim,
        CancellationToken cancellationToken)
    {
        var attempt = claim.PreparedAttempt.ToRedactedDebtPayload();
        await notificationDispatcher.DispatchAsync(
            new FoundationOperatorNotificationDispatchRequest
            {
                DeduplicationKey = claim.Id.ToString("N"),
                Event = new FoundationOperatorEventRequest
                {
                    ApplicationId = FoundationExternalApiAuditOperatorEventManifestProvider.ApplicationId,
                    EventCode = FoundationExternalApiAuditOperatorEventManifestProvider.PermanentGapEventCode,
                    Severity = FoundationOperatorEventSeverity.Limited,
                    Source = "Foundation.ExternalApis.AuditEvidenceDebt",
                    Summary = "Outbound API audit evidence reached a permanent gap.",
                    SafeDetails = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["debtId"] = claim.Id.ToString("D"),
                        ["auditAttemptId"] = attempt.Id.ToString("D"),
                        ["logicalCallId"] = attempt.LogicalCallId.ToString("D"),
                        ["providerName"] = attempt.ProviderName,
                        ["endpointName"] = attempt.EndpointName,
                        ["attemptOrdinal"] = attempt.AttemptOrdinal.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["debtAttemptCount"] = claim.AttemptCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["debtMaximumAttempts"] = claim.MaximumAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["failureCode"] = ExternalApiAuditDebtFailureCode.RetryExhausted.ToString()
                    }
                }
            },
            cancellationToken);
    }
}
