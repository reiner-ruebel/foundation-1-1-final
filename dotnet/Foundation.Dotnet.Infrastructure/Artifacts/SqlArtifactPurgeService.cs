using System.Data;
using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class SqlArtifactPurgeService(
    FoundationDbContext db,
    IArtifactPurgeAuthorizer authorizer,
    IEnumerable<IArtifactLifecycleReferenceVeto> referenceVetoes,
    IEnumerable<IArtifactRetentionVeto> retentionVetoes,
    IOptions<FoundationArtifactOptions> options,
    TimeProvider? clock = null) : IArtifactPurgeService
{
    private readonly TimeProvider clock = clock ?? TimeProvider.System;

    public async Task<ArtifactPurgeResult> PurgeAsync(
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsValid(request))
        {
            return Failed(request, ArtifactPurgeFailure.InvalidRequest);
        }

        var existing = await FindReceiptAsync(request, cancellationToken);
        if (existing is not null)
        {
            return await ReplayAsync(existing, request, cancellationToken);
        }

        var artifact = await db.Artifacts
            .AsNoTracking()
            .Where(item => item.Id == request.ArtifactId)
            .Select(item => MapMetadata(item))
            .SingleOrDefaultAsync(cancellationToken);
        if (artifact is null)
        {
            return Failed(request, ArtifactPurgeFailure.NotFound);
        }

        var authorization = await authorizer.AuthorizeAsync(artifact, request, cancellationToken);
        if (!authorization.Allowed || !IsActor(authorization.ActorUserId) ||
            (request.ManualRetentionOverride && !authorization.MayOverrideRetention))
        {
            return Failed(request, ArtifactPurgeFailure.NotAuthorized);
        }

        if (artifact.Status != ArtifactStatus.Deleted || artifact.DeletedAtUtc is null)
        {
            return Failed(request, ArtifactPurgeFailure.InvalidState);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (!request.ManualRetentionOverride && now < request.EligibleAtUtc)
        {
            return Failed(request, ArtifactPurgeFailure.RetentionNotElapsed);
        }

        if (artifact.StorageKind is ArtifactStorageKind.ExternalUrl or ArtifactStorageKind.Opaque)
        {
            return Failed(request, ArtifactPurgeFailure.UnsupportedStorage);
        }

        var referenceCodes = await GetReferenceVetoCodesAsync(artifact, cancellationToken);
        if (await ArtifactReusableReferenceGuard.IsHeldAsync(db, artifact.Id, cancellationToken))
            return Failed(request, ArtifactPurgeFailure.ActiveReference, ["ReusableSourceReference"]);
        if (referenceCodes.Count > 0)
        {
            return Failed(request, ArtifactPurgeFailure.ActiveReference, referenceCodes);
        }

        var retentionCodes = await GetRetentionVetoCodesAsync(artifact, cancellationToken);
        if (retentionCodes.Count > 0)
        {
            return Failed(request, ArtifactPurgeFailure.RetentionHold, retentionCodes);
        }

        IDbContextTransaction? transaction = null;
        try
        {
            if (db.Database.IsRelational())
            {
                transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                await db.Artifacts.Where(x => x.Id == request.ArtifactId).ExecuteUpdateAsync(
                    setters => setters.SetProperty(x => x.UpdatedAtUtc, x => x.UpdatedAtUtc), cancellationToken);
            }

            DetachTrackedArtifactGraph(request.ArtifactId);
            var tracked = await db.Artifacts
                .Include(item => item.Content)
                .Include(item => item.LifecycleActivities)
                .SingleOrDefaultAsync(
                    item => item.Id == request.ArtifactId && item.Status == ArtifactStatus.Deleted,
                    cancellationToken);
            if (tracked is null || tracked.DeletedAtUtc is null)
            {
                if (transaction is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }

                return await ResolveConcurrentOutcomeAsync(request, cancellationToken);
            }

            var current = MapMetadata(tracked);
            if (current.StorageKind is ArtifactStorageKind.ExternalUrl or ArtifactStorageKind.Opaque)
            {
                if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                return Failed(request, ArtifactPurgeFailure.UnsupportedStorage);
            }
            var currentAuthorization = await authorizer.AuthorizeAsync(current, request, cancellationToken);
            if (!currentAuthorization.Allowed || !IsActor(currentAuthorization.ActorUserId) ||
                (request.ManualRetentionOverride && !currentAuthorization.MayOverrideRetention))
            {
                if (transaction is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }

                return Failed(request, ArtifactPurgeFailure.NotAuthorized);
            }

            var currentReferenceCodes = await GetReferenceVetoCodesAsync(current, cancellationToken);
            if (await ArtifactReusableReferenceGuard.IsHeldAsync(db, current.Id, cancellationToken))
            {
                if (transaction is not null) await transaction.RollbackAsync(CancellationToken.None);
                return Failed(request, ArtifactPurgeFailure.ActiveReference, ["ReusableSourceReference"]);
            }
            if (currentReferenceCodes.Count > 0)
            {
                if (transaction is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }

                return Failed(request, ArtifactPurgeFailure.ActiveReference, currentReferenceCodes);
            }

            var currentRetentionCodes = await GetRetentionVetoCodesAsync(current, cancellationToken);
            if (currentRetentionCodes.Count > 0)
            {
                if (transaction is not null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }

                return Failed(request, ArtifactPurgeFailure.RetentionHold, currentRetentionCodes);
            }

            var stagedFile = StageManagedFile(tracked);
            var receipt = CreateReceipt(tracked, request, currentAuthorization.ActorUserId, now, stagedFile is null);
            db.ArtifactPurgeReceipts.Add(receipt);
            db.Artifacts.Remove(tracked);
            await db.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                await transaction.DisposeAsync();
                transaction = null;
            }

            return await CompletePhysicalCleanupAsync(receipt, request, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            db.ChangeTracker.Clear();
            throw;
        }
        catch (Exception)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            db.ChangeTracker.Clear();
            return await ResolveConcurrentOutcomeAsync(request, cancellationToken);
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<ArtifactPurgeReceiptDto?> GetReceiptAsync(
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsValid(request))
        {
            return null;
        }

        var receipt = await FindReceiptAsync(request, cancellationToken);
        if (receipt is null || !Matches(receipt, request))
        {
            return null;
        }

        var dto = MapReceipt(receipt);
        var authorization = await authorizer.AuthorizeReplayAsync(dto, request, cancellationToken);
        return authorization.Allowed && IsActor(authorization.ActorUserId) && IsActor(dto.ActorUserId)
            ? dto
            : null;
    }

    private async Task<ArtifactPurgeResult> ReplayAsync(
        ArtifactPurgeReceipt receipt,
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken)
    {
        if (!Matches(receipt, request))
        {
            return Failed(request, ArtifactPurgeFailure.RequestConflict);
        }

        var dto = MapReceipt(receipt);
        var authorization = await authorizer.AuthorizeReplayAsync(dto, request, cancellationToken);
        if (!authorization.Allowed || !IsActor(authorization.ActorUserId) || !IsActor(dto.ActorUserId) ||
            (request.ManualRetentionOverride && !authorization.MayOverrideRetention))
        {
            return Failed(request, ArtifactPurgeFailure.NotAuthorized);
        }

        return await CompletePhysicalCleanupAsync(receipt, request, cancellationToken);
    }

    private async Task<ArtifactPurgeResult> ResolveConcurrentOutcomeAsync(
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var receipt = await FindReceiptAsync(request, cancellationToken);
        return receipt is null
            ? Failed(request, ArtifactPurgeFailure.PersistenceFailure)
            : await ReplayAsync(receipt, request, cancellationToken);
    }

    private async Task<ArtifactPurgeResult> CompletePhysicalCleanupAsync(
        ArtifactPurgeReceipt receipt,
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken)
    {
        if (receipt.PhysicalCleanupCompleted)
        {
            return Succeeded(request, receipt);
        }

        var receiptDto = MapReceipt(receipt);
        var authorization = await authorizer.AuthorizeReplayAsync(receiptDto, request, cancellationToken);
        if (!authorization.Allowed || !IsActor(authorization.ActorUserId) || !IsActor(receiptDto.ActorUserId) ||
            (request.ManualRetentionOverride && !authorization.MayOverrideRetention))
        {
            return Failed(request, ArtifactPurgeFailure.NotAuthorized, receipt: receiptDto);
        }

        var purgedArtifact = MapPurgedMetadata(receipt);
        var referenceCodes = await GetReferenceVetoCodesAsync(purgedArtifact, cancellationToken);
        if (referenceCodes.Count > 0)
        {
            return Failed(request, ArtifactPurgeFailure.ActiveReference, referenceCodes, receiptDto);
        }

        var retentionCodes = await GetRetentionVetoCodesAsync(purgedArtifact, cancellationToken);
        if (retentionCodes.Count > 0)
        {
            return Failed(request, ArtifactPurgeFailure.RetentionHold, retentionCodes, receiptDto);
        }

        try
        {
            var quarantinePath = ResolveQuarantinePath(receipt.ArtifactId);
            File.Delete(quarantinePath);

            receipt.PhysicalCleanupCompleted = true;
            receipt.PhysicalCleanupCompletedAtUtc = clock.GetUtcNow().UtcDateTime;
            db.ArtifactPurgeReceipts.Update(receipt);
            await db.SaveChangesAsync(cancellationToken);
            return Succeeded(request, receipt);
        }
        catch (OperationCanceledException)
        {
            db.ChangeTracker.Clear();
            throw;
        }
        catch (Exception)
        {
            db.ChangeTracker.Clear();
            var durable = await FindReceiptAsync(request, cancellationToken) ?? receipt;
            return Failed(request, ArtifactPurgeFailure.CleanupPending, receipt: MapReceipt(durable));
        }
    }

    private string? StageManagedFile(Artifact artifact)
    {
        if (artifact.StorageKind != ArtifactStorageKind.FilePath)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(artifact.StoragePath))
        {
            throw new InvalidOperationException("A managed file artifact has no storage path.");
        }

        var source = ResolveManagedPath(artifact.StoragePath);
        var quarantine = ResolveQuarantinePath(artifact.Id);
        var sourceExists = FileExistsStrict(source);
        var quarantineExists = FileExistsStrict(quarantine);
        if (sourceExists && quarantineExists)
        {
            throw new InvalidOperationException("Both the managed source and purge quarantine file exist.");
        }

        if (sourceExists)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(quarantine)!);
            source = ResolveManagedPath(artifact.StoragePath);
            quarantine = ResolveQuarantinePath(artifact.Id);
            File.Move(source, quarantine, false);
            quarantineExists = FileExistsStrict(quarantine);
        }

        return quarantineExists ? quarantine : null;
    }

    private string ResolveManagedPath(string storagePath)
    {
        var artifactOptions = options.Value;
        var root = Path.GetFullPath(artifactOptions.FileStorageRootPath);
        var fullPath = Path.IsPathRooted(storagePath)
            ? Path.GetFullPath(storagePath)
            : Path.GetFullPath(Path.Combine(root, storagePath));
        var relative = Path.GetRelativePath(root, fullPath);
        if (Path.IsPathRooted(relative) ||
            relative.Equals("..", StringComparison.Ordinal) ||
            relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
            relative.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Artifact file path must stay inside the configured storage root.");
        }

        EnsureNoReparsePoints(root, fullPath);

        return fullPath;
    }

    private string ResolveQuarantinePath(Guid artifactId)
    {
        return ResolveManagedPath(Path.Combine(".purge", $"{artifactId:N}.pending"));
    }

    private static bool FileExistsStrict(string path)
    {
        try
        {
            using var handle = File.OpenHandle(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }

    private static void EnsureNoReparsePoints(string root, string fullPath)
    {
        var relative = Path.GetRelativePath(root, fullPath);
        var current = root;
        RejectReparsePoint(current);
        foreach (var segment in relative.Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            RejectReparsePoint(current);
        }
    }

    private static void RejectReparsePoint(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException(
                    "Artifact file paths cannot traverse symbolic links, junctions, or other reparse points.");
            }
        }
        catch (FileNotFoundException)
        {
        }
        catch (DirectoryNotFoundException)
        {
        }
    }

    private async Task<List<string>> GetReferenceVetoCodesAsync(
        ArtifactMetadataDto artifact,
        CancellationToken cancellationToken)
    {
        var codes = new List<string>();
        foreach (var veto in referenceVetoes)
        {
            var result = await veto.GetVetoAsync(artifact, ArtifactLifecycleAction.Remove, cancellationToken);
            if (result is not null)
            {
                codes.Add(result.Code);
            }
        }

        return NormalizeCodes(codes);
    }

    private async Task<List<string>> GetRetentionVetoCodesAsync(
        ArtifactMetadataDto artifact,
        CancellationToken cancellationToken)
    {
        var codes = new List<string>();
        foreach (var veto in retentionVetoes)
        {
            var result = await veto.GetVetoAsync(artifact, cancellationToken);
            if (result is not null)
            {
                codes.Add(result.Code);
            }
        }

        return NormalizeCodes(codes);
    }

    private Task<ArtifactPurgeReceipt?> FindReceiptAsync(
        ArtifactPurgeRequest request,
        CancellationToken cancellationToken) =>
        db.ArtifactPurgeReceipts.FirstOrDefaultAsync(
            item => item.ArtifactId == request.ArtifactId || item.RequestId == request.RequestId,
            cancellationToken);

    private void DetachTrackedArtifactGraph(Guid artifactId)
    {
        foreach (var entry in db.ChangeTracker.Entries<ArtifactLifecycleActivity>()
                     .Where(entry => entry.Entity.ArtifactId == artifactId))
        {
            entry.State = EntityState.Detached;
        }

        foreach (var entry in db.ChangeTracker.Entries<ArtifactContent>()
                     .Where(entry => entry.Entity.ArtifactId == artifactId))
        {
            entry.State = EntityState.Detached;
        }

        foreach (var entry in db.ChangeTracker.Entries<Artifact>()
                     .Where(entry => entry.Entity.Id == artifactId))
        {
            entry.State = EntityState.Detached;
        }
    }

    private static ArtifactPurgeReceipt CreateReceipt(
        Artifact artifact,
        ArtifactPurgeRequest request,
        string? actorUserId,
        DateTime now,
        bool cleanupCompleted) =>
        new()
        {
            Id = Guid.NewGuid(),
            ArtifactId = artifact.Id,
            RequestId = request.RequestId,
            StorageKind = artifact.StorageKind,
            ArtifactType = artifact.ArtifactType.ToString(),
            JobId = artifact.JobId,
            Producer = artifact.Producer,
            RetentionCategory = artifact.RetentionCategory,
            ContentHash = artifact.ContentHash,
            ActorUserId = actorUserId!.Trim(),
            PolicyCode = request.PolicyCode.Trim(),
            ReasonCode = request.ReasonCode.Trim(),
            ManualRetentionOverride = request.ManualRetentionOverride,
            EligibleAtUtc = request.EligibleAtUtc,
            DeletedAtUtc = artifact.DeletedAtUtc!.Value,
            PurgedAtUtc = now,
            PhysicalCleanupCompleted = cleanupCompleted,
            PhysicalCleanupCompletedAtUtc = cleanupCompleted ? now : null
        };

    private static bool Matches(ArtifactPurgeReceipt receipt, ArtifactPurgeRequest request) =>
        receipt.ArtifactId == request.ArtifactId &&
        receipt.RequestId == request.RequestId &&
        string.Equals(receipt.PolicyCode, request.PolicyCode.Trim(), StringComparison.Ordinal) &&
        string.Equals(receipt.ReasonCode, request.ReasonCode.Trim(), StringComparison.Ordinal) &&
        receipt.ManualRetentionOverride == request.ManualRetentionOverride &&
        receipt.EligibleAtUtc == request.EligibleAtUtc;

    private static ArtifactPurgeReceiptDto MapReceipt(ArtifactPurgeReceipt receipt) =>
        new(
            receipt.Id,
            receipt.ArtifactId,
            receipt.RequestId,
            receipt.StorageKind,
            receipt.ArtifactType,
            receipt.JobId,
            receipt.Producer,
            receipt.RetentionCategory,
            receipt.ContentHash,
            receipt.ActorUserId,
            receipt.PolicyCode,
            receipt.ReasonCode,
            receipt.ManualRetentionOverride,
            receipt.EligibleAtUtc,
            receipt.DeletedAtUtc,
            receipt.PurgedAtUtc,
            receipt.PhysicalCleanupCompleted,
            receipt.PhysicalCleanupCompletedAtUtc);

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

    private static ArtifactMetadataDto MapPurgedMetadata(ArtifactPurgeReceipt receipt) =>
        new(
            Id: receipt.ArtifactId,
            ArtifactType: Enum.TryParse<ArtifactType>(receipt.ArtifactType, out var artifactType)
                ? artifactType
                : ArtifactType.Other,
            StorageKind: receipt.StorageKind,
            Status: ArtifactStatus.Deleted,
            Title: null,
            Description: null,
            Group: null,
            TagsJson: null,
            MimeType: null,
            FileName: null,
            FileExtension: null,
            StoragePath: null,
            ExternalUrl: null,
            ContentLength: null,
            ContentHash: receipt.ContentHash,
            RunId: null,
            JobId: receipt.JobId,
            ParentArtifactId: null,
            CorrelationId: null,
            TraceId: null,
            RequestId: null,
            Producer: receipt.Producer,
            ProducerVersion: null,
            MetadataJson: null,
            RetentionCategory: receipt.RetentionCategory,
            ExpiresAtUtc: null,
            CreatedByUserId: receipt.ActorUserId,
            CreatedByUserName: null,
            CreatedByCompanyId: null,
            CreatedByCompanyName: null,
            CreatedAtUtc: receipt.PurgedAtUtc,
            UpdatedAtUtc: receipt.PurgedAtUtc,
            AvailableAtUtc: null,
            DeletedAtUtc: receipt.DeletedAtUtc);

    private static List<string> NormalizeCodes(IEnumerable<string> codes) =>
        codes
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => Truncate(code.Trim(), 64)!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToList();

    private static bool IsValid(ArtifactPurgeRequest request) =>
        request.ArtifactId != Guid.Empty &&
        request.RequestId != Guid.Empty &&
        request.EligibleAtUtc.Kind == DateTimeKind.Utc &&
        IsCode(request.PolicyCode) &&
        IsCode(request.ReasonCode);

    private static bool IsCode(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 64 &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');

    private static bool IsActor(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 128;

    private static string? Truncate(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) || value.Length <= maxLength ? value : value[..maxLength];

    private static ArtifactPurgeResult Succeeded(ArtifactPurgeRequest request, ArtifactPurgeReceipt receipt) =>
        new(request.ArtifactId, request.RequestId, true, ArtifactPurgeFailure.None, MapReceipt(receipt), []);

    private static ArtifactPurgeResult Failed(
        ArtifactPurgeRequest request,
        ArtifactPurgeFailure failure,
        IReadOnlyList<string>? vetoCodes = null,
        ArtifactPurgeReceiptDto? receipt = null) =>
        new(request.ArtifactId, request.RequestId, false, failure, receipt, vetoCodes ?? []);
}
