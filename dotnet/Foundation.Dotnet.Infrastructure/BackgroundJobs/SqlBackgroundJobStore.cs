using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

public sealed class SqlBackgroundJobStore(
    IServiceScopeFactory scopeFactory,
    ILiveOperationStatusPublisher? liveStatusPublisher = null) : IBackgroundJobStore
{
    private readonly ILiveOperationStatusPublisher liveStatusPublisher =
        liveStatusPublisher ?? new NullLiveOperationStatusPublisher();

    public Task<BackgroundJobRuntimeItem?> ClaimNextAsync(
        string workerId,
        DateTime nowUtc,
        DateTime lockedUntilUtc,
        CancellationToken cancellationToken)
        => ClaimNextCoreAsync(null, workerId, nowUtc, lockedUntilUtc, cancellationToken);

    public Task<BackgroundJobRuntimeItem?> ClaimNextOfTypeAsync(
        string jobType, string workerId, DateTime nowUtc, DateTime lockedUntilUtc, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobType);
        return ClaimNextCoreAsync(jobType, workerId, nowUtc, lockedUntilUtc, cancellationToken);
    }

    private async Task<BackgroundJobRuntimeItem?> ClaimNextCoreAsync(
        string? jobType, string workerId, DateTime nowUtc, DateTime lockedUntilUtc, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();

        var candidate = await db.BackgroundJobs
            .ForType(jobType)
            .EligibleAt(nowUtc)
            .OrderByDescending(job => job.Priority)
            .ThenBy(job => job.ScheduledAtUtc)
            .ThenBy(job => job.Id)
            .Select(job => new { job.Id, job.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (candidate is null)
        {
            return null;
        }

        // A WorkerId is a configured label and can be shared by hosts. The
        // opaque claim token is the actual fence for this individual lease.
        var leaseToken = Guid.NewGuid();
        var updated = await db.BackgroundJobs
            .ForType(jobType)
            .EligibleAt(nowUtc)
            .Where(job => job.Id == candidate.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        job => job.Status,
                        job => job.Status == BackgroundJobStatus.CancellationRequested
                            ? BackgroundJobStatus.CancellationRequested
                            : BackgroundJobStatus.Running)
                    .SetProperty(job => job.LockedBy, workerId)
                    .SetProperty(job => job.LeaseToken, leaseToken)
                    .SetProperty(job => job.LockedUntilUtc, lockedUntilUtc)
                    .SetProperty(job => job.HeartbeatAtUtc, nowUtc)
                    .SetProperty(job => job.StartedAtUtc, job => job.StartedAtUtc ?? nowUtc)
                    .SetProperty(job => job.AttemptCount, job => job.AttemptCount + 1)
                    .SetProperty(job => job.UpdatedAtUtc, nowUtc),
                cancellationToken);

        if (updated == 0)
        {
            return null;
        }

        db.BackgroundJobEvents.Add(new BackgroundJobEvent
        {
            Id = Guid.NewGuid(),
            BackgroundJobId = candidate.Id,
            CreatedAtUtc = nowUtc,
            EventType = BackgroundJobEventTypes.StatusChanged,
            Severity = "Info",
            Message = $"Claimed by worker '{workerId}'.",
            StatusBefore = candidate.Status,
            StatusAfter = candidate.Status == BackgroundJobStatus.CancellationRequested
                ? BackgroundJobStatus.CancellationRequested
                : BackgroundJobStatus.Running
        });
        await db.SaveChangesAsync(cancellationToken);
        await PublishAfterCommitAsync(candidate.Id, LiveOperationStatusChangeKind.Claimed, cancellationToken);

        var claimed = await db.BackgroundJobs
            .AsNoTracking()
            .SingleOrDefaultAsync(
                job => job.Id == candidate.Id && job.LeaseToken == leaseToken,
                cancellationToken);
        if (claimed is null)
        {
            return null;
        }

        var (executionContext, hasInvalidImpersonationContext) = CreateExecutionContext(claimed);
        return new BackgroundJobRuntimeItem(
            claimed.Id,
            claimed.JobType,
            claimed.PayloadJson,
            claimed.PayloadType,
            claimed.AttemptCount,
            claimed.LeaseToken!.Value,
            claimed.DeliveryPreference,
            executionContext,
            hasInvalidImpersonationContext);
    }

    public async Task<bool> HeartbeatAsync(
        Guid jobId,
        string workerId,
        Guid leaseToken,
        DateTime nowUtc,
        DateTime lockedUntilUtc,
        bool writeEvent,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();

        var updated = await db.BackgroundJobs
            .Where(job => job.Id == jobId &&
                          job.Status == BackgroundJobStatus.Running &&
                          job.LockedBy == workerId &&
                          job.LeaseToken == leaseToken &&
                          job.LockedUntilUtc != null &&
                          job.LockedUntilUtc > nowUtc)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.HeartbeatAtUtc, nowUtc)
                    .SetProperty(job => job.LockedUntilUtc, lockedUntilUtc)
                    .SetProperty(job => job.UpdatedAtUtc, nowUtc),
                cancellationToken);

        if (updated == 0)
        {
            return false;
        }

        if (writeEvent)
        {
            db.BackgroundJobEvents.Add(new BackgroundJobEvent
            {
                Id = Guid.NewGuid(),
                BackgroundJobId = jobId,
                CreatedAtUtc = nowUtc,
                EventType = BackgroundJobEventTypes.Heartbeat,
                Severity = "Info",
                Message = $"Heartbeat from worker '{workerId}'.",
                StatusAfter = BackgroundJobStatus.Running
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public async Task<bool> MarkSucceededAsync(
        Guid jobId,
        string workerId,
        Guid leaseToken,
        BackgroundJobResult? result,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        await using var transaction = await BeginTransactionIfRelationalAsync(db, cancellationToken);
        if (!await AcquireFencedWriteAsync(db, jobId, workerId, leaseToken, nowUtc, cancellationToken))
        {
            return false;
        }

        var job = await LoadLockedJobAsync(db, jobId, workerId, leaseToken, nowUtc, cancellationToken);
        if (job is null)
        {
            return false;
        }

        var terminalEffectCommitted = await db.BackgroundJobTerminalEffects
            .AnyAsync(
                effect => effect.BackgroundJobId == jobId &&
                          effect.State == BackgroundOperationTerminalEffectState.Completed,
                cancellationToken);
        if (job.Status == BackgroundJobStatus.CancellationRequested && !terminalEffectCommitted)
        {
            MarkCancelled(db, job, nowUtc);
            await db.SaveChangesAsync(cancellationToken);
            await CommitAsync(transaction, cancellationToken);
            await PublishAfterCommitAsync(jobId, LiveOperationStatusChangeKind.Cancelled, cancellationToken);
            return true;
        }

        var statusBeforeSuccess = job.Status;
        job.Status = BackgroundJobStatus.Succeeded;
        job.CompletedAtUtc = nowUtc;
        ClearLock(job);
        job.ResultArtifactId = result?.ResultArtifactId;
        job.ResultArtifactType = Truncate(result?.ResultArtifactType, 128);
        job.ResultSummaryJson = result?.ResultSummaryJson;
        job.UpdatedAtUtc = nowUtc;
        AddEvent(db, jobId, nowUtc, BackgroundJobEventTypes.Succeeded, "Info", "Job succeeded.", statusBeforeSuccess, BackgroundJobStatus.Succeeded);
        await db.SaveChangesAsync(cancellationToken);
        await CommitAsync(transaction, cancellationToken);
        await PublishAfterCommitAsync(jobId, LiveOperationStatusChangeKind.Succeeded, cancellationToken);
        return true;
    }

    public async Task<bool> MarkFailedAsync(
        Guid jobId,
        string workerId,
        Guid leaseToken,
        Exception exception,
        bool storeStackTrace,
        int[] retryDelaysSeconds,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        await using var transaction = await BeginTransactionIfRelationalAsync(db, cancellationToken);
        if (!await AcquireFencedWriteAsync(db, jobId, workerId, leaseToken, nowUtc, cancellationToken))
        {
            return false;
        }

        var job = await LoadLockedJobAsync(db, jobId, workerId, leaseToken, nowUtc, cancellationToken);
        if (job is null)
        {
            return false;
        }

        var terminalEffectCommitted = await db.BackgroundJobTerminalEffects
            .AnyAsync(
                effect => effect.BackgroundJobId == jobId &&
                          effect.State == BackgroundOperationTerminalEffectState.Completed,
                cancellationToken);
        if (job.Status == BackgroundJobStatus.CancellationRequested && !terminalEffectCommitted)
        {
            MarkCancelled(db, job, nowUtc);
            await db.SaveChangesAsync(cancellationToken);
            await CommitAsync(transaction, cancellationToken);
            await PublishAfterCommitAsync(jobId, LiveOperationStatusChangeKind.Cancelled, cancellationToken);
            return true;
        }

        var statusBeforeFailure = job.Status;
        job.LastErrorType = Truncate(exception.GetType().FullName, 512);
        job.LastErrorMessage = Truncate(exception.Message, 2048);
        job.LastErrorStackTrace = storeStackTrace ? exception.ToString() : null;
        job.UpdatedAtUtc = nowUtc;

        db.BackgroundJobEvents.Add(new BackgroundJobEvent
        {
            Id = Guid.NewGuid(),
            BackgroundJobId = jobId,
            CreatedAtUtc = nowUtc,
            EventType = BackgroundJobEventTypes.Error,
            Severity = "Error",
            // Detailed exception data remains on the diagnostic record. The
            // owner-safe projection never exposes it as normal history.
            Message = "Operation failed; see authorized diagnostics.",
            StatusBefore = statusBeforeFailure,
            StatusAfter = BackgroundJobStatus.Failed,
            ExceptionType = job.LastErrorType,
            ExceptionMessage = job.LastErrorMessage,
            ExceptionStackTrace = job.LastErrorStackTrace
        });

        if (job.AttemptCount < job.MaxAttempts)
        {
            var delaySeconds = ResolveRetryDelaySeconds(job.AttemptCount, retryDelaysSeconds);
            job.Status = BackgroundJobStatus.RetryScheduled;
            job.NextAttemptAtUtc = nowUtc.AddSeconds(delaySeconds);
            ClearLock(job);
            AddEvent(
                db,
                jobId,
                nowUtc,
                BackgroundJobEventTypes.RetryScheduled,
                "Warning",
                $"Retry scheduled in {delaySeconds} seconds.",
                BackgroundJobStatus.Failed,
                BackgroundJobStatus.RetryScheduled);
        }
        else if (!terminalEffectCommitted)
        {
            job.Status = BackgroundJobStatus.DeadLettered;
            job.CompletedAtUtc = nowUtc;
            ClearLock(job);
            AddEvent(
                db,
                jobId,
                nowUtc,
                BackgroundJobEventTypes.DeadLettered,
                "Error",
                "Job attempts exhausted.",
                BackgroundJobStatus.Failed,
                BackgroundJobStatus.DeadLettered);
        }
        else
        {
            var statusBeforeSuccess = job.Status;
            job.Status = BackgroundJobStatus.Succeeded;
            job.CompletedAtUtc = nowUtc;
            ClearLock(job);
            AddEvent(
                db,
                jobId,
                nowUtc,
                BackgroundJobEventTypes.Succeeded,
                "Warning",
                "Job committed its terminal effect; bounded post-effect follow-up attempts were exhausted.",
                statusBeforeSuccess,
                BackgroundJobStatus.Succeeded);
        }

        await db.SaveChangesAsync(cancellationToken);
        await CommitAsync(transaction, cancellationToken);
        await PublishAfterCommitAsync(
            jobId,
            job.Status == BackgroundJobStatus.RetryScheduled
                ? LiveOperationStatusChangeKind.RetryScheduled
                : job.Status == BackgroundJobStatus.Succeeded
                    ? LiveOperationStatusChangeKind.Succeeded
                    : LiveOperationStatusChangeKind.DeadLettered,
            cancellationToken);
        return true;
    }

    public async Task<bool> MarkCancelledAsync(
        Guid jobId,
        string workerId,
        Guid leaseToken,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        await using var transaction = await BeginTransactionIfRelationalAsync(db, cancellationToken);
        if (!await AcquireFencedWriteAsync(db, jobId, workerId, leaseToken, nowUtc, cancellationToken))
        {
            return false;
        }

        var job = await LoadLockedJobAsync(db, jobId, workerId, leaseToken, nowUtc, cancellationToken);
        if (job is null)
        {
            return false;
        }

        var terminalEffectCommitted = await db.BackgroundJobTerminalEffects
            .AnyAsync(
                effect => effect.BackgroundJobId == jobId &&
                          effect.State == BackgroundOperationTerminalEffectState.Completed,
                cancellationToken);
        if (terminalEffectCommitted)
        {
            var statusBeforeSuccess = job.Status;
            job.Status = BackgroundJobStatus.Succeeded;
            job.CompletedAtUtc = nowUtc;
            ClearLock(job);
            AddEvent(
                db,
                jobId,
                nowUtc,
                BackgroundJobEventTypes.Succeeded,
                "Info",
                "Job succeeded because its terminal effect was already committed.",
                statusBeforeSuccess,
                BackgroundJobStatus.Succeeded);
        }
        else
        {
            MarkCancelled(db, job, nowUtc);
        }
        await db.SaveChangesAsync(cancellationToken);
        await CommitAsync(transaction, cancellationToken);
        await PublishAfterCommitAsync(
            jobId,
            terminalEffectCommitted ? LiveOperationStatusChangeKind.Succeeded : LiveOperationStatusChangeKind.Cancelled,
            cancellationToken);
        return true;
    }

    public async Task<bool> IsCancellationRequestedAsync(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        return await db.BackgroundJobs
            .AnyAsync(job => job.Id == jobId && job.Status == BackgroundJobStatus.CancellationRequested, cancellationToken);
    }

    public IJobReporter CreateReporter(Guid jobId) =>
        new SqlJobReporter(scopeFactory, jobId, liveStatusPublisher);

    public IBackgroundOperationContext CreateOperationContext(
        BackgroundJobRuntimeItem job,
        string workerId,
        CancellationToken cancellationToken) =>
        new SqlBackgroundOperationContext(
            scopeFactory,
            job.Id,
            workerId,
            job.LeaseToken,
            job.DeliveryPreference,
            job.ExecutionContext,
            cancellationToken,
            liveStatusPublisher);

    internal static (FoundationExecutionContextSnapshot Snapshot, bool HasInvalidImpersonationContext)
        CreateExecutionContext(BackgroundJob job)
    {
        FoundationImpersonationContextDto? impersonation = null;
        var hasInvalidImpersonationContext = false;
        if (job.ImpersonationSessionId is { } impersonationSessionId)
        {
            if (!Guid.TryParse(job.OriginalActorUserId, out var actorUserId) ||
                !Guid.TryParse(job.EffectiveSubjectUserId, out var effectiveUserId) ||
                job.ImpersonationStartedAtUtc is not { } startedAtUtc ||
                job.ImpersonationAbsoluteExpiresAtUtc is not { } absoluteExpiresAtUtc ||
                string.IsNullOrWhiteSpace(job.ImpersonationStartReason))
            {
                hasInvalidImpersonationContext = true;
            }
            else
            {
                impersonation = new FoundationImpersonationContextDto(
                    actorUserId,
                    effectiveUserId,
                    impersonationSessionId,
                    DateTime.SpecifyKind(startedAtUtc, DateTimeKind.Utc),
                    DateTime.SpecifyKind(absoluteExpiresAtUtc, DateTimeKind.Utc),
                    job.ImpersonationStartReason,
                    null,
                    job.ImpersonationCorrelationId);
            }
        }
        else if (job.OriginalActorUserId is not null ||
                 job.EffectiveSubjectUserId is not null ||
                 job.ImpersonationStartedAtUtc is not null ||
                 job.ImpersonationAbsoluteExpiresAtUtc is not null ||
                 job.ImpersonationStartReason is not null ||
                 job.ImpersonationCorrelationId is not null)
        {
            hasInvalidImpersonationContext = true;
        }

        return (
            new FoundationExecutionContextSnapshot(
                job.CorrelationId,
                job.TraceId,
                job.RequestId,
                job.CreatedByUserId,
                job.CreatedByUserName,
                job.CreatedByCompanyId,
                job.CreatedByCompanyName,
                impersonation),
            hasInvalidImpersonationContext);
    }

    private static async Task<BackgroundJob?> LoadLockedJobAsync(
        FoundationDbContext db,
        Guid jobId,
        string workerId,
        Guid leaseToken,
        DateTime nowUtc,
        CancellationToken cancellationToken) =>
        await db.BackgroundJobs
            .FirstOrDefaultAsync(
                job => job.Id == jobId &&
                       job.LockedBy == workerId &&
                       job.LeaseToken == leaseToken &&
                       job.LockedUntilUtc != null &&
                       job.LockedUntilUtc > nowUtc &&
                       (job.Status == BackgroundJobStatus.Running ||
                        job.Status == BackgroundJobStatus.CancellationRequested),
                cancellationToken);

    private static async Task<bool> AcquireFencedWriteAsync(
        FoundationDbContext db,
        Guid jobId,
        string workerId,
        Guid leaseToken,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (!db.Database.IsRelational())
        {
            return true;
        }

        // This conditional no-op update takes the job row inside the current
        // transaction. A reclaim cannot interleave after the active-lease
        // predicate was evaluated and before the terminal write is saved.
        var updated = await db.BackgroundJobs
            .Where(job => job.Id == jobId &&
                          job.LockedBy == workerId &&
                          job.LeaseToken == leaseToken &&
                          job.LockedUntilUtc != null &&
                          job.LockedUntilUtc > nowUtc &&
                          (job.Status == BackgroundJobStatus.Running ||
                           job.Status == BackgroundJobStatus.CancellationRequested))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(job => job.UpdatedAtUtc, job => job.UpdatedAtUtc),
                cancellationToken);
        return updated == 1;
    }

    private static async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        FoundationDbContext db,
        CancellationToken cancellationToken) =>
        db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

    private static Task CommitAsync(IDbContextTransaction? transaction, CancellationToken cancellationToken) =>
        transaction is null ? Task.CompletedTask : transaction.CommitAsync(cancellationToken);

    private static void AddEvent(
        FoundationDbContext db,
        Guid jobId,
        DateTime nowUtc,
        string eventType,
        string severity,
        string message,
        BackgroundJobStatus? before,
        BackgroundJobStatus? after)
    {
        db.BackgroundJobEvents.Add(new BackgroundJobEvent
        {
            Id = Guid.NewGuid(),
            BackgroundJobId = jobId,
            CreatedAtUtc = nowUtc,
            EventType = eventType,
            Severity = severity,
            Message = message,
            StatusBefore = before,
            StatusAfter = after
        });
    }

    private static void ClearLock(BackgroundJob job)
    {
        job.LockedBy = null;
        job.LeaseToken = null;
        job.LockedUntilUtc = null;
        job.HeartbeatAtUtc = null;
    }

    private static void MarkCancelled(FoundationDbContext db, BackgroundJob job, DateTime nowUtc)
    {
        var before = job.Status;
        job.Status = BackgroundJobStatus.Cancelled;
        job.CompletedAtUtc = nowUtc;
        ClearLock(job);
        job.UpdatedAtUtc = nowUtc;
        AddEvent(
            db,
            job.Id,
            nowUtc,
            BackgroundJobEventTypes.Cancelled,
            "Warning",
            "Job cancelled.",
            before,
            BackgroundJobStatus.Cancelled);
    }

    private static int ResolveRetryDelaySeconds(int attemptCount, int[] retryDelaysSeconds)
    {
        if (retryDelaysSeconds.Length == 0)
        {
            return 60;
        }

        var index = Math.Clamp(attemptCount - 1, 0, retryDelaysSeconds.Length - 1);
        return Math.Max(1, retryDelaysSeconds[index]);
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value[..maxLength];
    }

    private async Task PublishAfterCommitAsync(
        Guid operationId,
        LiveOperationStatusChangeKind changeKind,
        CancellationToken cancellationToken)
    {
        try
        {
            await liveStatusPublisher.PublishAsync(operationId, changeKind, cancellationToken);
        }
        catch
        {
            // Status writes are already committed. A SignalR failure must not
            // delay, roll back, or falsify the durable operation state.
        }
    }
}
