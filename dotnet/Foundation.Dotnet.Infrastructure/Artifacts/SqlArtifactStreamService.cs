using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class SqlArtifactStreamService(
    FoundationDbContext db,
    IArtifactService artifacts,
    IArtifactPickupAuthorizer authorizer,
    IOptions<FoundationArtifactOptions> options,
    IEnumerable<IArtifactOpaqueContentProvider>? opaqueProviders = null) : IArtifactStreamService
{
    public async Task<ArtifactStreamResult?> OpenReadAsync(
        Guid artifactId,
        CancellationToken cancellationToken = default)
        => await OpenReadAsync(new ArtifactOpenRequest(artifactId), cancellationToken);

    public async Task<ArtifactStreamResult?> OpenReadAsync(
        ArtifactOpenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.ArtifactId == Guid.Empty)
        {
            return null;
        }

        var metadata = await artifacts.GetAsync(request.ArtifactId, cancellationToken);
        if (metadata is null || !await authorizer.CanOpenAsync(metadata, request.AuthorizationContext, cancellationToken))
        {
            return null;
        }

        if (request.MaximumContentLength.HasValue &&
            (!metadata.ContentLength.HasValue ||
             metadata.ContentLength.Value < 0 ||
             metadata.ContentLength.Value > request.MaximumContentLength.Value))
        {
            return null;
        }

        var artifact = await db.Artifacts
            .Include(item => item.Content)
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == request.ArtifactId, cancellationToken);

        if (artifact is null || artifact.Status != ArtifactStatus.Available)
        {
            return null;
        }

        var fileName = string.IsNullOrWhiteSpace(artifact.FileName)
            ? $"{artifact.Id:N}.bin"
            : Path.GetFileName(artifact.FileName);
        var mimeType = string.IsNullOrWhiteSpace(artifact.MimeType)
            ? "application/octet-stream"
            : artifact.MimeType;

        if (artifact.StorageKind == ArtifactStorageKind.Opaque)
        {
            return await OpenOpaqueAsync(artifact, request, fileName, mimeType, cancellationToken);
        }

        if (artifact.StorageKind == ArtifactStorageKind.Database)
        {
            var bytes = artifact.Content?.ContentBytes ??
                System.Text.Encoding.UTF8.GetBytes(artifact.Content?.ContentText ?? string.Empty);
            if (request.MaximumContentLength.HasValue && bytes.LongLength > request.MaximumContentLength.Value)
            {
                return null;
            }

            return new ArtifactStreamResult(artifact.Id, new MemoryStream(bytes, writable: false), fileName, mimeType, bytes.LongLength, artifact.ContentHash);
        }

        if (artifact.StorageKind != ArtifactStorageKind.FilePath || string.IsNullOrWhiteSpace(artifact.StoragePath))
        {
            return null;
        }

        if (ArtifactStreamDelivery.RequiresVerifiedFile(metadata))
        {
            if (metadata.ContentLength is not long length || metadata.ContentHash is null) return null;
            try
            {
                var content = await VerifiedArtifactFile.OpenAsync(options.Value.FileStorageRootPath, artifact.StoragePath,
                    length, metadata.ContentHash, cancellationToken);
                return new ArtifactStreamResult(artifact.Id, content, fileName, mimeType, length, metadata.ContentHash)
                    { VerifiedFile = true };
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
            {
                return null;
            }
        }

        var path = SqlArtifactService.ResolveStoragePath(artifact.StoragePath, options.Value);
        if (!File.Exists(path))
        {
            return null;
        }

        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (request.MaximumContentLength.HasValue && stream.Length > request.MaximumContentLength.Value)
        {
            await stream.DisposeAsync();
            return null;
        }

        return new ArtifactStreamResult(artifact.Id, stream, fileName, mimeType, stream.Length, artifact.ContentHash);
    }

    private async Task<ArtifactStreamResult?> OpenOpaqueAsync(Artifact artifact, ArtifactOpenRequest request,
        string fileName, string mimeType, CancellationToken cancellationToken)
    {
        if (request.MaximumContentLength is null or <= 0 ||
            artifact.ContentLength is null or < 0 || artifact.ContentLength > request.MaximumContentLength ||
            artifact.Content is not null || artifact.StoragePath is not null || artifact.ExternalUrl is not null ||
            !ArtifactOpaqueContentBinding.IsValidSha256(artifact.ContentHash) ||
            !ArtifactOpaqueContentBinding.TryParse(artifact.MetadataJson, out var binding) ||
            !await authorizer.CanOpenAsync(SqlArtifactService.MapMetadata(artifact), request.AuthorizationContext, cancellationToken))
            return null;

        Stream? owned = null;
        try
        {
            var matches = (opaqueProviders ?? []).Where(p => p.ProviderId == binding!.ProviderId).Take(2).ToArray();
            if (matches.Length != 1) return null;
            var response = await matches[0].OpenReadAsync(new(artifact.Id, binding!.ObjectId,
                artifact.ContentLength.Value, artifact.ContentHash!, request.AuthorizationContext), cancellationToken);
            owned = response?.Content;
            if (owned is null) return null;
            if (!owned.CanRead || response!.ObjectId != binding.ObjectId || response.Length != artifact.ContentLength ||
                !string.Equals(response.Sha256, artifact.ContentHash, StringComparison.Ordinal))
            {
                var rejected = owned; owned = null;
                await rejected.DisposeAsync();
                return null;
            }
            cancellationToken.ThrowIfCancellationRequested();
            var verified = new OpaqueArtifactReadStream(owned, response.Length, response.Sha256);
            owned = null; // Ownership passed to the result; caller must read EOF and dispose.
            return new(artifact.Id, verified, fileName, mimeType, response.Length, response.Sha256);
        }
        catch (OperationCanceledException)
        {
            if (owned is not null) { try { await owned.DisposeAsync(); } catch { } }
            throw;
        }
        catch
        {
            if (owned is not null) { try { await owned.DisposeAsync(); } catch { } }
            throw new InvalidDataException("Opaque artifact content could not be opened.");
        }
    }
}
