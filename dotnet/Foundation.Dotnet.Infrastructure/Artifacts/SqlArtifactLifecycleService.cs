using System.Data;
using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class SqlArtifactLifecycleService(
    FoundationDbContext db,
    IArtifactLifecycleAuthorizer authorizer,
    IEnumerable<IArtifactLifecycleReferenceVeto> referenceVetoes,
    IEnumerable<IArtifactRetentionVeto> retentionVetoes,
    ICurrentExecutionContext? executionContext = null) : IArtifactLifecycleService, IArtifactRetentionCandidateService
{
    private const int MaxActivityTake = 100;
    private const int MaxCandidateTake = 250;

    public async Task<ArtifactLifecycleResult> TransitionAsync(
        ArtifactLifecycleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsValidReasonCode(request.ReasonCode))
        {
            return Failed(request, ArtifactLifecycleFailure.InvalidState, null);
        }

        var artifact = await GetMetadataAsync(request.ArtifactId, cancellationToken);
        if (artifact is null)
        {
            return Failed(request, ArtifactLifecycleFailure.NotFound, null);
        }

        if (!await authorizer.CanActAsync(artifact, request.Action, cancellationToken))
        {
            return Failed(request, ArtifactLifecycleFailure.NotAuthorized, artifact.Status);
        }

        if (!TryGetTransition(request.Action, artifact.Status, out var targetStatus))
        {
            return Failed(request, ArtifactLifecycleFailure.InvalidState, artifact.Status);
        }

        foreach (var veto in referenceVetoes)
        {
            if (await veto.GetVetoAsync(artifact, request.Action, cancellationToken) is not null)
            {
                return Failed(request, ArtifactLifecycleFailure.ActiveReference, artifact.Status);
            }
        }

        if (!db.Database.IsRelational())
        {
            var now = DateTime.UtcNow;
            var activity = CreateActivity(request, artifact, targetStatus, now);
            return await TransitionForNonRelationalTestAsync(request, artifact.Status, targetStatus, activity, now, cancellationToken);
        }

        if (await ArtifactReusableReferenceGuard.IsHeldAsync(db, artifact.Id, cancellationToken))
            return Failed(request, ArtifactLifecycleFailure.ActiveReference, artifact.Status);

        ArtifactLifecycleActivity? attemptActivity = null;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            await db.Artifacts.Where(x => x.Id == request.ArtifactId).ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.UpdatedAtUtc, x => x.UpdatedAtUtc), cancellationToken);
            var current = await GetMetadataAsync(request.ArtifactId, cancellationToken);
            if (current is null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failed(request, ArtifactLifecycleFailure.NotFound, null);
            }
            if (current.Status != artifact.Status)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failed(request, ArtifactLifecycleFailure.InvalidState, current.Status);
            }
            if (!await authorizer.CanActAsync(current, request.Action, cancellationToken))
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failed(request, ArtifactLifecycleFailure.NotAuthorized, current.Status);
            }
            // The same-context reads are held by this transaction. A veto using
            // another context/store still needs its own coordination contract.
            if (await ArtifactReusableReferenceGuard.IsHeldAsync(db, current.Id, cancellationToken))
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failed(request, ArtifactLifecycleFailure.ActiveReference, current.Status);
            }
            foreach (var veto in referenceVetoes)
            {
                if (await veto.GetVetoAsync(current, request.Action, cancellationToken) is not null)
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    return Failed(request, ArtifactLifecycleFailure.ActiveReference, current.Status);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            var now = DateTime.UtcNow;
            attemptActivity = CreateActivity(request, current, targetStatus, now);
            var updated = await db.Artifacts
                .Where(item => item.Id == request.ArtifactId && item.Status == current.Status)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.Status, targetStatus)
                    .SetProperty(item => item.UpdatedAtUtc, now)
                    .SetProperty(item => item.AvailableAtUtc, item => targetStatus == ArtifactStatus.Available ? now : item.AvailableAtUtc)
                    .SetProperty(item => item.DeletedAtUtc, item => targetStatus == ArtifactStatus.Deleted ? now : item.DeletedAtUtc), cancellationToken);
            if (updated != 1)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failed(request, ArtifactLifecycleFailure.InvalidState, current.Status);
            }

            db.ArtifactLifecycleActivities.Add(attemptActivity);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new ArtifactLifecycleResult(request.ArtifactId, request.Action, true, ArtifactLifecycleFailure.None, targetStatus);
        }
        catch (OperationCanceledException)
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            finally
            {
                // A cancelled SaveChanges may leave this insert Added. Remove
                // it even if rollback fails; that database outcome needs inspection.
                if (attemptActivity is not null) db.Entry(attemptActivity).State = EntityState.Detached;
            }
            throw;
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            return Failed(request, ArtifactLifecycleFailure.PersistenceFailure, artifact.Status);
        }
    }

    private ArtifactLifecycleActivity CreateActivity(ArtifactLifecycleRequest request,
        ArtifactMetadataDto artifact, ArtifactStatus targetStatus, DateTime now) => new()
    {
        Id = Guid.NewGuid(),
        ArtifactId = artifact.Id,
        Action = request.Action,
        FromStatus = artifact.Status,
        ToStatus = targetStatus,
        ActorUserId = executionContext is { IsAuthenticated: true } ? executionContext.UserId : null,
        OriginalActorUserId = executionContext?.ImpersonationContext?.OriginalActorUserId.ToString("D"),
        EffectiveSubjectUserId = executionContext?.ImpersonationContext?.EffectiveSubjectUserId.ToString("D"),
        ImpersonationSessionId = executionContext?.ImpersonationContext?.ImpersonationSessionId,
        ImpersonationStartedAtUtc = executionContext?.ImpersonationContext?.StartedAtUtc,
        ImpersonationStartReason = executionContext?.ImpersonationContext?.StartReason,
        ImpersonationCorrelationId = executionContext?.ImpersonationContext?.CorrelationId,
        ReasonCode = request.ReasonCode?.Trim(),
        OccurredAtUtc = now
    };

    public async Task<IReadOnlyList<ArtifactLifecycleActivityDto>> GetActivityAsync(
        Guid artifactId,
        int take = 25,
        CancellationToken cancellationToken = default)
    {
        var artifact = await GetMetadataAsync(artifactId, cancellationToken);
        if (artifact is null || !await authorizer.CanReadActivityAsync(artifact, cancellationToken))
        {
            return [];
        }

        return await db.ArtifactLifecycleActivities
            .AsNoTracking()
            .Where(activity => activity.ArtifactId == artifactId)
            .OrderByDescending(activity => activity.OccurredAtUtc)
            .ThenByDescending(activity => activity.Id)
            .Take(Math.Clamp(take <= 0 ? 25 : take, 1, MaxActivityTake))
            .Select(activity => new ArtifactLifecycleActivityDto(
                activity.Id,
                activity.ArtifactId,
                activity.Action,
                activity.FromStatus,
                activity.ToStatus,
                activity.ActorUserId,
                activity.ReasonCode,
                activity.OccurredAtUtc,
                activity.OriginalActorUserId,
                activity.EffectiveSubjectUserId,
                activity.ImpersonationSessionId,
                activity.ImpersonationStartedAtUtc,
                activity.ImpersonationStartReason,
                activity.ImpersonationCorrelationId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ArtifactRetentionCandidateResult>> QueryDryRunAsync(
        ArtifactRetentionCandidateQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var candidates = await db.Artifacts
            .AsNoTracking()
            .Where(artifact => artifact.Status == ArtifactStatus.Deleted &&
                artifact.DeletedAtUtc != null &&
                artifact.DeletedAtUtc <= query.DeletedBeforeUtc)
            .OrderBy(artifact => artifact.DeletedAtUtc)
            .Take(Math.Clamp(query.Take <= 0 ? 50 : query.Take, 1, MaxCandidateTake))
            .Select(artifact => MapMetadata(artifact))
            .ToListAsync(cancellationToken);

        var results = new List<ArtifactRetentionCandidateResult>(candidates.Count);
        foreach (var candidate in candidates)
        {
            var vetoes = new List<string>();
            if (await ArtifactReusableReferenceGuard.IsHeldAsync(db, candidate.Id, cancellationToken))
                vetoes.Add("ReusableSourceReference");
            foreach (var referenceVeto in referenceVetoes)
            {
                var veto = await referenceVeto.GetVetoAsync(candidate, ArtifactLifecycleAction.Remove, cancellationToken);
                if (veto is not null)
                {
                    vetoes.Add(veto.Code);
                }
            }

            foreach (var retentionVeto in retentionVetoes)
            {
                var veto = await retentionVeto.GetVetoAsync(candidate, cancellationToken);
                if (veto is not null)
                {
                    vetoes.Add(veto.Code);
                }
            }

            results.Add(new ArtifactRetentionCandidateResult(
                candidate.Id,
                candidate.DeletedAtUtc!.Value,
                vetoes.Count == 0,
                vetoes.Distinct(StringComparer.Ordinal).OrderBy(code => code, StringComparer.Ordinal).ToArray()));
        }

        return results;
    }

    private async Task<ArtifactLifecycleResult> TransitionForNonRelationalTestAsync(
        ArtifactLifecycleRequest request,
        ArtifactStatus expectedStatus,
        ArtifactStatus targetStatus,
        ArtifactLifecycleActivity activity,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var tracked = await db.Artifacts.SingleOrDefaultAsync(item => item.Id == request.ArtifactId, cancellationToken);
        if (tracked is null || tracked.Status != expectedStatus)
        {
            return Failed(request, ArtifactLifecycleFailure.InvalidState, tracked?.Status);
        }

        ApplyTransition(tracked, targetStatus, now);
        db.ArtifactLifecycleActivities.Add(activity);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new ArtifactLifecycleResult(request.ArtifactId, request.Action, true, ArtifactLifecycleFailure.None, targetStatus);
        }
        catch (OperationCanceledException)
        {
            db.ChangeTracker.Clear();
            throw;
        }
        catch (Exception)
        {
            db.ChangeTracker.Clear();
            return Failed(request, ArtifactLifecycleFailure.PersistenceFailure, expectedStatus);
        }
    }

    private Task<ArtifactMetadataDto?> GetMetadataAsync(Guid artifactId, CancellationToken cancellationToken) =>
        db.Artifacts
            .AsNoTracking()
            .Where(artifact => artifact.Id == artifactId)
            .Select(artifact => MapMetadata(artifact))
            .SingleOrDefaultAsync(cancellationToken);

    private static bool TryGetTransition(
        ArtifactLifecycleAction action,
        ArtifactStatus status,
        out ArtifactStatus targetStatus)
    {
        targetStatus = action switch
        {
            ArtifactLifecycleAction.Recycle when status == ArtifactStatus.Available => ArtifactStatus.Recycled,
            ArtifactLifecycleAction.Restore when status == ArtifactStatus.Recycled => ArtifactStatus.Available,
            ArtifactLifecycleAction.Remove when status == ArtifactStatus.Recycled => ArtifactStatus.Deleted,
            _ => status
        };
        return targetStatus != status;
    }

    private static void ApplyTransition(Artifact artifact, ArtifactStatus targetStatus, DateTime now)
    {
        artifact.Status = targetStatus;
        artifact.UpdatedAtUtc = now;
        if (targetStatus == ArtifactStatus.Available)
        {
            artifact.AvailableAtUtc = now;
        }
        else if (targetStatus == ArtifactStatus.Deleted)
        {
            artifact.DeletedAtUtc = now;
        }
    }

    private static ArtifactLifecycleResult Failed(
        ArtifactLifecycleRequest request,
        ArtifactLifecycleFailure failure,
        ArtifactStatus? status) =>
        new(request.ArtifactId, request.Action, false, failure, status);

    private static bool IsValidReasonCode(string? reasonCode) =>
        string.IsNullOrWhiteSpace(reasonCode) ||
        (reasonCode.Length <= 64 && reasonCode.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'));

    private static ArtifactMetadataDto MapMetadata(Artifact artifact) =>
        new(
            artifact.Id,
            artifact.ArtifactType,
            artifact.StorageKind,
            artifact.Status,
            artifact.Title,
            artifact.Description,
            artifact.Group,
            artifact.TagsJson,
            artifact.MimeType,
            artifact.FileName,
            artifact.FileExtension,
            null,
            artifact.ExternalUrl,
            artifact.ContentLength,
            artifact.ContentHash,
            artifact.RunId,
            artifact.JobId,
            artifact.ParentArtifactId,
            artifact.CorrelationId,
            artifact.TraceId,
            artifact.RequestId,
            artifact.Producer,
            artifact.ProducerVersion,
            artifact.MetadataJson,
            artifact.RetentionCategory,
            artifact.ExpiresAtUtc,
            artifact.CreatedByUserId,
            artifact.CreatedByUserName,
            artifact.CreatedByCompanyId,
            artifact.CreatedByCompanyName,
            artifact.CreatedAtUtc,
            artifact.UpdatedAtUtc,
            artifact.AvailableAtUtc,
            artifact.DeletedAtUtc);
}
