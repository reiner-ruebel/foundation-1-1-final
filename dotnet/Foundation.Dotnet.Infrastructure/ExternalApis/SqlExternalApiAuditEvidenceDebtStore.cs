using Foundation.Dotnet.Application.ExternalApis;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.ExternalApis;

internal sealed class SqlExternalApiAuditEvidenceDebtStore(
    FoundationDbContext db,
    TimeProvider timeProvider) : IExternalApiAuditEvidenceDebtStore
{
    private const int MaximumCleanupRecords = 1000;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ExternalApiAuditAttemptPreparer preparer = new();

    public async Task EnqueueAsync(
        ExternalApiAuditEvidenceDebtEnqueueRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ExternalApiAuditEvidenceDebtPolicy.ValidateEnqueue(
            request.Id,
            request.PreparedAttempt.Id,
            request.MaximumAttempts,
            request.FirstRetryDelay,
            request.FailureCode);

        var payload = JsonSerializer.Serialize(request.PreparedAttempt.ToRedactedDebtPayload(), JsonOptions);
        var payloadSha256 = Sha256(payload);
        var existing = await db.ExternalApiAuditEvidenceDebts
            .SingleOrDefaultAsync(item => item.Id == request.Id || item.AuditAttemptId == request.PreparedAttempt.Id, cancellationToken);
        if (existing is not null)
        {
            EnsureIdentical(existing, request, payloadSha256);
            return;
        }

        var nowUtc = UtcNow();
        db.ExternalApiAuditEvidenceDebts.Add(new FoundationExternalApiAuditEvidenceDebt
        {
            Id = request.Id,
            AuditAttemptId = request.PreparedAttempt.Id,
            PreparedAttemptJson = payload,
            PreparedAttemptSha256 = payloadSha256,
            CurrentPayloadSha256 = payloadSha256,
            RequestPayloadExpiresAtUtc = request.PreparedAttempt.ToRedactedDebtPayload().RequestBody.PayloadExpiresAtUtc,
            ResponsePayloadExpiresAtUtc = request.PreparedAttempt.ToRedactedDebtPayload().ResponseBody.PayloadExpiresAtUtc,
            State = ExternalApiAuditEvidenceDebtState.Pending,
            AttemptCount = 0,
            MaximumAttempts = request.MaximumAttempts,
            InitialRetryDelayTicks = request.FirstRetryDelay.Ticks,
            NextAttemptAtUtc = nowUtc.Add(request.FirstRetryDelay),
            FailureCode = request.FailureCode,
            InitialFailureCode = request.FailureCode,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            existing = await db.ExternalApiAuditEvidenceDebts
                .SingleOrDefaultAsync(item => item.Id == request.Id || item.AuditAttemptId == request.PreparedAttempt.Id, cancellationToken);
            if (existing is null)
            {
                throw;
            }

            EnsureIdentical(existing, request, payloadSha256);
        }
    }

    public async Task<ExternalApiAuditEvidenceDebtClaim?> ClaimNextAsync(
        string workerId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        ExternalApiAuditEvidenceDebtPolicy.ValidateClaim(workerId, leaseDuration);
        var normalizedWorkerId = workerId.Trim();
        var nowUtc = UtcNow();

        for (var claimAttempt = 0; claimAttempt < 3; claimAttempt++)
        {
            var candidate = await db.ExternalApiAuditEvidenceDebts
                .OrderBy(item => item.NextAttemptAtUtc)
                .ThenBy(item => item.CreatedAtUtc)
                .FirstOrDefaultAsync(item =>
                    (item.State == ExternalApiAuditEvidenceDebtState.Pending ||
                     item.State == ExternalApiAuditEvidenceDebtState.Retrying) &&
                    item.MaximumAttempts >= 1 &&
                    item.MaximumAttempts <= ExternalApiAuditEvidenceDebtPolicy.MaximumAttempts &&
                    item.AttemptCount >= 0 &&
                    item.AttemptCount <= item.MaximumAttempts &&
                    ((item.AttemptCount < item.MaximumAttempts &&
                      item.NextAttemptAtUtc <= nowUtc &&
                      (item.LeaseToken == null || item.LeaseExpiresAtUtc <= nowUtc)) ||
                     (item.AttemptCount == item.MaximumAttempts &&
                      item.LeaseToken != null &&
                      item.LeaseExpiresAtUtc <= nowUtc)),
                    cancellationToken);
            if (candidate is null)
            {
                return null;
            }

            var leaseToken = Guid.NewGuid();
            var leaseExpiresAtUtc = nowUtc.Add(leaseDuration);
            var requiresPermanentGap = candidate.AttemptCount == candidate.MaximumAttempts;
            if (db.Database.IsRelational())
            {
                var claimable = db.ExternalApiAuditEvidenceDebts
                    .Where(item => item.Id == candidate.Id &&
                        (item.State == ExternalApiAuditEvidenceDebtState.Pending ||
                         item.State == ExternalApiAuditEvidenceDebtState.Retrying) &&
                        item.MaximumAttempts >= 1 &&
                        item.MaximumAttempts <= ExternalApiAuditEvidenceDebtPolicy.MaximumAttempts &&
                        item.AttemptCount >= 0);
                claimable = requiresPermanentGap
                    ? claimable.Where(item =>
                        item.AttemptCount == item.MaximumAttempts &&
                        item.LeaseToken != null &&
                        item.LeaseExpiresAtUtc <= nowUtc)
                    : claimable.Where(item =>
                        item.AttemptCount < item.MaximumAttempts &&
                        item.NextAttemptAtUtc <= nowUtc &&
                        (item.LeaseToken == null || item.LeaseExpiresAtUtc <= nowUtc));
                var updated = await claimable
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(item => item.State, ExternalApiAuditEvidenceDebtState.Retrying)
                        .SetProperty(
                            item => item.AttemptCount,
                            item => requiresPermanentGap ? item.AttemptCount : item.AttemptCount + 1)
                        .SetProperty(item => item.LeaseOwner, normalizedWorkerId)
                        .SetProperty(item => item.LeaseToken, leaseToken)
                        .SetProperty(item => item.LeaseExpiresAtUtc, leaseExpiresAtUtc)
                        .SetProperty(item => item.UpdatedAtUtc, nowUtc), cancellationToken);
                if (updated != 1)
                {
                    db.ChangeTracker.Clear();
                    continue;
                }

                db.ChangeTracker.Clear();
                candidate = await db.ExternalApiAuditEvidenceDebts
                    .AsNoTracking()
                    .SingleAsync(item => item.Id == candidate.Id && item.LeaseToken == leaseToken, cancellationToken);
            }
            else
            {
                candidate.State = ExternalApiAuditEvidenceDebtState.Retrying;
                if (!requiresPermanentGap)
                {
                    candidate.AttemptCount++;
                }
                candidate.LeaseOwner = normalizedWorkerId;
                candidate.LeaseToken = leaseToken;
                candidate.LeaseExpiresAtUtc = leaseExpiresAtUtc;
                candidate.UpdatedAtUtc = nowUtc;
                await db.SaveChangesAsync(cancellationToken);
            }

            return Claim(candidate, leaseToken, requiresPermanentGap);
        }

        return null;
    }

    public async Task<int> ExpirePayloadsAsync(
        int maximumRecords,
        CancellationToken cancellationToken = default)
    {
        if (maximumRecords is < 1 or > MaximumCleanupRecords)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumRecords));
        }

        var nowUtc = UtcNow();
        var candidates = await db.ExternalApiAuditEvidenceDebts
            .Where(item =>
                item.PreparedAttemptJson != null &&
                (item.State == ExternalApiAuditEvidenceDebtState.Pending ||
                 item.State == ExternalApiAuditEvidenceDebtState.Retrying) &&
                ((item.RequestPayloadSuppressedAtUtc == null &&
                  item.RequestPayloadExpiresAtUtc <= nowUtc) ||
                 (item.ResponsePayloadSuppressedAtUtc == null &&
                  item.ResponsePayloadExpiresAtUtc <= nowUtc)))
            .OrderBy(item => item.RequestPayloadExpiresAtUtc ?? item.ResponsePayloadExpiresAtUtc)
            .ThenBy(item => item.Id)
            .Take(maximumRecords)
            .ToListAsync(cancellationToken);

        foreach (var item in candidates)
        {
            var payload = item.PreparedAttemptJson
                ?? throw new InvalidOperationException("Active audit evidence debt requires a payload.");
            if (!string.Equals(Sha256(payload), item.CurrentPayloadSha256, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Persisted audit evidence debt payload digest is invalid.");
            }

            var model = JsonSerializer.Deserialize<ExternalApiAuditAttemptWriteModel>(payload, JsonOptions)
                ?? throw new InvalidOperationException("Persisted audit evidence debt payload is invalid.");
            var suppressed = SuppressExpiredPayloads(model, nowUtc);
            SqlExternalApiAuditAttemptStore.Validate(suppressed, nowUtc);
            var safePayload = JsonSerializer.Serialize(suppressed, JsonOptions);
            item.PreparedAttemptJson = safePayload;
            item.CurrentPayloadSha256 = Sha256(safePayload);
            if (item.RequestPayloadSuppressedAtUtc is null && item.RequestPayloadExpiresAtUtc <= nowUtc)
            {
                item.RequestPayloadSuppressedAtUtc = nowUtc;
            }

            if (item.ResponsePayloadSuppressedAtUtc is null && item.ResponsePayloadExpiresAtUtc <= nowUtc)
            {
                item.ResponsePayloadSuppressedAtUtc = nowUtc;
            }

            item.UpdatedAtUtc = nowUtc;
        }

        if (candidates.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return candidates.Count;
    }

    public Task MarkRetryAsync(
        Guid id,
        Guid leaseToken,
        ExternalApiAuditDebtFailureCode failureCode,
        TimeSpan retryDelay,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(id, leaseToken, failureCode, retryDelay, ExternalApiAuditEvidenceDebtState.Retrying, cancellationToken);

    public Task MarkRecoveredAsync(
        Guid id,
        Guid leaseToken,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(id, leaseToken, failureCode: null, retryDelay: null, ExternalApiAuditEvidenceDebtState.Recovered, cancellationToken);

    public Task MarkPermanentGapAsync(
        Guid id,
        Guid leaseToken,
        ExternalApiAuditDebtFailureCode failureCode,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(id, leaseToken, failureCode, retryDelay: null, ExternalApiAuditEvidenceDebtState.PermanentGap, cancellationToken);

    private async Task TransitionAsync(
        Guid id,
        Guid leaseToken,
        ExternalApiAuditDebtFailureCode? failureCode,
        TimeSpan? retryDelay,
        ExternalApiAuditEvidenceDebtState targetState,
        CancellationToken cancellationToken)
    {
        if (id == Guid.Empty || leaseToken == Guid.Empty ||
            (failureCode is not null && !Enum.IsDefined(failureCode.Value)))
        {
            throw new ArgumentException("Audit evidence debt transition values are invalid.", nameof(id));
        }

        var nowUtc = UtcNow();
        var query = db.ExternalApiAuditEvidenceDebts.Where(candidate =>
            candidate.Id == id &&
            candidate.State == ExternalApiAuditEvidenceDebtState.Retrying &&
            candidate.LeaseToken == leaseToken &&
            candidate.LeaseExpiresAtUtc > nowUtc);
        var item = await query.AsNoTracking().SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("Audit evidence debt lease is stale or invalid.");

        if (!ExternalApiAuditEvidenceDebtPolicy.CanTransition(item.State, targetState))
        {
            throw new InvalidOperationException("Audit evidence debt transition is invalid.");
        }

        DateTime? nextAttemptAtUtc = null;
        if (targetState == ExternalApiAuditEvidenceDebtState.Retrying)
        {
            if (failureCode is null || retryDelay is null)
            {
                throw new InvalidOperationException("Retry transition requires a closed failure and delay.");
            }

            ExternalApiAuditEvidenceDebtPolicy.ValidateRetry(item.AttemptCount, item.MaximumAttempts, retryDelay.Value);
            nextAttemptAtUtc = nowUtc.Add(retryDelay.Value);
        }
        else if (targetState == ExternalApiAuditEvidenceDebtState.PermanentGap)
        {
            if (failureCode is null)
            {
                throw new InvalidOperationException("Permanent-gap transition requires a closed failure.");
            }

            ExternalApiAuditEvidenceDebtPolicy.ValidatePermanentGap(item.AttemptCount, item.MaximumAttempts);
        }

        if (db.Database.IsRelational())
        {
            var updated = targetState switch
            {
                ExternalApiAuditEvidenceDebtState.Retrying => await query.ExecuteUpdateAsync(setters => setters
                    .SetProperty(candidate => candidate.State, ExternalApiAuditEvidenceDebtState.Retrying)
                    .SetProperty(candidate => candidate.FailureCode, failureCode!.Value)
                    .SetProperty(candidate => candidate.NextAttemptAtUtc, nextAttemptAtUtc!.Value)
                    .SetProperty(candidate => candidate.LeaseOwner, (string?)null)
                    .SetProperty(candidate => candidate.LeaseToken, (Guid?)null)
                    .SetProperty(candidate => candidate.LeaseExpiresAtUtc, (DateTime?)null)
                    .SetProperty(candidate => candidate.UpdatedAtUtc, nowUtc), cancellationToken),
                ExternalApiAuditEvidenceDebtState.Recovered => await query.ExecuteUpdateAsync(setters => setters
                    .SetProperty(candidate => candidate.State, ExternalApiAuditEvidenceDebtState.Recovered)
                    .SetProperty(candidate => candidate.PreparedAttemptJson, (string?)null)
                    .SetProperty(candidate => candidate.LeaseOwner, (string?)null)
                    .SetProperty(candidate => candidate.LeaseToken, (Guid?)null)
                    .SetProperty(candidate => candidate.LeaseExpiresAtUtc, (DateTime?)null)
                    .SetProperty(candidate => candidate.UpdatedAtUtc, nowUtc)
                    .SetProperty(candidate => candidate.CompletedAtUtc, nowUtc), cancellationToken),
                ExternalApiAuditEvidenceDebtState.PermanentGap => await query.ExecuteUpdateAsync(setters => setters
                    .SetProperty(candidate => candidate.State, ExternalApiAuditEvidenceDebtState.PermanentGap)
                    .SetProperty(candidate => candidate.FailureCode, failureCode!.Value)
                    .SetProperty(candidate => candidate.PreparedAttemptJson, (string?)null)
                    .SetProperty(candidate => candidate.LeaseOwner, (string?)null)
                    .SetProperty(candidate => candidate.LeaseToken, (Guid?)null)
                    .SetProperty(candidate => candidate.LeaseExpiresAtUtc, (DateTime?)null)
                    .SetProperty(candidate => candidate.UpdatedAtUtc, nowUtc)
                    .SetProperty(candidate => candidate.CompletedAtUtc, nowUtc), cancellationToken),
                _ => throw new InvalidOperationException("Audit evidence debt target state is invalid.")
            };
            if (updated != 1)
            {
                throw new InvalidOperationException("Audit evidence debt lease was lost before transition.");
            }

            db.ChangeTracker.Clear();
            return;
        }

        var tracked = await query.SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("Audit evidence debt lease was lost before transition.");
        tracked.State = targetState;
        tracked.NextAttemptAtUtc = nextAttemptAtUtc ?? tracked.NextAttemptAtUtc;
        if (failureCode is not null)
        {
            tracked.FailureCode = failureCode.Value;
        }

        if (targetState is ExternalApiAuditEvidenceDebtState.Recovered or ExternalApiAuditEvidenceDebtState.PermanentGap)
        {
            tracked.PreparedAttemptJson = null;
            tracked.CompletedAtUtc = nowUtc;
        }

        tracked.LeaseOwner = null;
        tracked.LeaseToken = null;
        tracked.LeaseExpiresAtUtc = null;
        tracked.UpdatedAtUtc = nowUtc;
        await db.SaveChangesAsync(cancellationToken);
    }

    private ExternalApiAuditEvidenceDebtClaim Claim(
        FoundationExternalApiAuditEvidenceDebt item,
        Guid leaseToken,
        bool requiresPermanentGap)
    {
        var payload = item.PreparedAttemptJson
            ?? throw new InvalidOperationException("Terminal audit evidence debt cannot be claimed.");
        if (!string.Equals(Sha256(payload), item.CurrentPayloadSha256, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Persisted audit evidence debt payload digest is invalid.");
        }

        var model = JsonSerializer.Deserialize<ExternalApiAuditAttemptWriteModel>(payload, JsonOptions)
            ?? throw new InvalidOperationException("Persisted audit evidence debt payload is invalid.");
        var nowUtc = UtcNow();
        var prepared = preparer.Rehydrate(SuppressExpiredPayloads(model, nowUtc), nowUtc);
        return new ExternalApiAuditEvidenceDebtClaim(
            item.Id,
            prepared,
            item.State,
            item.AttemptCount,
            item.MaximumAttempts,
            leaseToken,
            item.LeaseExpiresAtUtc ?? throw new InvalidOperationException("Claimed debt requires a lease expiry."),
            item.FailureCode,
            requiresPermanentGap);
    }

    private static void EnsureIdentical(
        FoundationExternalApiAuditEvidenceDebt existing,
        ExternalApiAuditEvidenceDebtEnqueueRequest request,
        string payloadSha256)
    {
        if (existing.PreparedAttemptJson is not null &&
            !string.Equals(
                Sha256(existing.PreparedAttemptJson),
                existing.CurrentPayloadSha256,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Persisted audit evidence debt payload digest is invalid.");
        }

        if (existing.Id != request.Id ||
            existing.AuditAttemptId != request.PreparedAttempt.Id ||
            existing.MaximumAttempts != request.MaximumAttempts ||
            existing.InitialRetryDelayTicks != request.FirstRetryDelay.Ticks ||
            existing.InitialFailureCode != request.FailureCode ||
            !string.Equals(existing.PreparedAttemptSha256, payloadSha256, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Audit evidence debt identity conflicts with an existing item.");
        }
    }

    private DateTime UtcNow() => timeProvider.GetUtcNow().UtcDateTime;

    private static ExternalApiAuditAttemptWriteModel SuppressExpiredPayloads(
        ExternalApiAuditAttemptWriteModel model,
        DateTime nowUtc) =>
        new()
        {
            Id = model.Id,
            LogicalCallId = model.LogicalCallId,
            BusinessCorrelationId = model.BusinessCorrelationId,
            AttemptOrdinal = model.AttemptOrdinal,
            ProviderName = model.ProviderName,
            EndpointName = model.EndpointName,
            AuditManifestVersion = model.AuditManifestVersion,
            HttpMethod = model.HttpMethod,
            Scheme = model.Scheme,
            Host = model.Host,
            Path = model.Path,
            QueryNamesJson = model.QueryNamesJson,
            StartedAtUtc = model.StartedAtUtc,
            CompletedAtUtc = model.CompletedAtUtc,
            DurationMs = model.DurationMs,
            Outcome = model.Outcome,
            StatusCode = model.StatusCode,
            ErrorCode = model.ErrorCode,
            RequestHeadersJson = model.RequestHeadersJson,
            ResponseHeadersJson = model.ResponseHeadersJson,
            RequestBody = SuppressExpiredPayload(model.RequestBody, nowUtc),
            ResponseBody = SuppressExpiredPayload(model.ResponseBody, nowUtc),
            CreatedAtUtc = model.CreatedAtUtc
        };

    private static ExternalApiAuditBodyEvidence SuppressExpiredPayload(
        ExternalApiAuditBodyEvidence body,
        DateTime nowUtc) =>
        body.Content is not null && body.PayloadExpiresAtUtc <= nowUtc
            ? body with { Content = null }
            : body;

    private static string Sha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
