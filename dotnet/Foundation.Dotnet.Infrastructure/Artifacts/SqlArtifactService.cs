using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;
using System.Data;
using Microsoft.EntityFrameworkCore.Storage;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class SqlArtifactService(
    FoundationDbContext db,
    IOptions<FoundationArtifactOptions> options,
    ICurrentExecutionContext? executionContext = null) : IArtifactService, IArtifactPublicationService, IArtifactProvisionalContentService
{
    private const int MaxTake = 250;

    public async Task<Guid> CreateAsync(
        CreateArtifactRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var artifactOptions = options.Value;
        if (!artifactOptions.Enabled)
        {
            throw new InvalidOperationException("Foundation artifacts are disabled.");
        }

        var storageKind = request.StorageKind ?? artifactOptions.DefaultStorageKind;
        var now = DateTime.UtcNow;
        var fileName = ResolveFileName(request);
        var extension = Path.GetExtension(fileName);
        ValidateStorageRequest(request, storageKind, artifactOptions, extension);

        var contentBytes = ResolveContentBytes(request);
        var contentLength = contentBytes?.LongLength ?? request.ContentLength;
        var contentHash = contentBytes is null
            ? request.ContentHash
            : Convert.ToHexString(SHA256.HashData(contentBytes));
        if (storageKind == ArtifactStorageKind.Database &&
            contentBytes is not null &&
            contentBytes.Length > artifactOptions.MaxDatabaseContentBytes)
        {
            throw new InvalidOperationException(
                $"Database artifact content exceeds Foundation:Artifacts:MaxDatabaseContentBytes ({artifactOptions.MaxDatabaseContentBytes}).");
        }

        if (storageKind == ArtifactStorageKind.FilePath && request.StoragePath is not null)
        {
            ValidateFilePath(request.StoragePath, artifactOptions, extension);
            if (contentBytes is null && (contentLength is null || string.IsNullOrWhiteSpace(contentHash)))
            {
                var descriptor = await ReadFileDescriptorAsync(request.StoragePath, artifactOptions, cancellationToken);
                contentLength ??= descriptor.Length;
                contentHash ??= descriptor.Hash;
            }
        }

        var artifact = new Artifact
        {
            Id = Guid.NewGuid(),
            ArtifactType = request.ArtifactType,
            StorageKind = storageKind,
            Status = request.Status,
            Title = Truncate(request.Title, 512),
            Description = Truncate(request.Description, 2048),
            Group = Truncate(request.Group, 256),
            TagsJson = request.TagsJson,
            MimeType = Truncate(request.MimeType ?? InferMimeType(extension, request.ArtifactType), 256),
            FileName = Truncate(fileName, 512),
            FileExtension = Truncate(extension, 32),
            StoragePath = Truncate(request.StoragePath, 2048),
            ExternalUrl = Truncate(request.ExternalUrl, 2048),
            ContentLength = contentLength,
            ContentHash = contentHash,
            AcquisitionKeyHash = Truncate(request.AcquisitionKeyHash, 64),
            RunId = Truncate(request.RunId, 256),
            JobId = request.JobId,
            ParentArtifactId = request.ParentArtifactId,
            CorrelationId = executionContext?.CorrelationId,
            TraceId = executionContext?.TraceId,
            RequestId = executionContext?.RequestId,
            Producer = Truncate(request.Producer, 128),
            ProducerVersion = Truncate(request.ProducerVersion, 128),
            MetadataJson = request.MetadataJson,
            RetentionCategory = Truncate(request.RetentionCategory, 64) ?? artifactOptions.DefaultRetentionCategory,
            ExpiresAtUtc = request.ExpiresAtUtc,
            CreatedByUserId = executionContext?.UserId,
            CreatedByUserName = executionContext?.UserName,
            CreatedByCompanyId = executionContext?.CompanyId,
            CreatedByCompanyName = executionContext?.CompanyName,
            OriginalActorUserId = executionContext?.ImpersonationContext?.OriginalActorUserId.ToString("D"),
            EffectiveSubjectUserId = executionContext?.ImpersonationContext?.EffectiveSubjectUserId.ToString("D"),
            ImpersonationSessionId = executionContext?.ImpersonationContext?.ImpersonationSessionId,
            ImpersonationStartedAtUtc = executionContext?.ImpersonationContext?.StartedAtUtc,
            ImpersonationStartReason = executionContext?.ImpersonationContext?.StartReason,
            ImpersonationCorrelationId = executionContext?.ImpersonationContext?.CorrelationId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            AvailableAtUtc = request.Status == ArtifactStatus.Available ? now : null
        };

        db.Artifacts.Add(artifact);

        if (storageKind == ArtifactStorageKind.Database)
        {
            db.ArtifactContents.Add(new ArtifactContent
            {
                Id = Guid.NewGuid(),
                ArtifactId = artifact.Id,
                ContentText = request.ContentText,
                ContentBytes = request.ContentBytes,
                CreatedAtUtc = now
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        return artifact.Id;
    }

    public Task<ArtifactMetadataDto?> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        db.Artifacts
            .AsNoTracking()
            .Where(artifact => artifact.Id == id)
            .Select(artifact => MapMetadata(artifact))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<ArtifactMetadataDto>> QueryAsync(
        ArtifactQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var skip = Math.Max(0, request.Skip);
        var take = request.CompleteResult
            ? Math.Max(1, request.Take)
            : Math.Clamp(request.Take <= 0 ? 50 : request.Take, 1, MaxTake);
        var query = ApplyFilters(db.Artifacts.AsNoTracking(), request);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(artifact => artifact.CreatedAtUtc)
            .ThenByDescending(artifact => artifact.Id)
            .Skip(skip)
            .Take(take)
            .Select(artifact => MapMetadata(artifact))
            .ToListAsync(cancellationToken);

        return new PagedResult<ArtifactMetadataDto>(items, total, skip, take);
    }

    public async Task<ArtifactContentResult?> GetContentAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await GetContentAsync(id, ArtifactStatus.Available, cancellationToken);

    public async Task<ArtifactContentResult?> GetCreatedContentAsync(
        Guid artifactId,
        CancellationToken cancellationToken = default) =>
        await GetContentAsync(artifactId, ArtifactStatus.Created, cancellationToken);

    private async Task<ArtifactContentResult?> GetContentAsync(
        Guid id,
        ArtifactStatus requiredStatus,
        CancellationToken cancellationToken)
    {
        var artifact = await db.Artifacts
            .Include(artifact => artifact.Content)
            .AsNoTracking()
            .FirstOrDefaultAsync(artifact => artifact.Id == id, cancellationToken);

        if (artifact is null || artifact.Status != requiredStatus)
        {
            return null;
        }

        if (artifact.StorageKind == ArtifactStorageKind.Database)
        {
            return new ArtifactContentResult(
                artifact.Id,
                artifact.StorageKind,
                artifact.ArtifactType,
                artifact.FileName,
                artifact.MimeType,
                artifact.Content?.ContentText,
                artifact.Content?.ContentBytes,
                null);
        }

        if (artifact.StorageKind == ArtifactStorageKind.FilePath && artifact.StoragePath is not null)
        {
            var bytes = await TryReadFileBytesAsync(artifact.StoragePath, options.Value, cancellationToken);
            return bytes is null
                ? null
                : new ArtifactContentResult(
                    artifact.Id,
                    artifact.StorageKind,
                    artifact.ArtifactType,
                    artifact.FileName,
                    artifact.MimeType,
                    null,
                    bytes,
                    null);
        }

        if (artifact.StorageKind == ArtifactStorageKind.ExternalUrl)
        {
            return new ArtifactContentResult(
                artifact.Id,
                artifact.StorageKind,
                artifact.ArtifactType,
                artifact.FileName,
                artifact.MimeType,
                null,
                null,
                artifact.ExternalUrl);
        }

        return null;
    }

    public async Task<bool> ArchiveAsync(
        Guid id,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (db.Database.IsRelational())
            return await ArchiveRelationalAsync(id, reason, cancellationToken);
        if (await ArtifactReusableReferenceGuard.IsHeldAsync(db, id, cancellationToken)) return false;
        var artifact = await db.Artifacts.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (artifact is null)
        {
            return false;
        }

        var now = DateTime.UtcNow;
        artifact.Status = ArtifactStatus.Deleted;
        artifact.DeletedAtUtc = now;
        artifact.UpdatedAtUtc = now;
        if (!string.IsNullOrWhiteSpace(reason))
        {
            var metadata = string.IsNullOrWhiteSpace(artifact.MetadataJson)
                ? "{}"
                : artifact.MetadataJson;
            artifact.MetadataJson = MergeArchiveReason(metadata, reason, now);
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<bool> ArchiveRelationalAsync(Guid id, string? reason, CancellationToken token)
    {
        if (db.Database.CurrentTransaction is not null || db.Database.CreateExecutionStrategy().RetriesOnFailure)
            throw new ArtifactReferenceException("artifact-archive-context-rejected");
        var entry = db.ChangeTracker.Entries<Artifact>().SingleOrDefault(x => x.Entity.Id == id);
        string[] guardedProperties = [nameof(Artifact.Status), nameof(Artifact.DeletedAtUtc), nameof(Artifact.UpdatedAtUtc), nameof(Artifact.MetadataJson)];
        if (entry is not null && (entry.State is EntityState.Added or EntityState.Deleted ||
            guardedProperties.Any(name => entry.Property(name).IsModified)))
            throw new ArtifactReferenceException("artifact-archive-pending-source-change-rejected");
        IDbContextTransaction? transaction = null;
        bool commitStarted = false;
        bool archived = false;
        Artifact? current = null;
        string? metadata = null;
        var now = DateTime.UtcNow;
        Exception? failure = null;
        try
        {
            transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
            // Every direct archive uses the same artifact-first fence as registration;
            // a preflight-only check for registered sources leaves a registration race.
            await db.Artifacts.Where(x => x.Id == id).ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.UpdatedAtUtc, x => x.UpdatedAtUtc), token);
            current = await db.Artifacts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
            if (current is null || await ArtifactReusableReferenceGuard.IsHeldAsync(db, id, token))
                await transaction.RollbackAsync(CancellationToken.None);
            else
            {
                metadata = string.IsNullOrWhiteSpace(reason) ? current.MetadataJson :
                    MergeArchiveReason(string.IsNullOrWhiteSpace(current.MetadataJson) ? "{}" : current.MetadataJson, reason, now);
                archived = await db.Artifacts.Where(x => x.Id == id).ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, ArtifactStatus.Deleted).SetProperty(x => x.DeletedAtUtc, now)
                    .SetProperty(x => x.UpdatedAtUtc, now).SetProperty(x => x.MetadataJson, metadata), token) == 1;
                token.ThrowIfCancellationRequested();
                commitStarted = true;
                await transaction.CommitAsync(token);
                token.ThrowIfCancellationRequested();
            }
        }
        catch (Exception ex)
        {
            failure = commitStarted ? new ArtifactReferenceException("artifact-archive-reconciliation-required") :
                ex is OperationCanceledException ? new OperationCanceledException("artifact-archive-cancelled", token) :
                new ArtifactReferenceException("artifact-archive-persistence-refused");
            if (transaction is not null && !commitStarted)
            {
                try { await transaction.RollbackAsync(CancellationToken.None); }
                catch { failure = new ArtifactReferenceException("artifact-archive-reconciliation-required"); }
            }
        }
        finally
        {
            try { if (transaction is not null) await transaction.DisposeAsync(); }
            catch { failure = new ArtifactReferenceException("artifact-archive-reconciliation-required"); }
        }
        if (failure is not null) throw failure;
        if (archived && entry is not null)
        {
            // Reflect only our committed properties. Never SaveChanges/Clear the
            // caller's unrelated pending entries or overwrite their other fields.
            object?[] values = [ArtifactStatus.Deleted, now, now, metadata];
            for (int i = 0; i < guardedProperties.Length; i++)
            {
                var property = entry.Property(guardedProperties[i]);
                property.OriginalValue = values[i];
                property.CurrentValue = values[i];
                property.IsModified = false;
            }
        }
        return archived;
    }

    public async Task<bool> PublishAsync(
        Guid artifactId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        if (db.Database.IsRelational())
        {
            return await db.Artifacts
                .Where(item => item.Id == artifactId && item.Status == ArtifactStatus.Created)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.Status, ArtifactStatus.Available)
                    .SetProperty(item => item.AvailableAtUtc, now)
                    .SetProperty(item => item.UpdatedAtUtc, now), cancellationToken) == 1;
        }

        var artifact = await db.Artifacts.SingleOrDefaultAsync(
            item => item.Id == artifactId && item.Status == ArtifactStatus.Created,
            cancellationToken);
        if (artifact is null)
        {
            return false;
        }

        artifact.Status = ArtifactStatus.Available;
        artifact.AvailableAtUtc = now;
        artifact.UpdatedAtUtc = now;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> FailProvisionalAsync(
        Guid artifactId,
        string reasonCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reasonCode) || reasonCode.Length > 64 ||
            reasonCode.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '_' and not '-'))
        {
            throw new ArgumentException("A bounded reason code is required.", nameof(reasonCode));
        }

        var now = DateTime.UtcNow;
        if (db.Database.IsRelational())
        {
            return await db.Artifacts
                .Where(item => item.Id == artifactId && item.Status == ArtifactStatus.Created)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.Status, ArtifactStatus.Failed)
                    .SetProperty(item => item.UpdatedAtUtc, now), cancellationToken) == 1;
        }

        var artifact = await db.Artifacts.SingleOrDefaultAsync(
            item => item.Id == artifactId && item.Status == ArtifactStatus.Created,
            cancellationToken);
        if (artifact is null)
        {
            return false;
        }

        artifact.Status = ArtifactStatus.Failed;
        artifact.MetadataJson = MergeArchiveReason(artifact.MetadataJson ?? "{}", reasonCode, now);
        artifact.UpdatedAtUtc = now;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static IQueryable<Artifact> ApplyFilters(
        IQueryable<Artifact> query,
        ArtifactQueryRequest request)
    {
        if (request.ArtifactType is not null)
        {
            query = query.Where(artifact => artifact.ArtifactType == request.ArtifactType.Value);
        }

        if (request.StorageKind is not null)
        {
            query = query.Where(artifact => artifact.StorageKind == request.StorageKind.Value);
        }

        if (request.Status is not null)
        {
            query = query.Where(artifact => artifact.Status == request.Status.Value);
        }

        if (request.JobId is not null)
        {
            query = query.Where(artifact => artifact.JobId == request.JobId.Value);
        }

        if (request.ParentArtifactId is not null)
        {
            query = query.Where(artifact => artifact.ParentArtifactId == request.ParentArtifactId.Value);
        }

        if (request.CreatedFromUtc is not null)
        {
            query = query.Where(artifact => artifact.CreatedAtUtc >= request.CreatedFromUtc.Value);
        }

        if (request.CreatedToUtc is not null)
        {
            query = query.Where(artifact => artifact.CreatedAtUtc <= request.CreatedToUtc.Value);
        }

        query = ApplyContains(query, request.Group, artifact => artifact.Group);
        query = ApplyContains(query, request.RunId, artifact => artifact.RunId);
        query = ApplyContains(query, request.Producer, artifact => artifact.Producer);
        if (!string.IsNullOrWhiteSpace(request.ExactProducer))
        {
            var exactProducer = request.ExactProducer.Trim();
            query = query.Where(artifact => artifact.Producer == exactProducer);
        }
        if (!string.IsNullOrWhiteSpace(request.ExactTagsJson))
        {
            var exactTagsJson = request.ExactTagsJson.Trim();
            query = query.Where(artifact => artifact.TagsJson == exactTagsJson);
        }
        if (!string.IsNullOrWhiteSpace(request.MetadataContains))
        {
            var metadataContains = request.MetadataContains.Trim();
            query = query.Where(artifact => artifact.MetadataJson != null && artifact.MetadataJson.Contains(metadataContains));
        }
        query = ApplyContains(query, request.CreatedByUserName, artifact => artifact.CreatedByUserName);
        query = ApplyContains(query, request.CorrelationId, artifact => artifact.CorrelationId);
        query = ApplyContains(query, request.TraceId, artifact => artifact.TraceId);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            query = query.Where(artifact =>
                (artifact.Title != null && artifact.Title.Contains(search)) ||
                (artifact.Description != null && artifact.Description.Contains(search)) ||
                (artifact.FileName != null && artifact.FileName.Contains(search)) ||
                (artifact.Group != null && artifact.Group.Contains(search)) ||
                (artifact.Producer != null && artifact.Producer.Contains(search)));
        }

        return query;
    }

    private static IQueryable<Artifact> ApplyContains(
        IQueryable<Artifact> query,
        string? value,
        System.Linq.Expressions.Expression<Func<Artifact, string?>> property)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return query;
        }

        var needle = value.Trim();
        var parameter = property.Parameters[0];
        var notNull = System.Linq.Expressions.Expression.NotEqual(
            property.Body,
            System.Linq.Expressions.Expression.Constant(null, typeof(string)));
        var contains = System.Linq.Expressions.Expression.Call(
            property.Body,
            nameof(string.Contains),
            Type.EmptyTypes,
            System.Linq.Expressions.Expression.Constant(needle));
        var predicate = System.Linq.Expressions.Expression.Lambda<Func<Artifact, bool>>(
            System.Linq.Expressions.Expression.AndAlso(notNull, contains),
            parameter);

        return query.Where(predicate);
    }

    internal static ArtifactMetadataDto MapMetadata(Artifact artifact) =>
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
            artifact.DeletedAtUtc,
            artifact.OriginalActorUserId,
            artifact.EffectiveSubjectUserId,
            artifact.ImpersonationSessionId,
            artifact.ImpersonationStartedAtUtc,
            artifact.ImpersonationStartReason,
            artifact.ImpersonationCorrelationId);

    private static void ValidateStorageRequest(
        CreateArtifactRequest request,
        ArtifactStorageKind storageKind,
        FoundationArtifactOptions artifactOptions,
        string? extension)
    {
        if (storageKind == ArtifactStorageKind.Opaque &&
            (request.ContentBytes is not null || request.ContentText is not null ||
             request.StoragePath is not null || request.ExternalUrl is not null ||
             request.ContentLength is null or < 0 ||
             !ArtifactOpaqueContentBinding.IsValidSha256(request.ContentHash) ||
             !ArtifactOpaqueContentBinding.TryParse(request.MetadataJson, out _)))
        {
            throw new InvalidOperationException("Opaque artifacts require a bounded object binding and content fingerprint only.");
        }

        if (storageKind == ArtifactStorageKind.Database &&
            request.ContentText is null &&
            request.ContentBytes is null &&
            request.Status == ArtifactStatus.Available)
        {
            throw new InvalidOperationException("Database artifacts require ContentText or ContentBytes.");
        }

        if (storageKind == ArtifactStorageKind.FilePath)
        {
            if (string.IsNullOrWhiteSpace(request.StoragePath))
            {
                throw new InvalidOperationException("FilePath artifacts require StoragePath.");
            }

            ValidateFilePath(request.StoragePath, artifactOptions, extension);
        }

        if (storageKind == ArtifactStorageKind.ExternalUrl &&
            string.IsNullOrWhiteSpace(request.ExternalUrl))
        {
            throw new InvalidOperationException("ExternalUrl artifacts require ExternalUrl.");
        }
    }

    private static void ValidateFilePath(
        string storagePath,
        FoundationArtifactOptions artifactOptions,
        string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension) ||
            !artifactOptions.AllowedFileExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Artifact file extension '{extension}' is not allowed.");
        }

        _ = ResolveStoragePath(storagePath, artifactOptions);
    }

    internal static string ResolveStoragePath(
        string storagePath,
        FoundationArtifactOptions artifactOptions)
    {
        var root = Path.GetFullPath(artifactOptions.FileStorageRootPath);
        var fullPath = Path.IsPathRooted(storagePath)
            ? Path.GetFullPath(storagePath)
            : Path.GetFullPath(Path.Combine(root, storagePath));

        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Artifact file path must stay inside Foundation:Artifacts:FileStorageRootPath.");
        }

        return fullPath;
    }

    private static async Task<byte[]?> TryReadFileBytesAsync(
        string storagePath,
        FoundationArtifactOptions artifactOptions,
        CancellationToken cancellationToken)
    {
        var fullPath = ResolveStoragePath(storagePath, artifactOptions);
        return File.Exists(fullPath)
            ? await File.ReadAllBytesAsync(fullPath, cancellationToken)
            : null;
    }

    private static async Task<(long? Length, string? Hash)> ReadFileDescriptorAsync(
        string storagePath,
        FoundationArtifactOptions artifactOptions,
        CancellationToken cancellationToken)
    {
        var fullPath = ResolveStoragePath(storagePath, artifactOptions);
        if (!File.Exists(fullPath))
        {
            return (null, null);
        }

        using var hash = SHA256.Create();
        await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
        {
            hash.TransformBlock(buffer, 0, read, null, 0);
        }

        hash.TransformFinalBlock([], 0, 0);
        return (stream.Length, Convert.ToHexString(hash.Hash ?? []));
    }

    private static byte[]? ResolveContentBytes(CreateArtifactRequest request)
    {
        if (request.ContentBytes is not null)
        {
            return request.ContentBytes;
        }

        return request.ContentText is null ? null : Encoding.UTF8.GetBytes(request.ContentText);
    }

    private static string? ResolveFileName(CreateArtifactRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.FileName))
        {
            return request.FileName;
        }

        return string.IsNullOrWhiteSpace(request.StoragePath)
            ? null
            : Path.GetFileName(request.StoragePath);
    }

    private static string InferMimeType(string? extension, ArtifactType artifactType) =>
        extension?.ToLowerInvariant() switch
        {
            ".json" => "application/json",
            ".csv" => "text/csv",
            ".txt" => "text/plain",
            ".md" => "text/markdown",
            ".html" => "text/html",
            ".png" => "image/png",
            ".svg" => "image/svg+xml",
            ".pdf" => "application/pdf",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".xls" => "application/vnd.ms-excel",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".doc" => "application/msword",
            ".xlsm" => "application/vnd.ms-excel.sheet.macroEnabled.12",
            ".xlsb" => "application/vnd.ms-excel.sheet.binary.macroEnabled.12",
            ".jpg" => "image/jpeg",
            _ when artifactType == ArtifactType.Json => "application/json",
            _ when artifactType == ArtifactType.Text => "text/plain",
            _ => "application/octet-stream"
        };

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return value[..maxLength];
    }

    private static string MergeArchiveReason(string metadataJson, string reason, DateTime archivedAtUtc)
    {
        try
        {
            var metadata = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object?>>(metadataJson) ?? [];
            metadata["archivedReason"] = Truncate(reason, 512);
            metadata["archivedAtUtc"] = archivedAtUtc;
            return System.Text.Json.JsonSerializer.Serialize(metadata);
        }
        catch
        {
            return System.Text.Json.JsonSerializer.Serialize(new
            {
                archivedReason = Truncate(reason, 512),
                archivedAtUtc,
                previousMetadata = metadataJson
            });
        }
    }
}
