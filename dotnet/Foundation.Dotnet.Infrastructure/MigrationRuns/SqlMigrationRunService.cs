using Foundation.Dotnet.Application.MigrationRuns;
using Foundation.Dotnet.Application.BackgroundJobs;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// Durable, caller-opaque migration run and crosswalk persistence. It does
/// not start work, interpret mappings, or expose caller-owned opaque values.
/// </summary>
public sealed class SqlMigrationRunService(FoundationDbContext db) : IMigrationRunService
{
    private const int MaxIntentKeyLength = 128;
    private const int MaxFingerprintLength = 256;
    private const int MaxEntityKindLength = 128;
    private const int MaxReferenceLength = 256;

    public async Task<MigrationRunRecord> CreateAsync(
        CreateMigrationRunRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(request);
        var existing = await FindRunByIntentKeyHashAsync(normalized.IntentKeyHash, cancellationToken);
        if (existing is not null)
        {
            return ResolveExistingRun(existing, normalized);
        }

        var now = DateTime.UtcNow;
        var run = new MigrationRun
        {
            Id = Guid.NewGuid(),
            IntentKeyHash = normalized.IntentKeyHash,
            IntentFingerprint = normalized.IntentFingerprint,
            ContractFingerprint = normalized.ContractFingerprint,
            MappingFingerprint = normalized.MappingFingerprint,
            State = MigrationRunState.Created,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        db.MigrationRuns.Add(run);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ToRecord(run);
        }
        catch (DbUpdateException)
        {
            // The unique index, not this pre-read, arbitrates concurrent
            // creators using the same opaque intent key.
            db.ChangeTracker.Clear();
            existing = await FindRunByIntentKeyHashAsync(normalized.IntentKeyHash, cancellationToken);
            if (existing is not null)
            {
                return ResolveExistingRun(existing, normalized);
            }

            throw;
        }
    }

