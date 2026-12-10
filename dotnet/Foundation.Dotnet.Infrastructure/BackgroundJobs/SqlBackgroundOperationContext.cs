using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Dotnet.Infrastructure.BackgroundJobs;

internal sealed partial class SqlBackgroundOperationContext(
    IServiceScopeFactory scopeFactory,
    Guid operationId,
    string workerId,
    Guid leaseToken,
    BackgroundOperationDeliveryPreference deliveryPreference,
    FoundationExecutionContextSnapshot executionContext,
    CancellationToken workerCancellationToken,
    ILiveOperationStatusPublisher? liveStatusPublisher = null) : IBackgroundOperationContext, IBackgroundOperationLeasePermitIssuer,
    Foundation.Dotnet.Application.Artifacts.IBackgroundOperationArtifactReferences
{
    private const int MaxCheckpointKeyLength = 128;
    private const int MaxEffectNameLength = 128;
    private const int MaxResultReferenceLength = 512;
    private readonly ILiveOperationStatusPublisher liveStatusPublisher =
        liveStatusPublisher ?? new NullLiveOperationStatusPublisher();

    public Guid OperationId => operationId;

    public BackgroundOperationDeliveryPreference DeliveryPreference => deliveryPreference;

    public FoundationExecutionContextSnapshot ExecutionContext => executionContext;

    public CancellationToken CancellationToken => workerCancellationToken;

    public async Task ReportAsync(JobProgressUpdate update, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        await using var transaction = await BeginTransactionIfRelationalAsync(db, cancellationToken);
        var job = await RequireActiveLeaseAsync(db, allowCancellationRequested: false, cancellationToken);
        var now = DateTime.UtcNow;
        job.ProgressMessage = Truncate(update.Message, 2048);
        job.ProgressPercent = update.ProgressPercent;
        job.ProgressCurrent = update.Current;
        job.ProgressTotal = update.Total;
        job.ProgressUpdatedAtUtc = now;
        job.UpdatedAtUtc = now;
        db.BackgroundJobEvents.Add(new BackgroundJobEvent
        {
            Id = Guid.NewGuid(),
            BackgroundJobId = operationId,
            CreatedAtUtc = now,
            EventType = BackgroundJobEventTypes.Progress,
            Severity = string.IsNullOrWhiteSpace(update.Severity) ? "Info" : update.Severity,
            Message = Truncate(update.Message, 2048),
            ProgressPercent = update.ProgressPercent,
            ProgressCurrent = update.Current,
            ProgressTotal = update.Total,
            DataJson = update.DataJson
        });
        await db.SaveChangesAsync(cancellationToken);
        await CommitAsync(transaction, cancellationToken);
        await PublishAfterCommitAsync(LiveOperationStatusChangeKind.Progress, cancellationToken);
    }

    public string GetTerminalEffectKey(string effectName) =>
        $"operation:{operationId:N}:{NormalizeEffectName(effectName)}";

    public async Task<BackgroundOperationCheckpointResult> CheckpointAsync(
        BackgroundOperationCheckpoint checkpoint,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var key = NormalizeCheckpointKey(checkpoint.Key);
        cancellationToken.ThrowIfCancellationRequested();

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        await using var transaction = await BeginTransactionIfRelationalAsync(db, cancellationToken);
        var job = await RequireActiveLeaseAsync(db, allowCancellationRequested: true, cancellationToken);
        var now = DateTime.UtcNow;
        var cancellationRequested = job.Status == BackgroundJobStatus.CancellationRequested;
        var terminalEffectCommitted = cancellationRequested && checkpoint.State == BackgroundOperationCheckpointState.Completed &&
            await db.BackgroundJobTerminalEffects.AnyAsync(
                effect => effect.BackgroundJobId == operationId &&
                          effect.State == BackgroundOperationTerminalEffectState.Completed,
                cancellationToken);
        var effectiveState = cancellationRequested && !terminalEffectCommitted
            ? BackgroundOperationCheckpointState.Cancelled
            : checkpoint.State;

        var existing = await db.BackgroundJobCheckpoints
            .SingleOrDefaultAsync(item => item.BackgroundJobId == operationId && item.Key == key, cancellationToken);
        var alreadyRecorded = existing is { State: BackgroundOperationCheckpointState.Completed };
        var changed = false;
        if (existing is null)
        {
            existing = new BackgroundJobCheckpoint
            {
                Id = Guid.NewGuid(),
                BackgroundJobId = operationId,
                Key = key,
                Ordinal = checkpoint.Ordinal,
                State = effectiveState,
                Message = Truncate(checkpoint.Message, 2048),
                ProgressPercent = checkpoint.ProgressPercent,
                ProgressCurrent = checkpoint.Current,
                ProgressTotal = checkpoint.Total,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            db.BackgroundJobCheckpoints.Add(existing);
            changed = true;
        }
        else if (!alreadyRecorded || cancellationRequested && !terminalEffectCommitted)
        {
            existing.Ordinal = checkpoint.Ordinal;
            existing.State = effectiveState;
            existing.Message = Truncate(checkpoint.Message, 2048);
            existing.ProgressPercent = checkpoint.ProgressPercent;
            existing.ProgressCurrent = checkpoint.Current;
            existing.ProgressTotal = checkpoint.Total;
            existing.UpdatedAtUtc = now;
            changed = true;
        }

        if (changed)
        {
            db.BackgroundJobEvents.Add(new BackgroundJobEvent
            {
                Id = Guid.NewGuid(),
                BackgroundJobId = operationId,
                CreatedAtUtc = now,
                EventType = BackgroundJobEventTypes.Checkpoint,
                Severity = cancellationRequested && !terminalEffectCommitted ? "Warning" : "Info",
                Message = cancellationRequested && !terminalEffectCommitted
                    ? "Cancellation observed at checkpoint."
                    : Truncate(checkpoint.Message, 2048),
                StatusAfter = job.Status,
                ProgressPercent = checkpoint.ProgressPercent,
                ProgressCurrent = checkpoint.Current,
                ProgressTotal = checkpoint.Total
            });
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await CommitAsync(transaction, cancellationToken);
            await PublishAfterCommitAsync(
                cancellationRequested
                    ? LiveOperationStatusChangeKind.CancellationRequested
                    : LiveOperationStatusChangeKind.Checkpoint,
                cancellationToken);
        }
        catch (DbUpdateException) when (existing is not null)
        {
            // A relational unique key arbitrates competing retry/reclaim
            // writers. The winner is observed below without creating another
            // checkpoint or event.
            await RollbackAsync(transaction, cancellationToken);
            db.ChangeTracker.Clear();
            var winner = await db.BackgroundJobCheckpoints
                .AsNoTracking()
                .SingleOrDefaultAsync(item => item.BackgroundJobId == operationId && item.Key == key, cancellationToken);
            if (winner is not null)
            {
                return new BackgroundOperationCheckpointResult(
                    winner.Id,
                    true,
                    cancellationRequested || workerCancellationToken.IsCancellationRequested,
                    cancellationRequested ? new CancellationToken(canceled: true) : workerCancellationToken);
            }

            throw;
        }

        return new BackgroundOperationCheckpointResult(
            existing!.Id,
            alreadyRecorded,
            cancellationRequested || workerCancellationToken.IsCancellationRequested,
            cancellationRequested ? new CancellationToken(canceled: true) : workerCancellationToken);
    }

    public async Task<BackgroundOperationTerminalEffectReservation> ReserveTerminalEffectAsync(
        string effectName,
        CancellationToken cancellationToken = default)
    {
        var normalizedName = NormalizeEffectName(effectName);
        cancellationToken.ThrowIfCancellationRequested();

        // A unique (operation, effect) key handles the only race that can
        // remain after the job lease fence. Retry once to observe the winner.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
            await using var transaction = await BeginTransactionIfRelationalAsync(db, cancellationToken);
            await RequireActiveLeaseAsync(db, allowCancellationRequested: false, cancellationToken);
            var now = DateTime.UtcNow;
            var effectKey = GetTerminalEffectKey(normalizedName);
            var existing = await db.BackgroundJobTerminalEffects
                .SingleOrDefaultAsync(
                    effect => effect.BackgroundJobId == operationId && effect.EffectName == normalizedName,
                    cancellationToken);

            if (existing is { State: BackgroundOperationTerminalEffectState.Completed })
            {
                await CommitAsync(transaction, cancellationToken);
                return new BackgroundOperationTerminalEffectReservation(effectKey, true, false, existing.ResultReference);
            }

            if (existing is not null)
            {
                // The current active fenced claim may continue its own
                // reservation, or recover the abandoned reservation from a
                // reclaimed lease. It never commits an empty result.
                if (existing.LeaseToken != leaseToken)
                {
                    existing.LeaseToken = leaseToken;
                    existing.ReservedAtUtc = now;
                    existing.UpdatedAtUtc = now;
                    await db.SaveChangesAsync(cancellationToken);
                }

                await CommitAsync(transaction, cancellationToken);
                return new BackgroundOperationTerminalEffectReservation(effectKey, false, true, null);
            }

            db.BackgroundJobTerminalEffects.Add(new BackgroundJobTerminalEffect
            {
                Id = Guid.NewGuid(),
                BackgroundJobId = operationId,
                EffectName = normalizedName,
                EffectKey = effectKey,
                State = BackgroundOperationTerminalEffectState.Reserved,
                LeaseToken = leaseToken,
                ReservedAtUtc = now,
                UpdatedAtUtc = now
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await CommitAsync(transaction, cancellationToken);
                return new BackgroundOperationTerminalEffectReservation(effectKey, false, true, null);
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                await RollbackAsync(transaction, cancellationToken);
            }
        }

        throw new InvalidOperationException("The terminal-effect reservation could not be recovered after a concurrent write.");
    }

    public async Task<BackgroundOperationTerminalEffectResult> CompleteTerminalEffectAsync(
        string effectName,
        string resultReference,
        CancellationToken cancellationToken = default)
    {
        var normalizedName = NormalizeEffectName(effectName);
        var boundedResultReference = NormalizeResultReference(resultReference);
        // The producer calls completion only after its effect is durable. A
        // cancelled worker token cannot undo that effect, so use a fresh token
        // for the short fenced reconciliation write.
        var completionToken = CancellationToken.None;

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDbContext>();
        await using var transaction = await BeginTransactionIfRelationalAsync(db, completionToken);
        // Completion records an effect the producer has already made durable.
        // A concurrent cancellation request cannot undo that effect, so retain
        // the lease fence while allowing committed truth to win.
        var job = await RequireActiveLeaseAsync(db, allowCancellationRequested: true, completionToken);
        var now = DateTime.UtcNow;
        var effectKey = GetTerminalEffectKey(normalizedName);
        var effect = await db.BackgroundJobTerminalEffects
            .SingleOrDefaultAsync(
                item => item.BackgroundJobId == operationId && item.EffectName == normalizedName,
                completionToken)
            ?? throw new InvalidOperationException("A terminal effect must be reserved before it can be completed.");

        if (effect.State == BackgroundOperationTerminalEffectState.Completed)
        {
            await CommitAsync(transaction, completionToken);
            return new BackgroundOperationTerminalEffectResult(effectKey, false, effect.ResultReference);
        }

        if (effect.LeaseToken != leaseToken)
        {
            throw LostLease();
        }

        effect.State = BackgroundOperationTerminalEffectState.Completed;
        effect.ResultReference = boundedResultReference;
        effect.UpdatedAtUtc = now;
        effect.CompletedAtUtc = now;
        db.BackgroundJobEvents.Add(new BackgroundJobEvent
        {
            Id = Guid.NewGuid(),
            BackgroundJobId = operationId,
            CreatedAtUtc = now,
            EventType = BackgroundJobEventTypes.TerminalEffectCommitted,
            Severity = "Info",
            Message = "Terminal effect completed.",
            StatusBefore = job.Status,
            StatusAfter = job.Status
        });

        await db.SaveChangesAsync(completionToken);
        await CommitAsync(transaction, completionToken);
        await PublishAfterCommitAsync(LiveOperationStatusChangeKind.TerminalEffectCompleted, completionToken);
        return new BackgroundOperationTerminalEffectResult(effectKey, true, boundedResultReference);
    }

    private async Task<BackgroundJob> RequireActiveLeaseAsync(
        FoundationDbContext db,
        bool allowCancellationRequested,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var activeStatuses = allowCancellationRequested
            ? new[] { BackgroundJobStatus.Running, BackgroundJobStatus.CancellationRequested }
            : new[] { BackgroundJobStatus.Running };

        if (db.Database.IsRelational())
        {
            // This conditional no-op update acquires the job row as part of
            // the transaction. The lease predicate is therefore applied at
            // the durable write boundary rather than merely at a prior read.
            var locked = await db.BackgroundJobs
                .Where(job => job.Id == operationId &&
                              job.LockedBy == workerId &&
                              job.LeaseToken == leaseToken &&
                              job.LockedUntilUtc != null &&
                              job.LockedUntilUtc > now &&
                              activeStatuses.Contains(job.Status))
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(job => job.UpdatedAtUtc, job => job.UpdatedAtUtc),
                    cancellationToken);
            if (locked != 1)
            {
                throw LostLease();
            }
        }

        var job = await db.BackgroundJobs
            .SingleOrDefaultAsync(
                item => item.Id == operationId &&
                        item.LockedBy == workerId &&
                        item.LeaseToken == leaseToken &&
                        item.LockedUntilUtc != null &&
                        item.LockedUntilUtc > now &&
                        activeStatuses.Contains(item.Status),
                cancellationToken);
        return job ?? throw LostLease();
    }

    private static async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        FoundationDbContext db,
        CancellationToken cancellationToken) =>
        db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

    private static Task CommitAsync(IDbContextTransaction? transaction, CancellationToken cancellationToken) =>
        transaction is null ? Task.CompletedTask : transaction.CommitAsync(cancellationToken);

    private static Task RollbackAsync(IDbContextTransaction? transaction, CancellationToken cancellationToken) =>
        transaction is null ? Task.CompletedTask : transaction.RollbackAsync(cancellationToken);

    private static BackgroundOperationLeaseLostException LostLease() =>
        new("The background operation no longer owns its active fenced lease.");

    private static string NormalizeCheckpointKey(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var normalized = value.Trim();
        if (normalized.Length > MaxCheckpointKeyLength)
        {
            throw new ArgumentOutOfRangeException(nameof(value), $"Checkpoint keys may not exceed {MaxCheckpointKeyLength} characters.");
        }

        return normalized;
    }

    private static string NormalizeEffectName(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var normalized = value.Trim();
        if (normalized.Length > MaxEffectNameLength)
        {
            throw new ArgumentOutOfRangeException(nameof(value), $"Terminal effect names may not exceed {MaxEffectNameLength} characters.");
        }

        return normalized;
    }

    private static string NormalizeResultReference(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var normalized = value.Trim();
        if (normalized.Length > MaxResultReferenceLength)
        {
            throw new ArgumentOutOfRangeException(nameof(value), $"Terminal effect result references may not exceed {MaxResultReferenceLength} characters.");
        }

        return normalized;
    }

    private static string? Truncate(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) || value.Length <= maxLength ? value : value[..maxLength];

    private async Task PublishAfterCommitAsync(
        LiveOperationStatusChangeKind changeKind,
        CancellationToken cancellationToken)
    {
        try
        {
            await liveStatusPublisher.PublishAsync(operationId, changeKind, cancellationToken);
        }
        catch
        {
            // The durable operation record remains the recovery path.
        }
    }
}
