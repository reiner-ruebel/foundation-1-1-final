using System.IO.Compression;
using System.Text;
using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Foundation-owned creation and pickup of a bounded folder or selection ZIP.
/// It admits opaque browser selections before a host catalog is considered,
/// authorizes the exact containing folder before source enumeration, and
/// freshly authorizes every generated entry.
/// </summary>
public sealed class FileManagerArchiveCoordinator(
    FileManagerAuthorizationGate authorization,
    IFileManagerManifestRegistry registry,
    IFileManagerOpaqueShareSelectionRegistry opaqueSelections,
    IFileManagerArchiveSourceProvider sources,
    FileManagerContentCoordinator content,
    IFileManagerContentPolicyProvider contentPolicy,
    IArtifactAcquisitionService acquisition,
    IArtifactStreamService streams,
    IFileManagerContentStoragePolicy storagePolicy,
    IFileManagerArchivePickupRegistry pickups,
    TimeProvider? clock = null)
{
    private const int MaxOpaqueSelectionCount = 1_000;
    private const int MaxEntryNameUtf8Bytes = 4_096;
    private const long MaxZipMetadataBytes = 16_777_216;
    private const long ZipFixedMetadataAllowancePerEntry = 512;
    private const long ZipEnvelopeAllowanceBytes = 1_048_576;
    private readonly FileManagerAuthorizationGate _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
    private readonly IFileManagerManifestRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly IFileManagerOpaqueShareSelectionRegistry _opaqueSelections = opaqueSelections ?? throw new ArgumentNullException(nameof(opaqueSelections));
    private readonly IFileManagerArchiveSourceProvider _sources = sources ?? throw new ArgumentNullException(nameof(sources));
    private readonly FileManagerContentCoordinator _content = content ?? throw new ArgumentNullException(nameof(content));
    private readonly IFileManagerContentPolicyProvider _contentPolicy = contentPolicy ?? throw new ArgumentNullException(nameof(contentPolicy));
    private readonly IArtifactAcquisitionService _acquisition = acquisition ?? throw new ArgumentNullException(nameof(acquisition));
    private readonly IArtifactStreamService _streams = streams ?? throw new ArgumentNullException(nameof(streams));
    private readonly IFileManagerContentStoragePolicy _storagePolicy = storagePolicy ?? throw new ArgumentNullException(nameof(storagePolicy));
    private readonly IFileManagerArchivePickupRegistry _pickups = pickups ?? throw new ArgumentNullException(nameof(pickups));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>
    /// A source-free Archive admission used before a host is allowed to resolve
/// a browser opaque folder identifier. Shared roots are intentionally
/// excluded even if a host later adds another archive-capable root.
    /// </summary>
    public async Task<bool> CanCreateFromOpaqueFolderAsync(
        FileManagerSubject? subject,
        CancellationToken cancellationToken = default)
    {
        if (subject is null || !FileManagerIdentifier.IsValid(subject.Key))
        {
            return false;
        }

        var roots = await _registry.EffectiveRoots.GetEffectiveRootsAsync(subject, cancellationToken);
        foreach (var root in roots)
        {
            if (root is null || root.Kind == FileManagerRootKind.Shared || !FileManagerIdentifier.IsValid(root.RootKey))
            {
                continue;
            }

            var authorized = await _authorization.AuthorizeAsync(
                new FileManagerAuthorizationRequest(subject, new FileManagerLogicalResourceRequest(root.RootKey, []), FileManagerOperation.Archive),
                cancellationToken);
            if (authorized.IsAllowed && authorized.Grant?.EffectiveRoot.Kind != FileManagerRootKind.Shared)
            {
                return true;
            }
        }

        return false;
    }

    public async Task<FileManagerArchiveResult> CreateFromOpaqueFolderAsync(
        FileManagerOpaqueArchiveRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request?.Subject is null || !FileManagerIdentifier.IsValid(request.Subject.Key) || !IsSafeOpaqueFolderId(request.OpaqueFolderId))
        {
            return FileManagerArchiveResult.Rejected();
        }

        if (!_opaqueSelections.TryResolveSelection(request.Subject, request.OpaqueFolderId, out var folderSelection) ||
            folderSelection is null || folderSelection.Kind != FileManagerBrowseItemKind.Folder)
        {
            return FileManagerArchiveResult.Rejected();
        }

        // This Foundation-owned selection association carries no authority,
        // but it allows the exact Archive authorization below to happen before
        // any host catalog lookup or descendant traversal.
        return await CreateAsync(new FileManagerArchiveRequest(
            request.Subject,
            new FileManagerLogicalResourceRequest(folderSelection.Resource.RootKey, folderSelection.Resource.Segments)), cancellationToken);
    }

    public async Task<FileManagerArchiveResult> CreateFromOpaqueSelectionAsync(
        FileManagerOpaqueArchiveSelectionRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request?.Subject is null || !FileManagerIdentifier.IsValid(request.Subject.Key) ||
            !IsSafeOpaqueFolderId(request.OpaqueFolderId) || request.OpaqueSourceIds is null ||
            request.OpaqueSourceIds.Count == 0 || request.OpaqueSourceIds.Count > MaxOpaqueSelectionCount)
        {
            return FileManagerArchiveResult.Rejected();
        }

        if (!_opaqueSelections.TryResolveSelection(request.Subject, request.OpaqueFolderId, out var folderSelection) ||
            folderSelection is null || folderSelection.Kind != FileManagerBrowseItemKind.Folder)
        {
            return FileManagerArchiveResult.Rejected();
        }

        var folder = folderSelection.Resource;
        var opaqueIds = new HashSet<string>(StringComparer.Ordinal);
        var logicalSelections = new Dictionary<string, FileManagerArchiveSelection>(StringComparer.Ordinal);
        foreach (var opaqueSourceId in request.OpaqueSourceIds)
        {
            if (!IsSafeOpaqueFolderId(opaqueSourceId) || !opaqueIds.Add(opaqueSourceId))
            {
                if (!IsSafeOpaqueFolderId(opaqueSourceId)) return FileManagerArchiveResult.Rejected();
                continue;
            }

            if (!_opaqueSelections.TryResolveSelection(request.Subject, opaqueSourceId, out var selection) ||
                selection is null || !Enum.IsDefined(selection.Kind) || !IsDescendant(folder, selection.Resource))
            {
                return FileManagerArchiveResult.Rejected();
            }

            var key = ResourceKey(selection.Resource);
            if (logicalSelections.TryGetValue(key, out var existing) && existing.Kind != selection.Kind)
            {
                return FileManagerArchiveResult.Rejected();
            }

            logicalSelections[key] = new FileManagerArchiveSelection(selection.Resource, selection.Kind);
        }

        if (logicalSelections.Count == 0)
        {
            return FileManagerArchiveResult.Rejected();
        }

        return await CreateCoreAsync(
            new FileManagerArchiveRequest(
                request.Subject,
                new FileManagerLogicalResourceRequest(folder.RootKey, folder.Segments)),
            logicalSelections.Values.ToArray(),
            opaqueIds.Count,
            cancellationToken);
    }

    public Task<FileManagerArchiveResult> CreateAsync(
        FileManagerArchiveRequest? request,
        CancellationToken cancellationToken = default) =>
        CreateCoreAsync(request, null, 0, cancellationToken);

    private async Task<FileManagerArchiveResult> CreateCoreAsync(
        FileManagerArchiveRequest? request,
        IReadOnlyList<FileManagerArchiveSelection>? selections,
        int selectedItemCount,
        CancellationToken cancellationToken)
    {
        if (request?.Subject is null || !FileManagerIdentifier.IsValid(request.Subject.Key) ||
            !FileManagerLogicalResourceReference.TryNormalize(request.Folder, out var folder))
        {
            return FileManagerArchiveResult.Rejected();
        }

        var authorization = await _authorization.AuthorizeAsync(
            new FileManagerAuthorizationRequest(request.Subject, request.Folder, FileManagerOperation.Archive), cancellationToken);
        if (!authorization.IsAllowed || authorization.Grant is null || authorization.Grant.EffectiveRoot.Kind == FileManagerRootKind.Shared)
        {
            return FileManagerArchiveResult.Forbidden();
        }

        var profile = _registry.Manifest.ArchiveProfiles.SingleOrDefault(candidate =>
            string.Equals(candidate.Key, authorization.Grant.RootDescriptor.ArchiveProfileKey, StringComparison.Ordinal));
        var contentProfile = _registry.Manifest.ContentProfiles.SingleOrDefault(candidate =>
            string.Equals(candidate.Key, authorization.Grant.RootDescriptor.ContentProfileKey, StringComparison.Ordinal));
        if (!IsValidProfile(profile) || contentProfile is null || _storagePolicy.DatabaseStorageMaxBytes <= 0)
        {
            return FileManagerArchiveResult.Failed();
        }

        if (selections is not null &&
            (selections.Count == 0 || selectedItemCount <= 0 ||
             selectedItemCount > profile!.EffectiveMaxSelectionItemCount))
        {
            return FileManagerArchiveResult.Rejected();
        }

        FileManagerContentPolicy? generatedContentPolicy;
        try
        {
            // A generated archive contains only freshly authorized, already
            // admitted File Manager content. It still uses the artifact
            // acquisition seam, but scanner availability follows the same
            // host/environment policy as that content instead of silently
            // hard-coding a stricter and unusable second policy.
            generatedContentPolicy = await _contentPolicy.GetPolicyAsync(
                new FileManagerContentPolicyRequest(authorization.Grant, contentProfile),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return FileManagerArchiveResult.Failed();
        }

        if (generatedContentPolicy is null)
        {
            return FileManagerArchiveResult.Failed();
        }

        FileManagerArchiveSourceSet? sourceSet;
        try
        {
            // The exact Archive grant above is deliberately established before
            // the host catalog/source provider can be called.
            var sourceQuery = new FileManagerArchiveSourceQuery(profile!.MaxSourceItemCount);
            sourceSet = selections is null
                ? await _sources.GetSourcesAsync(authorization.Grant, sourceQuery, cancellationToken)
                : await _sources.GetSelectionSourcesAsync(authorization.Grant, selections, sourceQuery, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return FileManagerArchiveResult.Failed();
        }

        if (!TryValidateSourceSet(
                sourceSet,
                folder!,
                profile!,
                selections,
                out var archiveFileName,
                out var sourceResources,
                out var directoryResources,
                out var metadataAllowanceBytes))
        {
            return FileManagerArchiveResult.Rejected();
        }

        try
        {
            await using var zipContent = new MemoryStream();
            var outputLimit = ZipOutputLimit(profile!, metadataAllowanceBytes);
            await using var boundedZipContent = new BoundedWriteStream(zipContent, outputLimit, leaveOpen: true);
            long aggregateBytes = 0;
            using (var zip = new ZipArchive(boundedZipContent, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var directory in directoryResources)
                {
                    var directoryAuthorization = await _authorization.AuthorizeAsync(
                        new FileManagerAuthorizationRequest(
                            request.Subject,
                            new FileManagerLogicalResourceRequest(directory.RootKey, directory.Segments),
                            FileManagerOperation.Archive),
                        cancellationToken);
                    if (!directoryAuthorization.IsAllowed || directoryAuthorization.Grant is null ||
                        directoryAuthorization.Grant.EffectiveRoot.Kind == FileManagerRootKind.Shared ||
                        !SameResource(directoryAuthorization.Grant.Resource, directory))
                    {
                        return FileManagerArchiveResult.Rejected();
                    }

                    zip.CreateEntry($"{EntryName(folder!, directory)}/", CompressionLevel.NoCompression);
                }

                foreach (var source in sourceResources)
                {
                    var opened = await _content.OpenReadAsync(new FileManagerContentPickupRequest(
                        request.Subject,
                        new FileManagerLogicalResourceRequest(source.RootKey, source.Segments)), cancellationToken);
                    if (opened.Outcome != FileManagerContentPickupOutcome.Success || opened.Stream is null)
                    {
                        return FileManagerArchiveResult.Rejected();
                    }

                    await using var sourceStream = opened.Stream;
                    if (sourceStream.Length < 0 || WouldExceed(aggregateBytes, sourceStream.Length, profile!.MaxSourceAggregateBytes))
                    {
                        return FileManagerArchiveResult.Rejected();
                    }

                    var entry = zip.CreateEntry(EntryName(folder!, source), CompressionLevel.Optimal);
                    await using var entryStream = entry.Open();
                    var copied = await CopyExactlyAsync(
                        sourceStream.Content,
                        entryStream,
                        sourceStream.Length,
                        profile.MaxSourceAggregateBytes - aggregateBytes,
                        cancellationToken);
                    if (copied != sourceStream.Length)
                    {
                        return FileManagerArchiveResult.Rejected();
                    }

                    aggregateBytes = checked(aggregateBytes + copied);
                }
            }

            var expiresAtUtc = _clock.GetUtcNow().Add(profile!.ExpiresAfter);
            zipContent.Position = 0;
            var acquired = await _acquisition.AcquireAsync(new ArtifactAcquisitionRequest
            {
                FileName = archiveFileName,
                DeclaredContentType = "application/zip",
                DeclaredLength = zipContent.Length,
                Content = zipContent,
                Policy = new ArtifactAcquisitionPolicy
                {
                    MaxItemBytes = outputLimit,
                    MaxItemCount = 1,
                    MaxAggregateBytes = outputLimit,
                    DatabaseStorageMaxBytes = _storagePolicy.DatabaseStorageMaxBytes,
                    AllowUnavailableScanner = generatedContentPolicy.AllowUnavailableScanner,
                    AllowFaultedScanner = generatedContentPolicy.AllowFaultedScanner
                },
                Artifact = new CreateArtifactRequest
                {
                    ArtifactType = ArtifactType.Other,
                    Title = archiveFileName,
                    Group = "FileManagerArchive",
                    Producer = "Foundation.FileManager",
                    ProducerVersion = "v1",
                    RetentionCategory = "TemporaryFileManagerArchive",
                    ExpiresAtUtc = expiresAtUtc.UtcDateTime
                }
            }, cancellationToken);
            if (acquired.ArtifactId == Guid.Empty || acquired.Metadata.Status != ArtifactStatus.Available)
            {
                return FileManagerArchiveResult.Rejected();
            }

            var pickup = _pickups.Issue(authorization.Grant, acquired.ArtifactId, expiresAtUtc);
            return pickup is null
                ? FileManagerArchiveResult.Failed()
                : FileManagerArchiveResult.Success(pickup.Handle);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InvalidDataException)
        {
            return FileManagerArchiveResult.Rejected();
        }
        catch (InvalidOperationException)
        {
            return FileManagerArchiveResult.Rejected();
        }
        catch (OverflowException)
        {
            return FileManagerArchiveResult.Rejected();
        }
        catch
        {
            return FileManagerArchiveResult.Failed();
        }
    }

    public async Task<FileManagerArchivePickupResult> OpenReadAsync(
        FileManagerSubject? subject,
        string? pickupHandle,
        CancellationToken cancellationToken = default)
    {
        if (subject is null || !FileManagerIdentifier.IsValid(subject.Key) || !IsSafeOpaqueFolderId(pickupHandle))
        {
            return new FileManagerArchivePickupResult(FileManagerArchivePickupOutcome.Unavailable);
        }

        var pickup = _pickups.Resolve(subject, pickupHandle!);
        if (pickup is null)
        {
            return new FileManagerArchivePickupResult(FileManagerArchivePickupOutcome.Unavailable);
        }

        var authorization = await _authorization.AuthorizeAsync(new FileManagerAuthorizationRequest(
            subject,
            new FileManagerLogicalResourceRequest(pickup.Folder.RootKey, pickup.Folder.Segments),
            FileManagerOperation.Archive), cancellationToken);
        if (!authorization.IsAllowed || authorization.Grant is null || authorization.Grant.EffectiveRoot.Kind == FileManagerRootKind.Shared ||
            !SameResource(authorization.Grant.Resource, pickup.Folder))
        {
            return new FileManagerArchivePickupResult(FileManagerArchivePickupOutcome.Forbidden);
        }

        var stream = await _streams.OpenReadAsync(new ArtifactOpenRequest(
            pickup.ArtifactId,
            new ArtifactPickupAuthorizationContext(pickup.Handle)), cancellationToken);
        return stream is null
            ? new FileManagerArchivePickupResult(FileManagerArchivePickupOutcome.Unavailable)
            : new FileManagerArchivePickupResult(FileManagerArchivePickupOutcome.Success, stream);
    }

    private static bool TryValidateSourceSet(
        FileManagerArchiveSourceSet? sourceSet,
        FileManagerLogicalResourceReference folder,
        FileManagerArchiveProfile profile,
        IReadOnlyList<FileManagerArchiveSelection>? selections,
        out string archiveFileName,
        out IReadOnlyList<FileManagerLogicalResourceReference> sources,
        out IReadOnlyList<FileManagerLogicalResourceReference> directories,
        out long metadataAllowanceBytes)
    {
        archiveFileName = string.Empty;
        sources = [];
        directories = [];
        metadataAllowanceBytes = 0;
        var directoryRequests = sourceSet?.Directories ?? [];
        if (sourceSet?.Sources is null || !FileManagerLogicalSegment.IsValid(sourceSet.ArchiveFileName) ||
            WouldExceedEntryCount(sourceSet.Sources.Count, directoryRequests.Count, profile.MaxSourceItemCount))
        {
            return false;
        }

        archiveFileName = $"{sourceSet.ArchiveFileName}.zip";
        var resources = new List<FileManagerLogicalResourceReference>(sourceSet.Sources.Count);
        var directoryResources = new List<FileManagerLogicalResourceReference>(directoryRequests.Count);
        var resourceKeys = new HashSet<string>(StringComparer.Ordinal);
        var entryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in directoryRequests)
        {
            if (directory is null || !FileManagerLogicalResourceReference.TryNormalize(directory, out var normalized) ||
                !IsDescendant(folder, normalized!))
            {
                return false;
            }

            var key = ResourceKey(normalized!);
            var entryName = EntryName(folder, normalized!);
            if (!resourceKeys.Add(key) || !entryNames.Add(entryName) ||
                !TryAccumulateEntryMetadata(entryName, isDirectory: true, ref metadataAllowanceBytes))
            {
                return false;
            }

            directoryResources.Add(normalized!);
        }

        foreach (var source in sourceSet.Sources)
        {
            if (source is null || !FileManagerLogicalResourceReference.TryNormalize(source, out var normalized) ||
                !IsDescendant(folder, normalized!))
            {
                return false;
            }

            var key = ResourceKey(normalized!);
            var entryName = EntryName(folder, normalized!);
            if (!resourceKeys.Add(key) || !entryNames.Add(entryName) ||
                !TryAccumulateEntryMetadata(entryName, isDirectory: false, ref metadataAllowanceBytes))
            {
                return false;
            }

            resources.Add(normalized!);
        }

        if (selections is not null && !MatchesSelectionClosure(selections, resources, directoryResources))
        {
            return false;
        }

        sources = resources;
        directories = directoryResources;
        return true;
    }

    private static bool MatchesSelectionClosure(
        IReadOnlyList<FileManagerArchiveSelection> selections,
        IReadOnlyList<FileManagerLogicalResourceReference> sources,
        IReadOnlyList<FileManagerLogicalResourceReference> directories)
    {
        var normalizedSelections = new List<FileManagerArchiveSelection>(selections.Count);
        foreach (var selection in selections)
        {
            if (selection is null || !Enum.IsDefined(selection.Kind) ||
                !FileManagerLogicalResourceReference.TryNormalize(
                    new FileManagerLogicalResourceRequest(selection.Resource.RootKey, selection.Resource.Segments),
                    out var normalized))
            {
                return false;
            }

            normalizedSelections.Add(new FileManagerArchiveSelection(normalized!, selection.Kind));
        }

        foreach (var selection in normalizedSelections)
        {
            var exactResourceIsPresent = selection.Kind == FileManagerBrowseItemKind.File
                ? sources.Any(source => SameResource(source, selection.Resource))
                : directories.Any(directory => SameResource(directory, selection.Resource));
            if (!exactResourceIsPresent)
            {
                return false;
            }
        }

        foreach (var source in sources)
        {
            if (!normalizedSelections.Any(selection =>
                    (selection.Kind == FileManagerBrowseItemKind.File && SameResource(selection.Resource, source)) ||
                    (selection.Kind == FileManagerBrowseItemKind.Folder && IsDescendant(selection.Resource, source))))
            {
                return false;
            }
        }

        foreach (var directory in directories)
        {
            if (!normalizedSelections.Any(selection =>
                    selection.Kind == FileManagerBrowseItemKind.Folder &&
                    (SameResource(selection.Resource, directory) || IsDescendant(selection.Resource, directory))))
            {
                return false;
            }
        }

        return true;
    }

    private static bool WouldExceedEntryCount(int fileCount, int directoryCount, int maximum)
    {
        try
        {
            return fileCount < 0 || directoryCount < 0 || checked(fileCount + directoryCount) > maximum;
        }
        catch (OverflowException)
        {
            return true;
        }
    }

    private static bool IsValidProfile(FileManagerArchiveProfile? profile) =>
        profile is not null && profile.MaxSourceItemCount > 0 && profile.MaxSourceAggregateBytes > 0 &&
        profile.ExpiresAfter > TimeSpan.Zero && profile.EffectiveMaxSelectionItemCount > 0 &&
        profile.EffectiveMaxSelectionItemCount <= profile.MaxSourceItemCount;

    private static bool IsDescendant(FileManagerLogicalResourceReference folder, FileManagerLogicalResourceReference candidate) =>
        string.Equals(folder.RootKey, candidate.RootKey, StringComparison.Ordinal) &&
        candidate.Segments.Count > folder.Segments.Count &&
        candidate.Segments.Take(folder.Segments.Count).SequenceEqual(folder.Segments, StringComparer.Ordinal);

    private static string EntryName(FileManagerLogicalResourceReference folder, FileManagerLogicalResourceReference source) =>
        string.Join('/', source.Segments.Skip(folder.Segments.Count));

    private static string ResourceKey(FileManagerLogicalResourceReference resource) =>
        $"{resource.RootKey}\u001f{string.Join('\u001f', resource.Segments)}";

    private static bool WouldExceed(long current, long next, long maximum)
    {
        try
        {
            return next < 0 || checked(current + next) > maximum;
        }
        catch (OverflowException)
        {
            return true;
        }
    }

    private static async Task<long> CopyExactlyAsync(
        Stream source,
        Stream destination,
        long expectedLength,
        long remainingAggregateBytes,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[81_920];
        long copied = 0;
        int read;
        while ((read = await source.ReadAsync(buffer.AsMemory(), cancellationToken)) > 0)
        {
            copied = checked(copied + read);
            if (copied > expectedLength || copied > remainingAggregateBytes)
            {
                throw new InvalidDataException("Archive source stream exceeded its authorized bounds.");
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        return copied;
    }

    private static bool TryAccumulateEntryMetadata(string entryName, bool isDirectory, ref long metadataBytes)
    {
        try
        {
            var encodedNameBytes = Encoding.UTF8.GetByteCount(entryName) + (isDirectory ? 1 : 0);
            if (encodedNameBytes <= 0 || encodedNameBytes > MaxEntryNameUtf8Bytes)
            {
                return false;
            }

            var entryAllowance = checked(ZipFixedMetadataAllowancePerEntry + checked((long)encodedNameBytes * 2));
            metadataBytes = checked(metadataBytes + entryAllowance);
            return metadataBytes <= MaxZipMetadataBytes;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    private static long ZipOutputLimit(FileManagerArchiveProfile profile, long metadataAllowanceBytes) =>
        checked(profile.MaxSourceAggregateBytes + ZipEnvelopeAllowanceBytes + metadataAllowanceBytes);

    private static bool SameResource(FileManagerLogicalResourceReference first, FileManagerLogicalResourceReference second) =>
        string.Equals(first.RootKey, second.RootKey, StringComparison.Ordinal) &&
        first.Segments.SequenceEqual(second.Segments, StringComparer.Ordinal);

    private static bool IsSafeOpaqueFolderId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 256 && value.All(static character => !char.IsControl(character));

    private sealed class BoundedWriteStream(Stream inner, long maximumLength, bool leaveOpen) : Stream
    {
        private readonly Stream _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        private readonly long _maximumLength = maximumLength > 0
            ? maximumLength
            : throw new ArgumentOutOfRangeException(nameof(maximumLength));

        public override bool CanRead => false;
        public override bool CanSeek => _inner.CanSeek;
        public override bool CanWrite => _inner.CanWrite;
        public override long Length => _inner.Length;
        public override long Position
        {
            get => _inner.Position;
            set
            {
                EnsureWithinBound(value);
                _inner.Position = value;
            }
        }

        public override void Flush() => _inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin)
        {
            var position = _inner.Seek(offset, origin);
            EnsureWithinBound(position);
            return position;
        }

        public override void SetLength(long value)
        {
            EnsureWithinBound(value);
            _inner.SetLength(value);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            EnsureWriteWithinBound(count);
            _inner.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            EnsureWriteWithinBound(buffer.Length);
            _inner.Write(buffer);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            EnsureWriteWithinBound(buffer.Length);
            await _inner.WriteAsync(buffer, cancellationToken);
        }

        public override void WriteByte(byte value)
        {
            EnsureWriteWithinBound(1);
            _inner.WriteByte(value);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !leaveOpen)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            if (!leaveOpen)
            {
                await _inner.DisposeAsync();
            }

            GC.SuppressFinalize(this);
        }

        private void EnsureWriteWithinBound(int count)
        {
            if (count < 0 || _inner.Position > _maximumLength - count)
            {
                throw new InvalidDataException("Generated archive exceeded its bounded output size.");
            }
        }

        private void EnsureWithinBound(long value)
        {
            if (value < 0 || value > _maximumLength)
            {
                throw new InvalidDataException("Generated archive exceeded its bounded output size.");
            }
        }
    }
}
