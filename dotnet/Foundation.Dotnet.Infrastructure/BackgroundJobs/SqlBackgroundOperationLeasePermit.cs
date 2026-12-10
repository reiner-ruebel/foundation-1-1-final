using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

internal sealed partial class SqlBackgroundOperationContext
{
    public async Task<BackgroundOperationLeasePermit> IssueLeasePermitAsync(
        BackgroundOperationLeasePermitRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.EnsureValid();
        using var guarded = CancellationTokenSource.CreateLinkedTokenSource(workerCancellationToken, cancellationToken);
        var token = guarded.Token;
        token.ThrowIfCancellationRequested();
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        // InMemory cannot establish the durable relational row fence required here.
        if (!db.Database.IsRelational()) throw new InvalidOperationException("operation-permit-relational-fence-required");
        var policy = scope.ServiceProvider.GetService<IBackgroundOperationPermitPolicy>()
            ?? throw new InvalidOperationException("operation-permit-policy-required");
        await using var transaction = await BeginTransactionIfRelationalAsync(db, token);
        var job = await RequireActiveLeaseAsync(db, allowCancellationRequested: false, token);
        if (job.CancellationRequestedAtUtc is not null || job.AttemptCount < 1) throw LostLease();

        // Read attribution from the held persisted row, never the caller's snapshot.
        var (attribution, invalidImpersonation) = SqlBackgroundJobStore.CreateExecutionContext(job);
        if (invalidImpersonation) throw new InvalidOperationException("operation-permit-attribution-rejected");
        attribution.EnsureValid();
        string intent = BackgroundOperationLeasePermit.ComputeIntentSha256(job.JobType, job.QueueName,
            job.PayloadType, job.PayloadJson, job.DeliveryPreference);
        var leaseDeadline = DateTime.SpecifyKind(job.LockedUntilUtc!.Value, DateTimeKind.Utc);
        var remaining = leaseDeadline - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero) throw LostLease();
        guarded.CancelAfter(remaining < BackgroundOperationLeasePermitRequest.MaximumLifetime
            ? remaining : BackgroundOperationLeasePermitRequest.MaximumLifetime);
        bool allowed = await policy.CanIssueAsync(new BackgroundOperationPermitAuthorizationRequest(
            job.Id, job.JobType, job.PayloadJson, attribution, request), token);
        token.ThrowIfCancellationRequested();
        if (!allowed) throw new UnauthorizedAccessException("operation-permit-authority-rejected");
        var issued = DateTime.UtcNow;
        if (leaseDeadline <= issued) throw LostLease();
        var expiry = issued + request.Lifetime;
        if (expiry > leaseDeadline) expiry = leaseDeadline;
        // Commit releases the row fence. Cancellation/reclaim after this point
        // must prevent the next bounded effect and reconcile any in-flight effect.
        await CommitAsync(transaction, token);
        token.ThrowIfCancellationRequested();
        if (DateTime.UtcNow >= expiry) throw LostLease();
        return new BackgroundOperationLeasePermit(job.Id, leaseToken, job.AttemptCount, intent,
            GetTerminalEffectKey(request.EffectName), request, issued, expiry);
    }
}
