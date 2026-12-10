using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

public sealed class SqlBackgroundJobQueryService(
    FoundationDbContext db,
    ILiveOperationStatusPublisher? liveStatusPublisher = null,
    IOptionsMonitor<FoundationBackgroundJobOptions>? options = null,
    IEnumerable<JobTypeDispatcherRegistration>? typedDispatchers = null) :
    IBackgroundJobQueryService,
    IBackgroundJobStatusBatchQueryService,
    IBackgroundOperationQueryService
{
    private const int MaxTake = 250;
    private readonly ILiveOperationStatusPublisher liveStatusPublisher =
        liveStatusPublisher ?? new NullLiveOperationStatusPublisher();

    public Task<int?> GetQueuePositionAsync(Guid id, string jobType, string ownerUserId, CancellationToken cancellationToken)
    {
        var general = options?.CurrentValue.Enabled ?? true;
        if (!general && typedDispatchers?.Any(dispatcher => dispatcher.JobType == jobType) != true)
            return Task.FromResult<int?>(null);

        var eligible = db.BackgroundJobs.AsNoTracking().EligibleAt(DateTime.UtcNow);
        var competing = general ? eligible : eligible.ForType(jobType);
        return eligible.ForType(jobType)
            .Where(job => job.Id == id && job.CreatedByUserId == ownerUserId && (job.Status == BackgroundJobStatus.Queued ||
                                          job.Status == BackgroundJobStatus.RetryScheduled))
            .Select(job => (int?)(1 + competing.Count(other =>
                other.Priority > job.Priority ||
                (other.Priority == job.Priority && other.ScheduledAtUtc < job.ScheduledAtUtc) ||
                (other.Priority == job.Priority && other.ScheduledAtUtc == job.ScheduledAtUtc && other.Id.CompareTo(job.Id) < 0))))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<bool> HasRetainedTerminalEffectsAsync(Guid operationId, CancellationToken cancellationToken = default)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("operation-id-required");
        return db.BackgroundJobTerminalEffects.AsNoTracking().AnyAsync(effect => effect.BackgroundJobId == operationId, cancellationToken);
    }

    public async Task<BackgroundJobDetail?> FindByIdempotencyKeyAsync(string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 512) throw new ArgumentException("background-job-key-required");
        var ids = await db.BackgroundJobs.AsNoTracking().Where(job => job.IdempotencyKey == key)
            .Select(job => job.Id).Take(2).ToListAsync(cancellationToken);
        if (ids.Count > 1) throw new InvalidOperationException("background-job-key-ambiguous");
        if (ids.Count == 0) return null;
        return await GetAsync(ids[0], cancellationToken) ?? throw new InvalidOperationException("background-job-key-readback-changed");
    }

    public async Task<BackgroundOperationRetainedState> GetRetainedStateAsync(Guid operationId, string expectedEffect,
        CancellationToken cancellationToken = default)
    {
        if (operationId == Guid.Empty || string.IsNullOrWhiteSpace(expectedEffect) || expectedEffect.Length > 128)
            throw new ArgumentException("background-operation-retained-state-required");
        var job = await db.BackgroundJobs.AsNoTracking().Where(value => value.Id == operationId)
            .Select(value => new { HasLeaseOrLock = value.LeaseToken != null || value.LockedBy != null || value.LockedUntilUtc != null })
            .SingleOrDefaultAsync(cancellationToken);
        var effects = await db.BackgroundJobTerminalEffects.AsNoTracking().Where(effect => effect.BackgroundJobId == operationId)
            .Select(effect => new { effect.EffectName, effect.EffectKey, effect.State, effect.ResultReference, effect.CompletedAtUtc })
            .Take(2).ToListAsync(cancellationToken);
        return new(job is not null, job?.HasLeaseOrLock ?? true,
            effects.Count == 1 && effects[0].EffectName == expectedEffect &&
            effects[0].EffectKey == $"operation:{operationId:N}:{expectedEffect.Trim()}" &&
            effects[0].State == BackgroundOperationTerminalEffectState.Reserved &&
            effects[0].ResultReference is null && effects[0].CompletedAtUtc is null);
    }

    public async Task<PagedResult<BackgroundJobListItem>> ListAsync(
        BackgroundJobFilter filter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var skip = Math.Max(0, filter.Skip);
        var take = Math.Clamp(filter.Take <= 0 ? 50 : filter.Take, 1, MaxTake);
        var query = ApplyFilters(db.BackgroundJobs.AsNoTracking(), filter);
        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(job => job.CreatedAtUtc)
            .Skip(skip)
            .Take(take)
            .Select(job => new BackgroundJobListItem(
                job.Id,
                job.JobType,
                job.Status,
                job.Priority,
                job.QueueName,
                job.CreatedAtUtc,
                job.ScheduledAtUtc,
                job.StartedAtUtc,
                job.CompletedAtUtc,
                job.AttemptCount,
                job.MaxAttempts,
                job.ProgressMessage,
                job.ProgressPercent,
                job.ProgressCurrent,
                job.ProgressTotal,
                job.CreatedByUserName,
                job.CorrelationId,
                job.LastErrorType,
                job.LastErrorMessage))
            .ToListAsync(cancellationToken);

        return new PagedResult<BackgroundJobListItem>(items, total, skip, take);
    }

    public Task<BackgroundJobDetail?> GetAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        db.BackgroundJobs
            .AsNoTracking()
            .Where(job => job.Id == id)
            .Select(job => new BackgroundJobDetail(
                job.Id,
                job.JobType,
                job.PayloadType,
                job.PayloadJson,
                job.Status,
                job.Priority,
                job.QueueName,
                job.CreatedAtUtc,
                job.ScheduledAtUtc,
                job.StartedAtUtc,
                job.CompletedAtUtc,
                job.AttemptCount,
                job.MaxAttempts,
                job.NextAttemptAtUtc,
                job.LockedBy,
                job.LockedUntilUtc,
                job.HeartbeatAtUtc,
                job.LastErrorType,
                job.LastErrorMessage,
                job.LastErrorStackTrace,
                job.ProgressMessage,
                job.ProgressPercent,
                job.ProgressCurrent,
                job.ProgressTotal,
                job.ProgressUpdatedAtUtc,
                job.ResultArtifactId,
                job.ResultArtifactType,
                job.ResultSummaryJson,
                job.CorrelationId,
                job.TraceId,
                job.RequestId,
                job.CreatedByAuditLogId,
                job.CreatedByUserId,
                job.CreatedByUserName,
                job.CreatedByCompanyId,
                job.CreatedByCompanyName,
                job.CancellationRequestedAtUtc,
                job.CancellationReason,
                job.UpdatedAtUtc,
                job.OriginalActorUserId,
                job.EffectiveSubjectUserId,
                job.ImpersonationSessionId,
                job.ImpersonationStartedAtUtc,
                job.ImpersonationAbsoluteExpiresAtUtc,
                job.ImpersonationStartReason,
                job.ImpersonationCorrelationId))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<BackgroundJobStatusSnapshot>> GetManyAsync(
        IReadOnlyCollection<Guid> operationIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operationIds);

        var normalizedIds = operationIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();
        if (normalizedIds.Length == 0)
        {
            return Array.Empty<BackgroundJobStatusSnapshot>();
        }

        if (normalizedIds.Length > BackgroundJobStatusBatchQueryLimits.MaxIds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(operationIds),
                $"At most {BackgroundJobStatusBatchQueryLimits.MaxIds} distinct operation IDs may be queried.");
        }

        return await db.BackgroundJobs
            .AsNoTracking()
            .Where(job => normalizedIds.Contains(job.Id))
            .Select(job => new BackgroundJobStatusSnapshot(
                job.Id,
                job.JobType,
                job.Status,
                job.CreatedAtUtc,
                job.StartedAtUtc,
                job.CompletedAtUtc,
                job.ProgressMessage,
                job.ProgressPercent,
                job.ProgressCurrent,
                job.ProgressTotal,
                job.CancellationRequestedAtUtc,
                job.CreatedByUserId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BackgroundJobEventItem>> GetEventsAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        await db.BackgroundJobEvents
            .AsNoTracking()
            .Where(jobEvent => jobEvent.BackgroundJobId == id)
            .OrderBy(jobEvent => jobEvent.CreatedAtUtc)
            .Select(jobEvent => new BackgroundJobEventItem(
                jobEvent.Id,
                jobEvent.BackgroundJobId,
                jobEvent.CreatedAtUtc,
                jobEvent.EventType,
                jobEvent.Severity,
                jobEvent.Message,
                jobEvent.StatusBefore,
                jobEvent.StatusAfter,
                jobEvent.ProgressPercent,
                jobEvent.ProgressCurrent,
                jobEvent.ProgressTotal,
                jobEvent.DataJson,
                jobEvent.ExceptionType,
                jobEvent.ExceptionMessage,
                jobEvent.ExceptionStackTrace))
            .ToListAsync(cancellationToken);

    public async Task<bool> RequestCancellationAsync(
        Guid id,
        string? reason,
        CancellationToken cancellationToken)
    {
        var job = await db.BackgroundJobs
            .FirstOrDefaultAsync(job =>
                job.Id == id &&
                (job.Status == BackgroundJobStatus.Queued ||
                 job.Status == BackgroundJobStatus.Running ||
                 job.Status == BackgroundJobStatus.RetryScheduled),
                cancellationToken);

        if (job is null)
        {
            return false;
        }

        if (await db.BackgroundJobTerminalEffects.AnyAsync(
                effect => effect.BackgroundJobId == id &&
                          effect.State == BackgroundOperationTerminalEffectState.Completed,
                cancellationToken))
        {
            return false;
        }

        var before = job.Status;
        var now = DateTime.UtcNow;
        job.Status = before is BackgroundJobStatus.Queued or BackgroundJobStatus.RetryScheduled
            ? BackgroundJobStatus.Cancelled
            : BackgroundJobStatus.CancellationRequested;
        job.CancellationRequestedAtUtc = now;
        job.CancellationReason = Truncate(reason, 2048);
        job.UpdatedAtUtc = now;

        db.BackgroundJobEvents.Add(new BackgroundJobEvent
        {
            Id = Guid.NewGuid(),
            BackgroundJobId = id,
            CreatedAtUtc = now,
            EventType = BackgroundJobEventTypes.CancelRequested,
            Severity = "Warning",
            Message = string.IsNullOrWhiteSpace(reason) ? "Cancellation requested." : reason,
            StatusBefore = before,
            StatusAfter = before is BackgroundJobStatus.Queued or BackgroundJobStatus.RetryScheduled
                ? BackgroundJobStatus.CancellationRequested
                : job.Status
        });

        if (job.Status == BackgroundJobStatus.Cancelled)
        {
            job.CompletedAtUtc = now;
            job.LockedBy = null;
            job.LockedUntilUtc = null;
            job.HeartbeatAtUtc = null;
            db.BackgroundJobEvents.Add(new BackgroundJobEvent
            {
                Id = Guid.NewGuid(),
                BackgroundJobId = id,
                CreatedAtUtc = now,
                EventType = BackgroundJobEventTypes.Cancelled,
                Severity = "Warning",
                Message = "Job cancelled before execution.",
                StatusBefore = BackgroundJobStatus.CancellationRequested,
                StatusAfter = BackgroundJobStatus.Cancelled
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        try
        {
            await liveStatusPublisher.PublishAsync(
                id,
                job.Status == BackgroundJobStatus.Cancelled
                    ? LiveOperationStatusChangeKind.Cancelled
                    : LiveOperationStatusChangeKind.CancellationRequested,
                cancellationToken);
        }
        catch
        {
            // Cancellation is already durable; a live hint is optional.
        }
        return true;
    }

    public async Task<BackgroundOperationStatus?> GetForOwnerAsync(
        Guid operationId,
        string ownerUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerUserId);

        var job = await db.BackgroundJobs
            .AsNoTracking()
            .Where(item => item.Id == operationId && item.CreatedByUserId == ownerUserId)
            .Select(item => new
            {
                item.Id,
                item.JobType,
                item.Status,
                item.CreatedAtUtc,
                item.StartedAtUtc,
                item.CompletedAtUtc,
                item.AttemptCount,
                item.MaxAttempts,
                item.ProgressMessage,
                item.ProgressPercent,
                item.ProgressCurrent,
                item.ProgressTotal,
                item.CancellationRequestedAtUtc
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (job is null)
        {
            return null;
        }

        var checkpoints = await db.BackgroundJobCheckpoints
            .AsNoTracking()
            .Where(item => item.BackgroundJobId == operationId)
            .OrderBy(item => item.Ordinal)
            .ThenBy(item => item.CreatedAtUtc)
            .Select(item => new BackgroundOperationCheckpointItem(
                item.Key,
                item.Ordinal,
                item.State,
                item.Message,
                item.ProgressPercent,
                item.ProgressCurrent,
                item.ProgressTotal,
                item.CreatedAtUtc,
                item.UpdatedAtUtc))
            .ToListAsync(cancellationToken);

        var historyEvents = await db.BackgroundJobEvents
            .AsNoTracking()
            .Where(item => item.BackgroundJobId == operationId)
            .OrderBy(item => item.CreatedAtUtc)
            .ThenBy(item => item.Id)
            .Select(item => new
            {
                item.CreatedAtUtc,
                item.EventType,
                item.Severity,
                item.Message,
                item.StatusBefore,
                item.StatusAfter,
                item.ProgressPercent,
                item.ProgressCurrent,
                item.ProgressTotal
            })
            .ToListAsync(cancellationToken);

        // Do not project arbitrary event text into the consumer-safe owner
        // view: diagnostic event messages can contain a worker label,
        // cancellation reason, provider error, or future handler detail.
        var history = historyEvents
            .Select(item => new BackgroundOperationHistoryItem(
                item.CreatedAtUtc,
                item.EventType,
                item.Severity,
                SafeOwnerHistoryMessage(item.EventType, item.StatusAfter),
                item.StatusBefore,
                item.StatusAfter,
                item.ProgressPercent,
                item.ProgressCurrent,
                item.ProgressTotal))
            .ToList();

        return new BackgroundOperationStatus(
            job.Id,
            job.JobType,
            job.Status,
            job.CreatedAtUtc,
            job.StartedAtUtc,
            job.CompletedAtUtc,
            job.AttemptCount,
            job.MaxAttempts,
            job.ProgressMessage,
            job.ProgressPercent,
            job.ProgressCurrent,
            job.ProgressTotal,
            job.CancellationRequestedAtUtc,
            checkpoints,
            history,
            SafeStatusSummary(job.Status));
    }

    public async Task<string?> GetCompletedTerminalEffectForOwnerAsync(
        Guid operationId,
        string ownerUserId,
        string effectName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(effectName);

        var effect = await (
                from terminalEffect in db.BackgroundJobTerminalEffects.AsNoTracking()
                join job in db.BackgroundJobs.AsNoTracking()
                    on terminalEffect.BackgroundJobId equals job.Id
                where job.Id == operationId &&
                      job.CreatedByUserId == ownerUserId &&
                      terminalEffect.EffectName == effectName &&
                      terminalEffect.State == BackgroundOperationTerminalEffectState.Completed
                select terminalEffect.ResultReference)
            .SingleOrDefaultAsync(cancellationToken);

        return string.IsNullOrWhiteSpace(effect) ? null : effect;
    }

    public async Task<string?> ResolveTerminalDecisionForOwnerAsync(
        Guid operationId,
        string ownerUserId,
        string effectName,
        string proposedResult,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(effectName);
        ArgumentException.ThrowIfNullOrWhiteSpace(proposedResult);
        if (effectName.Length > 128 || proposedResult.Length > 512)
        {
            throw new ArgumentOutOfRangeException(
                effectName.Length > 128 ? nameof(effectName) : nameof(proposedResult));
        }

        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        if (db.Database.IsRelational())
        {
            // The operation-context writer takes the same job-row lock before
            // reserving or completing an effect. This makes caller and worker
            // classification a true first-committer-wins decision.
            var locked = await db.BackgroundJobs
                .Where(job => job.Id == operationId && job.CreatedByUserId == ownerUserId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(job => job.UpdatedAtUtc, job => job.UpdatedAtUtc),
                    cancellationToken);
            if (locked != 1)
            {
                await transaction!.RollbackAsync(cancellationToken);
                return null;
            }
        }

        var job = await db.BackgroundJobs
            .SingleOrDefaultAsync(
                item => item.Id == operationId && item.CreatedByUserId == ownerUserId,
                cancellationToken);
        if (job is null)
        {
            return null;
        }

        var effect = await db.BackgroundJobTerminalEffects
            .SingleOrDefaultAsync(
                item => item.BackgroundJobId == operationId && item.EffectName == effectName,
                cancellationToken);
        if (effect is { State: BackgroundOperationTerminalEffectState.Completed })
        {
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
            return effect.ResultReference;
        }

        if (job.Status is not (
                BackgroundJobStatus.Queued or
                BackgroundJobStatus.Running or
                BackgroundJobStatus.RetryScheduled or
                BackgroundJobStatus.CancellationRequested))
        {
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
            return null;
        }

        var now = DateTime.UtcNow;
        var effectKey = $"operation:{operationId:N}:{effectName}";
        if (effect is null)
        {
            effect = new BackgroundJobTerminalEffect
            {
                Id = Guid.NewGuid(),
                BackgroundJobId = operationId,
                EffectName = effectName,
                EffectKey = effectKey,
                State = BackgroundOperationTerminalEffectState.Completed,
                LeaseToken = job.LeaseToken ?? Guid.Empty,
                ResultReference = proposedResult,
                ReservedAtUtc = now,
                UpdatedAtUtc = now,
                CompletedAtUtc = now
            };
            db.BackgroundJobTerminalEffects.Add(effect);
        }
        else
        {
            effect.State = BackgroundOperationTerminalEffectState.Completed;
            effect.ResultReference = proposedResult;
            effect.UpdatedAtUtc = now;
            effect.CompletedAtUtc = now;
        }

        db.BackgroundJobEvents.Add(new BackgroundJobEvent
        {
            Id = Guid.NewGuid(),
            BackgroundJobId = operationId,
            CreatedAtUtc = now,
            EventType = BackgroundJobEventTypes.TerminalEffectCommitted,
            Severity = "Info",
            Message = "Terminal decision completed.",
            StatusBefore = job.Status,
            StatusAfter = job.Status
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
        try
        {
            await liveStatusPublisher.PublishAsync(
                operationId,
                LiveOperationStatusChangeKind.TerminalEffectCompleted,
                cancellationToken);
        }
        catch
        {
            // The owner decision is already durable; live delivery is a hint.
        }

        return proposedResult;
    }

    private static IQueryable<BackgroundJob> ApplyFilters(
        IQueryable<BackgroundJob> query,
        BackgroundJobFilter filter)
    {
        if (filter.Status is not null)
        {
            query = query.Where(job => job.Status == filter.Status.Value);
        }

        if (filter.CreatedFromUtc is not null)
        {
            query = query.Where(job => job.CreatedAtUtc >= filter.CreatedFromUtc.Value);
        }

        if (filter.CreatedToUtc is not null)
        {
            query = query.Where(job => job.CreatedAtUtc <= filter.CreatedToUtc.Value);
        }

        if (filter.StartedFromUtc is not null)
        {
            query = query.Where(job => job.StartedAtUtc >= filter.StartedFromUtc.Value);
        }

        if (filter.StartedToUtc is not null)
        {
            query = query.Where(job => job.StartedAtUtc <= filter.StartedToUtc.Value);
        }

        if (filter.CompletedFromUtc is not null)
        {
            query = query.Where(job => job.CompletedAtUtc >= filter.CompletedFromUtc.Value);
        }

        if (filter.CompletedToUtc is not null)
        {
            query = query.Where(job => job.CompletedAtUtc <= filter.CompletedToUtc.Value);
        }

        query = ApplyContains(query, filter.JobType, job => job.JobType);
        query = ApplyContains(query, filter.QueueName, job => job.QueueName);
        query = ApplyContains(query, filter.CreatedByUserName, job => job.CreatedByUserName);
        query = ApplyContains(query, filter.CorrelationId, job => job.CorrelationId);
        query = ApplyContains(query, filter.TraceId, job => job.TraceId);

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(job =>
                job.JobType.Contains(search) ||
                job.QueueName.Contains(search) ||
                (job.ProgressMessage != null && job.ProgressMessage.Contains(search)) ||
                (job.LastErrorMessage != null && job.LastErrorMessage.Contains(search)) ||
                (job.CreatedByUserName != null && job.CreatedByUserName.Contains(search)));
        }

        return query;
    }

    private static IQueryable<BackgroundJob> ApplyContains(
        IQueryable<BackgroundJob> query,
        string? value,
        System.Linq.Expressions.Expression<Func<BackgroundJob, string?>> property)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return query;
        }

        var needle = value.Trim();
        return query.Where(ReplaceParameter(property, needle));
    }

    private static System.Linq.Expressions.Expression<Func<BackgroundJob, bool>> ReplaceParameter(
        System.Linq.Expressions.Expression<Func<BackgroundJob, string?>> property,
        string needle)
    {
        var parameter = property.Parameters[0];
        var notNull = System.Linq.Expressions.Expression.NotEqual(
            property.Body,
            System.Linq.Expressions.Expression.Constant(null, typeof(string)));
        var contains = System.Linq.Expressions.Expression.Call(
            property.Body,
            nameof(string.Contains),
            Type.EmptyTypes,
            System.Linq.Expressions.Expression.Constant(needle));
        return System.Linq.Expressions.Expression.Lambda<Func<BackgroundJob, bool>>(
            System.Linq.Expressions.Expression.AndAlso(notNull, contains),
            parameter);
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value[..maxLength];
    }

    private static string? SafeStatusSummary(BackgroundJobStatus status) =>
        status is BackgroundJobStatus.Failed or BackgroundJobStatus.DeadLettered
            ? "Operation failed; see authorized diagnostics."
            : null;

    private static string? SafeOwnerHistoryMessage(
        string eventType,
        BackgroundJobStatus? statusAfter) =>
        eventType switch
        {
            BackgroundJobEventTypes.Queued => "Operation queued.",
            BackgroundJobEventTypes.StatusChanged => statusAfter == BackgroundJobStatus.Running
                ? "Operation started."
                : "Operation status changed.",
            BackgroundJobEventTypes.Heartbeat => null,
            BackgroundJobEventTypes.Progress => "Operation progress updated.",
            BackgroundJobEventTypes.Checkpoint => "Operation checkpoint recorded.",
            BackgroundJobEventTypes.CancelRequested => "Cancellation requested.",
            BackgroundJobEventTypes.Cancelled => "Operation cancelled.",
            BackgroundJobEventTypes.Succeeded => "Operation succeeded.",
            BackgroundJobEventTypes.Error or BackgroundJobEventTypes.DeadLettered => "Operation failed; see authorized diagnostics.",
            BackgroundJobEventTypes.RetryScheduled => "Operation retry scheduled.",
            BackgroundJobEventTypes.TerminalEffectCommitted => "Terminal effect completed.",
            _ => null
        };
}