    public async Task<MigrationRunRecord?> GetAsync(
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        var run = await db.MigrationRuns
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == runId, cancellationToken);
        return run is null ? null : ToRecord(run);
    }

    public Task<MigrationRunRecord> ActivateAsync(
        Guid runId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(runId, MigrationRunState.Active, cancellationToken);

    public Task<MigrationRunRecord> CancelAsync(
        Guid runId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(runId, MigrationRunState.Cancelled, cancellationToken);

    public Task<MigrationRunRecord> CompleteAsync(
        Guid runId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(runId, MigrationRunState.Completed, cancellationToken);

    public Task<MigrationRunRecord> FailAsync(
        Guid runId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(runId, MigrationRunState.Failed, cancellationToken);

    public async Task<MigrationCrosswalkRecord> RecordCrosswalkAsync(
        RecordMigrationCrosswalkRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(request);
        var comparableEntityKind = normalized.EntityKind.Normalize(NormalizationForm.FormKC);
        if (string.Equals(
                comparableEntityKind,
                SqlCompanyHierarchyImportService.CompanyHierarchyEntityKind,
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                comparableEntityKind,
                SqlPendingIdentityImportService.PendingIdentityUserEntityKind,
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                comparableEntityKind,
                SqlCompanyMetadataImportService.CompanyMetadataEntityKind,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new MigrationCrosswalkConflictException(
                "Migration crosswalk cannot be recorded by this service.");
        }

        var run = await db.MigrationRuns
            .AsNoTracking()
            .SingleOrDefaultAsync(
            item => item.Id == normalized.RunId,
            cancellationToken);
        if (run is null)
        {
            throw new InvalidOperationException("Migration run was not found.");
        }

        var existing = await FindCrosswalkAsync(normalized, cancellationToken);
        if (existing is not null)
        {
            return ResolveExistingCrosswalk(existing, normalized);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var crosswalk = new MigrationCrosswalk
        {
            Id = Guid.NewGuid(),
            MigrationRunId = normalized.RunId,
            EntityKind = normalized.EntityKind,
            OpaqueReference = normalized.OpaqueReference,
            CounterpartReference = normalized.CounterpartReference,
            IntentFingerprint = normalized.IntentFingerprint,
            CreatedAtUtc = DateTime.UtcNow
        };

        try
        {
            // This conditional write is the arbitration point for a new key.
            // It holds the run-row write lock until the crosswalk insert commits,
            // so a terminal transition either commits first and rejects this
            // request, or follows a successfully committed crosswalk.
            var runWasOpen = await db.MigrationRuns
                .Where(item =>
                    item.Id == normalized.RunId &&
                    item.State != MigrationRunState.Cancelled &&
                    item.State != MigrationRunState.Completed &&
                    item.State != MigrationRunState.Failed)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(item => item.UpdatedAtUtc, DateTime.UtcNow),
                    cancellationToken);
            if (runWasOpen != 1)
            {
                throw new MigrationRunStateConflictException(
                    "Migration run state does not permit recording another crosswalk.");
            }

            db.MigrationCrosswalks.Add(crosswalk);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ToRecord(crosswalk);
        }
        catch (DbUpdateException)
        {
            // The composite unique index resolves competing writers. A fresh
            // read determines whether the completed write was equivalent.
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            existing = await FindCrosswalkAsync(normalized, cancellationToken);
            if (existing is not null)
            {
                return ResolveExistingCrosswalk(existing, normalized);
            }

            throw;
        }
    }

    public async Task<MigrationRunOperationAssociationRecord> AssociateOperationAsync(
        AssociateMigrationRunOperationRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(request);

        // Resolve durable history before current-state guards. A link that was
        // committed before a later terminal transition remains the one safe
        // replay result; a different counterpart is always a conflict.
        var existing = await FindOperationAssociationAsync(normalized, cancellationToken);
        if (existing.Count != 0)
        {
            return ResolveExistingOperationAssociation(existing, normalized);
        }

        if (!await db.MigrationRuns.AsNoTracking().AnyAsync(run => run.Id == normalized.RunId, cancellationToken))
        {
            throw new InvalidOperationException("Migration run was not found.");
        }

        if (!await db.BackgroundJobs.AsNoTracking().AnyAsync(job => job.Id == normalized.OperationId, cancellationToken))
        {
            throw new InvalidOperationException("Background operation was not found.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var association = new MigrationRunOperationAssociation
        {
            MigrationRunId = normalized.RunId,
            BackgroundJobId = normalized.OperationId,
            CreatedAtUtc = DateTime.UtcNow
        };

        try
        {
            // These conditional writes are the two durable arbitration points.
            // They use the existing run and operation rows so a terminal or
            // cancellation transition that wins first prevents a new link.
            var runWasOpen = await db.MigrationRuns
                .Where(run =>
                    run.Id == normalized.RunId &&
                    run.State != MigrationRunState.Cancelled &&
                    run.State != MigrationRunState.Completed &&
                    run.State != MigrationRunState.Failed)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(run => run.UpdatedAtUtc, DateTime.UtcNow),
                    cancellationToken);
            if (runWasOpen != 1)
            {
                throw new MigrationRunOperationStateConflictException(
                    "Migration run or background operation state does not permit association.");
            }

            var operationWasEligible = await db.BackgroundJobs
                .Where(job =>
                    job.Id == normalized.OperationId &&
                    job.CancellationRequestedAtUtc == null &&
                    (job.Status == BackgroundJobStatus.Queued ||
                     job.Status == BackgroundJobStatus.Running ||
                     job.Status == BackgroundJobStatus.RetryScheduled))
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(job => job.UpdatedAtUtc, DateTime.UtcNow),
                    cancellationToken);
            if (operationWasEligible != 1)
            {
                throw new MigrationRunOperationStateConflictException(
                    "Migration run or background operation state does not permit association.");
            }

            db.MigrationRunOperationAssociations.Add(association);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ToRecord(association);
        }
        catch (MigrationRunOperationStateConflictException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        catch (DbUpdateException)
        {
            // The two unique relationship constraints, not the pre-read,
            // arbitrate concurrent writers. Re-read after rollback to resolve
            // an equivalent retry or report a different counterpart.
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            existing = await FindOperationAssociationAsync(normalized, cancellationToken);
            if (existing.Count != 0)
            {
                return ResolveExistingOperationAssociation(existing, normalized);
            }

            throw;
        }
    }

    public async Task<MigrationRunArtifactAssociationRecord> LinkArtifactAsync(
        LinkMigrationRunArtifactRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(request);

        // Resolve durable history first so an exact retry never needs artifact
        // metadata or content, including the existing untyped Artifact.RunId.
        var existing = await FindArtifactAssociationAsync(normalized, cancellationToken);
        if (existing is not null)
        {
            return ResolveExistingArtifactAssociation(existing, normalized);
        }

        if (!await db.MigrationRuns.AsNoTracking().AnyAsync(run => run.Id == normalized.RunId, cancellationToken))
        {
            throw new InvalidOperationException("Migration run was not found.");
        }

        if (!await db.Artifacts.AsNoTracking().AnyAsync(artifact => artifact.Id == normalized.ArtifactId, cancellationToken))
        {
            throw new InvalidOperationException("Artifact was not found.");
        }

        var association = new MigrationRunArtifactAssociation
        {
            MigrationRunId = normalized.RunId,
            ArtifactId = normalized.ArtifactId,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.MigrationRunArtifactAssociations.Add(association);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ToRecord(association);
        }
        catch (DbUpdateException)
        {
            // The artifact primary key arbitrates concurrent attempts. Re-read
            // only the association to distinguish exact replay from conflict.
            db.ChangeTracker.Clear();
            existing = await FindArtifactAssociationAsync(normalized, cancellationToken);
            if (existing is not null)
            {
                return ResolveExistingArtifactAssociation(existing, normalized);
            }

            throw;
        }
    }

    public async Task<MigrationRunReconciliationRecord> RecordReconciliationAsync(
        RecordMigrationReconciliationRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(request);
        var existing = await FindReconciliationEnvelopeAsync(normalized.RunId, cancellationToken);
        if (existing is not null)
        {
            return ResolveExistingReconciliationEnvelope(existing, normalized);
        }

        if (!await db.MigrationRuns.AsNoTracking().AnyAsync(run => run.Id == normalized.RunId, cancellationToken))
        {
            throw new InvalidOperationException("Migration run was not found.");
        }

        if (normalized.EvidenceArtifactId is Guid evidenceArtifactId &&
            !await db.MigrationRunArtifactAssociations.AsNoTracking().AnyAsync(
                association =>
                    association.MigrationRunId == normalized.RunId &&
                    association.ArtifactId == evidenceArtifactId,
                cancellationToken))
        {
            throw new InvalidOperationException("Evidence artifact was not linked to migration run.");
        }

        var now = DateTime.UtcNow;
        var envelope = new MigrationRunReconciliationEnvelope
        {
            MigrationRunId = normalized.RunId,
            Outcome = normalized.Outcome,
            TotalCount = normalized.TotalCount,
            MatchedCount = normalized.MatchedCount,
            ExceptionCount = normalized.ExceptionCount,
            EvidenceArtifactId = normalized.EvidenceArtifactId,
            CreatedAtUtc = now,
            CompletedAtUtc = now
        };
        db.MigrationRunReconciliationEnvelopes.Add(envelope);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ToRecord(envelope);
        }
        catch (DbUpdateException)
        {
            // The run primary key permits only one immutable envelope. A
            // completed concurrent equivalent retry is safe; any difference
            // is a generic conflict without counterpart or exception detail.
            db.ChangeTracker.Clear();
            existing = await FindReconciliationEnvelopeAsync(normalized.RunId, cancellationToken);
            if (existing is not null)
            {
                return ResolveExistingReconciliationEnvelope(existing, normalized);
            }

            throw;
        }
    }

    private async Task<MigrationRunRecord> TransitionAsync(
        Guid runId,
        MigrationRunState nextState,
        CancellationToken cancellationToken)
    {
        var run = await db.MigrationRuns.SingleOrDefaultAsync(item => item.Id == runId, cancellationToken)
            ?? throw new InvalidOperationException("Migration run was not found.");
        if (!CanTransition(run.State, nextState))
        {
            throw new MigrationRunStateConflictException("Migration run state does not permit the requested transition.");
        }

        var now = DateTime.UtcNow;
        run.State = nextState;
        run.UpdatedAtUtc = now;
        if (nextState == MigrationRunState.Active)
        {
            run.ActivatedAtUtc = now;
        }
        else if (nextState == MigrationRunState.Cancelled)
        {
            run.CancellationRecordedAtUtc = now;
            run.TerminalAtUtc = now;
        }
        else
        {
            run.TerminalAtUtc = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        return ToRecord(run);
    }

    private async Task<MigrationRun?> FindRunByIntentKeyHashAsync(
        string intentKeyHash,
        CancellationToken cancellationToken) =>
        await db.MigrationRuns
            .AsNoTracking()
            .SingleOrDefaultAsync(run => run.IntentKeyHash == intentKeyHash, cancellationToken);

    private async Task<MigrationCrosswalk?> FindCrosswalkAsync(
        NormalizedCrosswalk request,
        CancellationToken cancellationToken) =>
        await db.MigrationCrosswalks
            .AsNoTracking()
            .SingleOrDefaultAsync(crosswalk =>
                crosswalk.MigrationRunId == request.RunId &&
                crosswalk.EntityKind == request.EntityKind &&
                crosswalk.OpaqueReference == request.OpaqueReference,
                cancellationToken);

    private async Task<IReadOnlyList<MigrationRunOperationAssociation>> FindOperationAssociationAsync(
        NormalizedOperationAssociation request,
        CancellationToken cancellationToken) =>
        await db.MigrationRunOperationAssociations
            .AsNoTracking()
            .Where(association =>
                association.MigrationRunId == request.RunId ||
                association.BackgroundJobId == request.OperationId)
            .ToListAsync(cancellationToken);

    private async Task<MigrationRunArtifactAssociation?> FindArtifactAssociationAsync(
        NormalizedArtifactAssociation request,
        CancellationToken cancellationToken) =>
        await db.MigrationRunArtifactAssociations
            .AsNoTracking()
            .SingleOrDefaultAsync(
                association => association.ArtifactId == request.ArtifactId,
                cancellationToken);

    private async Task<MigrationRunReconciliationEnvelope?> FindReconciliationEnvelopeAsync(
        Guid runId,
        CancellationToken cancellationToken) =>
        await db.MigrationRunReconciliationEnvelopes
            .AsNoTracking()
            .SingleOrDefaultAsync(envelope => envelope.MigrationRunId == runId, cancellationToken);

    private static MigrationRunRecord ResolveExistingRun(MigrationRun existing, NormalizedRun request)
    {
        if (!string.Equals(existing.IntentFingerprint, request.IntentFingerprint, StringComparison.Ordinal) ||
            !string.Equals(existing.ContractFingerprint, request.ContractFingerprint, StringComparison.Ordinal) ||
            !string.Equals(existing.MappingFingerprint, request.MappingFingerprint, StringComparison.Ordinal))
        {
            throw new MigrationRunIdempotencyConflictException(
                "Migration run intent key was already used with a different intent.");
        }

        return ToRecord(existing);
    }

    private static MigrationCrosswalkRecord ResolveExistingCrosswalk(
        MigrationCrosswalk existing,
        NormalizedCrosswalk request)
    {
        if (!string.Equals(existing.CounterpartReference, request.CounterpartReference, StringComparison.Ordinal) ||
            !string.Equals(existing.IntentFingerprint, request.IntentFingerprint, StringComparison.Ordinal))
        {
            throw new MigrationCrosswalkConflictException(
                "Migration crosswalk key was already used with a different intent.");
        }

        return ToRecord(existing, reusedExisting: true);
    }

    private static MigrationRunOperationAssociationRecord ResolveExistingOperationAssociation(
        IReadOnlyList<MigrationRunOperationAssociation> existing,
        NormalizedOperationAssociation request)
    {
        var exactMatch = existing.FirstOrDefault(association =>
            association.MigrationRunId == request.RunId &&
            association.BackgroundJobId == request.OperationId);
        if (existing.Count != 1 || exactMatch is null)
        {
            throw new MigrationRunOperationAssociationConflictException(
                "Migration run or background operation was already associated with a different counterpart.");
        }

        return ToRecord(exactMatch, reusedExisting: true);
    }

    private static MigrationRunArtifactAssociationRecord ResolveExistingArtifactAssociation(
        MigrationRunArtifactAssociation existing,
        NormalizedArtifactAssociation request)
    {
        if (existing.MigrationRunId != request.RunId)
        {
            throw new MigrationRunArtifactAssociationConflictException(
                "Migration run or artifact was already associated with a different counterpart.");
        }

        return ToRecord(existing, reusedExisting: true);
    }

    private static MigrationRunReconciliationRecord ResolveExistingReconciliationEnvelope(
        MigrationRunReconciliationEnvelope existing,
        NormalizedReconciliation request)
    {
        if (existing.Outcome != request.Outcome ||
            existing.TotalCount != request.TotalCount ||
            existing.MatchedCount != request.MatchedCount ||
            existing.ExceptionCount != request.ExceptionCount ||
            existing.EvidenceArtifactId != request.EvidenceArtifactId)
        {
            throw new MigrationRunReconciliationConflictException(
                "Migration run reconciliation outcome conflicts with existing durable envelope.");
        }

        return ToRecord(existing, reusedExisting: true);
    }

    private static bool CanTransition(MigrationRunState current, MigrationRunState next) =>
        (current, next) switch
        {
            (MigrationRunState.Created, MigrationRunState.Active) => true,
            (MigrationRunState.Created, MigrationRunState.Cancelled) => true,
            (MigrationRunState.Active, MigrationRunState.Cancelled) => true,
            (MigrationRunState.Active, MigrationRunState.Completed) => true,
            (MigrationRunState.Active, MigrationRunState.Failed) => true,
            _ => false
        };

    private static NormalizedRun Normalize(CreateMigrationRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new NormalizedRun(
            CreateFingerprint(NormalizeRequired(request.IntentKey, MaxIntentKeyLength, nameof(request.IntentKey))),
            NormalizeRequired(request.IntentFingerprint, MaxFingerprintLength, nameof(request.IntentFingerprint)),
            NormalizeRequired(request.ContractFingerprint, MaxFingerprintLength, nameof(request.ContractFingerprint)),
            NormalizeRequired(request.MappingFingerprint, MaxFingerprintLength, nameof(request.MappingFingerprint)));
    }

    private static NormalizedCrosswalk Normalize(RecordMigrationCrosswalkRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RunId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(request.RunId), "Migration run id must be supplied.");
        }

        return new NormalizedCrosswalk(
            request.RunId,
            NormalizeRequired(request.EntityKind, MaxEntityKindLength, nameof(request.EntityKind)),
            NormalizeRequired(request.OpaqueReference, MaxReferenceLength, nameof(request.OpaqueReference)),
            NormalizeRequired(request.CounterpartReference, MaxReferenceLength, nameof(request.CounterpartReference)),
            NormalizeRequired(request.IntentFingerprint, MaxFingerprintLength, nameof(request.IntentFingerprint)));
    }

    private static NormalizedOperationAssociation Normalize(AssociateMigrationRunOperationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RunId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(request.RunId), "Migration run id must be supplied.");
        }

        if (request.OperationId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(request.OperationId), "Background operation id must be supplied.");
        }

        return new NormalizedOperationAssociation(request.RunId, request.OperationId);
    }

    private static NormalizedArtifactAssociation Normalize(LinkMigrationRunArtifactRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RunId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(request.RunId), "Migration run id must be supplied.");
        }

        if (request.ArtifactId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(request.ArtifactId), "Artifact id must be supplied.");
        }

        return new NormalizedArtifactAssociation(request.RunId, request.ArtifactId);
    }

    private static NormalizedReconciliation Normalize(RecordMigrationReconciliationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RunId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(request.RunId), "Migration run id must be supplied.");
        }

        if (!Enum.IsDefined(request.Outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(request.Outcome), "Reconciliation outcome must be recognized.");
        }

        if (request.TotalCount < 0 ||
            request.MatchedCount < 0 ||
            request.ExceptionCount < 0 ||
            request.MatchedCount + request.ExceptionCount > request.TotalCount)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Reconciliation aggregate counts are invalid.");
        }

        if (request.EvidenceArtifactId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(request.EvidenceArtifactId), "Evidence artifact id must not be empty.");
        }

        return new NormalizedReconciliation(
            request.RunId,
            request.Outcome,
            request.TotalCount,
            request.MatchedCount,
            request.ExceptionCount,
            request.EvidenceArtifactId);
    }

    private static string NormalizeRequired(string? value, int maximumLength, string parameterName)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > maximumLength)
        {
            throw new ArgumentOutOfRangeException(parameterName, $"Value must contain between 1 and {maximumLength} characters.");
        }

        return normalized;
    }

    private static string CreateFingerprint(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static MigrationRunRecord ToRecord(MigrationRun run) =>
        new(
            run.Id,
            run.State,
            run.CreatedAtUtc,
            run.ActivatedAtUtc,
            run.CancellationRecordedAtUtc,
            run.TerminalAtUtc);

    private static MigrationCrosswalkRecord ToRecord(MigrationCrosswalk crosswalk, bool reusedExisting = false) =>
        new(crosswalk.Id, crosswalk.MigrationRunId, crosswalk.CreatedAtUtc, reusedExisting);

    private static MigrationRunOperationAssociationRecord ToRecord(
        MigrationRunOperationAssociation association,
        bool reusedExisting = false) =>
        new(
            association.MigrationRunId,
            association.BackgroundJobId,
            association.CreatedAtUtc,
            reusedExisting);

    private static MigrationRunArtifactAssociationRecord ToRecord(
        MigrationRunArtifactAssociation association,
        bool reusedExisting = false) =>
        new(
            association.MigrationRunId,
            association.ArtifactId,
            association.CreatedAtUtc,
            reusedExisting);

    private static MigrationRunReconciliationRecord ToRecord(
        MigrationRunReconciliationEnvelope envelope,
        bool reusedExisting = false) =>
        new(
            envelope.MigrationRunId,
            envelope.Outcome,
            envelope.TotalCount,
            envelope.MatchedCount,
            envelope.ExceptionCount,
            envelope.EvidenceArtifactId,
            envelope.CreatedAtUtc,
            envelope.CompletedAtUtc,
            reusedExisting);

    private sealed record NormalizedRun(
        string IntentKeyHash,
        string IntentFingerprint,
        string ContractFingerprint,
        string MappingFingerprint);

    private sealed record NormalizedCrosswalk(
        Guid RunId,
        string EntityKind,
        string OpaqueReference,
        string CounterpartReference,
        string IntentFingerprint);

    private sealed record NormalizedOperationAssociation(Guid RunId, Guid OperationId);

    private sealed record NormalizedArtifactAssociation(Guid RunId, Guid ArtifactId);

    private sealed record NormalizedReconciliation(
        Guid RunId,
        MigrationReconciliationOutcome Outcome,
        int TotalCount,
        int MatchedCount,
        int ExceptionCount,
        Guid? EvidenceArtifactId);
}
