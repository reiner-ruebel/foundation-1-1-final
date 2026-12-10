using Foundation.Dotnet.Application.OperationDelivery;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.Notifications;
using Foundation.Dotnet.Infrastructure.Notifications;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.OperationDelivery;

public sealed class SqlFoundationOperationDeliveryOutboxProcessor(
    FoundationDbContext db,
    IFoundationOperationDeliveryTemplateCatalog templates,
    IFoundationOperationDeliveryActionResolver actionResolver,
    IFoundationOperationDeliveryMultipartSender sender) : IFoundationOperationDeliveryOutboxProcessor
{
    private static readonly int[] RetryDelaysSeconds = [30, 120, 600];
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<FoundationOperationDeliveryClaim?> ClaimNextAsync(
        string workerId,
        DateTime nowUtc,
        DateTime leaseUntilUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workerId);
        if (leaseUntilUtc <= nowUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(leaseUntilUtc), "Delivery leases must end in the future.");
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var candidate = await db.OperationDeliveryOutbox
                .OrderBy(item => item.CreatedAtUtc)
                .FirstOrDefaultAsync(item =>
                    item.State == FoundationOperationDeliveryState.Pending ||
                    (item.State == FoundationOperationDeliveryState.RetryScheduled && item.NextAttemptAtUtc <= nowUtc) ||
                    (item.State == FoundationOperationDeliveryState.Leased && item.LeaseUntilUtc <= nowUtc),
                    cancellationToken);
            if (candidate is null)
            {
                return null;
            }

            var leaseToken = Guid.NewGuid();
            if (db.Database.IsRelational())
            {
                var claimed = await db.OperationDeliveryOutbox
                    .Where(item => item.Id == candidate.Id &&
                        (item.State == FoundationOperationDeliveryState.Pending ||
                         (item.State == FoundationOperationDeliveryState.RetryScheduled && item.NextAttemptAtUtc <= nowUtc) ||
                         (item.State == FoundationOperationDeliveryState.Leased && item.LeaseUntilUtc <= nowUtc)))
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(item => item.State, FoundationOperationDeliveryState.Leased)
                        .SetProperty(item => item.LeaseOwner, workerId.Trim())
                        .SetProperty(item => item.LeaseToken, leaseToken)
                        .SetProperty(item => item.LeaseUntilUtc, leaseUntilUtc)
                        .SetProperty(item => item.AttemptCount, item => item.AttemptCount + 1)
                        .SetProperty(item => item.UpdatedAtUtc, nowUtc), cancellationToken);
                if (claimed != 1)
                {
                    db.ChangeTracker.Clear();
                    continue;
                }

                db.ChangeTracker.Clear();
                candidate = await db.OperationDeliveryOutbox
                    .AsNoTracking()
                    .SingleAsync(item => item.Id == candidate.Id && item.LeaseToken == leaseToken, cancellationToken);
            }
            else
            {
                candidate.State = FoundationOperationDeliveryState.Leased;
                candidate.LeaseOwner = workerId.Trim();
                candidate.LeaseToken = leaseToken;
                candidate.LeaseUntilUtc = leaseUntilUtc;
                candidate.AttemptCount++;
                candidate.UpdatedAtUtc = nowUtc;
                await db.SaveChangesAsync(cancellationToken);
            }

            return ToClaim(candidate, workerId.Trim(), leaseToken);
        }

        return null;
    }

    public async Task<bool> CompleteSucceededAsync(
        FoundationOperationDeliveryClaim claim,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        await FinalizeAsync(claim, nowUtc, FoundationOperationDeliveryState.Succeeded, null, cancellationToken);

    public async Task<FoundationOperationDeliveryProcessResult?> ProcessNextAsync(
        string workerId,
        DateTime nowUtc,
        DateTime leaseUntilUtc,
        CancellationToken cancellationToken = default)
    {
        var claim = await ClaimNextAsync(workerId, nowUtc, leaseUntilUtc, cancellationToken);
        if (claim is null)
        {
            return null;
        }

        try
        {
            var template = templates.GetRequired(claim.TemplateKey, claim.TemplateVersion);
            var values = JsonSerializer.Deserialize<Dictionary<string, string>>(claim.TemplateDataJson, JsonOptions)
                ?? throw new FoundationOperationDeliveryRenderingException("Persisted delivery template data is invalid.");
            string? actionUrl = null;
            if (!string.IsNullOrWhiteSpace(claim.ActionReference))
            {
                actionUrl = await actionResolver.ResolveAsync(claim.OperationId, claim.ActionReference, cancellationToken);
                if (string.IsNullOrWhiteSpace(actionUrl))
                {
                    return await FinalizeProcessAsync(
                        claim,
                        nowUtc,
                        FoundationOperationDeliveryState.DeadLettered,
                        "ActionResolutionDenied",
                        cancellationToken);
                }
            }

            var rendered = FoundationOperationDeliveryTemplateRenderer.Render(template, values, actionUrl);
            if (!await IsCurrentRecipientEligibleAsync(claim, nowUtc, cancellationToken))
            {
                return await FinalizeProcessAsync(claim, nowUtc, FoundationOperationDeliveryState.Suppressed,
                    "RecipientNoLongerEligible", cancellationToken);
            }

            await sender.SendAsync(
                new FoundationOperationDeliveryMultipartMessage(
                    claim.RecipientAddress,
                    rendered.Subject,
                    rendered.TextBody,
                    rendered.HtmlBody,
                    claim.ProducerKey),
                cancellationToken);
            var succeeded = await CompleteSucceededAsync(claim, nowUtc, cancellationToken);
            return new FoundationOperationDeliveryProcessResult(
                claim.OutboxItemId,
                succeeded ? FoundationOperationDeliveryState.Succeeded : FoundationOperationDeliveryState.Leased,
                claim.AttemptCount,
                succeeded ? null : "LeaseLost");
        }
        catch (FoundationOperationDeliveryRenderingException)
        {
            return await FinalizeProcessAsync(
                claim,
                nowUtc,
                FoundationOperationDeliveryState.DeadLettered,
                "RenderingRejected",
                cancellationToken);
        }
        catch (FoundationOperationDeliveryTransientException)
        {
            return await RetryOrDeadLetterAsync(claim, nowUtc, "TransientProviderFailure", cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Host shutdown must leave the leased item for its normal expiry;
            // it is not evidence of a provider outcome and must not be turned
            // into a synthetic retry transition during cancellation.
            throw;
        }
        catch
        {
            // An arbitrary provider failure can be ambiguous after the send
            // boundary. Keep retryable semantics and retain no raw exception.
            return await RetryOrDeadLetterAsync(claim, nowUtc, "ProviderOutcomeUnknown", cancellationToken);
        }
    }

    private async Task<bool> IsCurrentRecipientEligibleAsync(
        FoundationOperationDeliveryClaim claim,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        // Existing person intents already reference the job that carries the notification ID.
        // Distribution and other operation mail retain their own delivery rules.
        var job = db.BackgroundJobs.AsNoTracking().Where(item => item.Id == claim.OperationId);
        var jobType = await job.Select(item => item.JobType).SingleOrDefaultAsync(cancellationToken);
        if (jobType is null)
        {
            return false;
        }
        // The background job handler registry matches job types case-insensitively.
        if (!string.Equals(jobType, FoundationNotificationEmailDeliveryJobPayload.JobType, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var payloadJson = await job.Where(item => item.JobType == jobType)
            .Select(item => item.PayloadJson).SingleOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return false;
        }

        FoundationNotificationEmailDeliveryJobPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<FoundationNotificationEmailDeliveryJobPayload>(payloadJson, JsonOptions);
        }
        catch (JsonException)
        {
            return false;
        }
        if (payload is null || !string.Equals(payload.ProducerKey, claim.ProducerKey, StringComparison.Ordinal))
        {
            return false;
        }

        var currentRecipient = await SqlFoundationNotificationEmailDeliveryResolver.ResolveAtAsync(
            db, payload.NotificationId, claim.ProducerKey, nowUtc, cancellationToken);
        return string.Equals(currentRecipient?.RecipientAddress, claim.RecipientAddress, StringComparison.Ordinal);
    }

    private async Task<FoundationOperationDeliveryProcessResult> RetryOrDeadLetterAsync(
        FoundationOperationDeliveryClaim claim,
        DateTime nowUtc,
        string failureCode,
        CancellationToken cancellationToken)
    {
        if (claim.AttemptCount < claim.MaxAttempts)
        {
            var retryAt = nowUtc.AddSeconds(ResolveRetryDelaySeconds(claim.AttemptCount));
            var updated = await FinalizeAsync(
                claim,
                nowUtc,
                FoundationOperationDeliveryState.RetryScheduled,
                failureCode,
                cancellationToken,
                retryAt);
            return new FoundationOperationDeliveryProcessResult(
                claim.OutboxItemId,
                updated ? FoundationOperationDeliveryState.RetryScheduled : FoundationOperationDeliveryState.Leased,
                claim.AttemptCount,
                updated ? failureCode : "LeaseLost");
        }

        return await FinalizeProcessAsync(
            claim,
            nowUtc,
            FoundationOperationDeliveryState.DeadLettered,
            failureCode,
            cancellationToken);
    }

    private async Task<FoundationOperationDeliveryProcessResult> FinalizeProcessAsync(
        FoundationOperationDeliveryClaim claim,
        DateTime nowUtc,
        FoundationOperationDeliveryState state,
        string failureCode,
        CancellationToken cancellationToken)
    {
        var updated = await FinalizeAsync(claim, nowUtc, state, failureCode, cancellationToken);
        return new FoundationOperationDeliveryProcessResult(
            claim.OutboxItemId,
            updated ? state : FoundationOperationDeliveryState.Leased,
            claim.AttemptCount,
            updated ? failureCode : "LeaseLost");
    }

    private async Task<bool> FinalizeAsync(
        FoundationOperationDeliveryClaim claim,
        DateTime nowUtc,
        FoundationOperationDeliveryState state,
        string? failureCode,
        CancellationToken cancellationToken,
        DateTime? nextAttemptAtUtc = null)
    {
        DateTime? completedAtUtc = state is FoundationOperationDeliveryState.Succeeded or
            FoundationOperationDeliveryState.DeadLettered or FoundationOperationDeliveryState.Suppressed
            ? nowUtc
            : null;
        if (db.Database.IsRelational())
        {
            var updated = await db.OperationDeliveryOutbox
                .Where(item => item.Id == claim.OutboxItemId &&
                    item.State == FoundationOperationDeliveryState.Leased &&
                    item.LeaseOwner == claim.WorkerId &&
                    item.LeaseToken == claim.LeaseToken &&
                    item.LeaseUntilUtc > nowUtc)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.State, state)
                    .SetProperty(item => item.LastFailureCode, failureCode)
                    .SetProperty(item => item.NextAttemptAtUtc, nextAttemptAtUtc)
                    .SetProperty(item => item.LeaseOwner, (string?)null)
                    .SetProperty(item => item.LeaseToken, (Guid?)null)
                    .SetProperty(item => item.LeaseUntilUtc, (DateTime?)null)
                    .SetProperty(item => item.UpdatedAtUtc, nowUtc)
                    .SetProperty(item => item.CompletedAtUtc, completedAtUtc), cancellationToken);
            return updated == 1;
        }

        var item = await db.OperationDeliveryOutbox.SingleOrDefaultAsync(item =>
            item.Id == claim.OutboxItemId &&
            item.State == FoundationOperationDeliveryState.Leased &&
            item.LeaseOwner == claim.WorkerId &&
            item.LeaseToken == claim.LeaseToken &&
            item.LeaseUntilUtc > nowUtc,
            cancellationToken);
        if (item is null)
        {
            return false;
        }

        item.State = state;
        item.LastFailureCode = failureCode;
        item.NextAttemptAtUtc = nextAttemptAtUtc;
        item.LeaseOwner = null;
        item.LeaseToken = null;
        item.LeaseUntilUtc = null;
        item.UpdatedAtUtc = nowUtc;
        item.CompletedAtUtc = completedAtUtc;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static FoundationOperationDeliveryClaim ToClaim(
        FoundationOperationDeliveryOutboxItem item,
        string workerId,
        Guid leaseToken)
    {
        if (item.Preference != BackgroundOperationDeliveryPreference.Email ||
            string.IsNullOrWhiteSpace(item.RecipientAddress) ||
            string.IsNullOrWhiteSpace(item.TemplateKey) ||
            item.TemplateVersion is null ||
            string.IsNullOrWhiteSpace(item.TemplateDataJson))
        {
            throw new InvalidOperationException("Only complete email delivery intents may be leased for dispatch.");
        }

        return new FoundationOperationDeliveryClaim(
            item.Id,
            item.BackgroundJobId,
            workerId,
            leaseToken,
            item.RecipientAddress,
            item.ProducerKey,
            item.TemplateKey,
            item.TemplateVersion.Value,
            item.TemplateDataJson,
            item.ActionReference,
            item.AttemptCount,
            item.MaxAttempts);
    }

    private static int ResolveRetryDelaySeconds(int attemptCount) =>
        RetryDelaysSeconds[Math.Clamp(attemptCount - 1, 0, RetryDelaysSeconds.Length - 1)];
}
