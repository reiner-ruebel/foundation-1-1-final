namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Authorization-first, bounded image-preview composition. It reuses the
/// normal exact-file content pickup path and returns no stream or bytes until
/// both preview and download grants, binding, pickup authorization, length,
/// and signatures are all verified.
/// </summary>
public sealed class FileManagerPreviewCoordinator(
    FileManagerAuthorizationGate authorization,
    IFileManagerManifestRegistry registry,
    FileManagerContentCoordinator content)
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly FileManagerAuthorizationGate _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
    private readonly IFileManagerManifestRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly FileManagerContentCoordinator _content = content ?? throw new ArgumentNullException(nameof(content));

    public async Task<FileManagerPreviewResult> PreviewAsync(
        FileManagerPreviewRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            return FileManagerPreviewResult.Unavailable();
        }

        try
        {
            var previewAuthorization = await _authorization.AuthorizeAsync(
                new FileManagerAuthorizationRequest(request.Subject, request.File, FileManagerOperation.Preview),
                cancellationToken);
            if (!previewAuthorization.IsAllowed)
            {
                return FileManagerPreviewResult.Unavailable();
            }

            var profile = _registry.Manifest.PreviewProfiles.SingleOrDefault(candidate =>
                string.Equals(candidate.Key, previewAuthorization.Grant!.RootDescriptor.PreviewProfileKey, StringComparison.Ordinal));
            if (!IsUsableProfile(profile))
            {
                return FileManagerPreviewResult.Unavailable();
            }

            var downloadAuthorization = await _authorization.AuthorizeAsync(
                new FileManagerAuthorizationRequest(request.Subject, request.File, FileManagerOperation.ReadDownload),
                cancellationToken);
            if (!downloadAuthorization.IsAllowed)
            {
                return FileManagerPreviewResult.Unavailable();
            }

            // The authorized logical leaf is the user-visible current name.
            // Artifact metadata is immutable and can retain a pre-rename name,
            // so it must never choose preview eligibility or result naming.
            var logicalFileName = downloadAuthorization.Grant!.Resource.Segments.LastOrDefault();
            if (logicalFileName is null || !IsSafeFileName(logicalFileName))
            {
                return FileManagerPreviewResult.Unavailable();
            }

            var pickup = await _content.OpenReadAuthorizedAsync(
                new FileManagerAuthorizedContentPickupRequest(downloadAuthorization.Grant), cancellationToken);
            if (pickup.Outcome != FileManagerContentPickupOutcome.Success || pickup.Stream is null)
            {
                return FileManagerPreviewResult.Unavailable();
            }

            await using var stream = pickup.Stream;
            if (stream.Length <= 0 || stream.Length > profile!.MaxBytes)
            {
                return FileManagerPreviewResult.Unavailable();
            }

            var bytes = await ReadExactBoundedAsync(stream.Content, stream.Length, profile.MaxBytes, cancellationToken);
            if (bytes is null || !TryGetVerifiedMediaType(logicalFileName, bytes, profile, out var mediaType))
            {
                return FileManagerPreviewResult.Unavailable();
            }

            return new FileManagerPreviewResult(
                FileManagerPreviewOutcome.Success,
                new FileManagerPreviewContent(logicalFileName, mediaType, bytes));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return FileManagerPreviewResult.Unavailable();
        }
    }

    private static bool IsUsableProfile(FileManagerPreviewProfile? profile) =>
        profile is not null && profile.MaxBytes > 0 && profile.Formats is { Count: > 0 };

    private static async Task<byte[]?> ReadExactBoundedAsync(
        Stream content,
        long declaredLength,
        long maximumLength,
        CancellationToken cancellationToken)
    {
        if (content is null || declaredLength <= 0 || declaredLength > maximumLength || declaredLength > int.MaxValue)
        {
            return null;
        }

        var expected = checked((int)declaredLength);
        // The extra byte makes the replay buffer cap-plus-one bounded while
        // proving the stream has neither a short read nor hidden trailing data.
        var buffer = new byte[checked(expected + 1)];
        var copied = 0;
        while (copied < expected)
        {
            var read = await content.ReadAsync(buffer.AsMemory(copied, expected - copied), cancellationToken);
            if (read == 0)
            {
                return null;
            }

            copied += read;
        }

        if (await content.ReadAsync(buffer.AsMemory(expected, 1), cancellationToken) != 0)
        {
            return null;
        }

        return buffer[..expected];
    }

    private static bool TryGetVerifiedMediaType(
        string fileName,
        ReadOnlySpan<byte> bytes,
        FileManagerPreviewProfile profile,
        out string mediaType)
    {
        mediaType = string.Empty;
        var extension = Path.GetExtension(fileName);
        if (string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) &&
            profile.Formats.Contains(FileManagerPreviewFormat.Png) && bytes.StartsWith(PngSignature))
        {
            mediaType = "image/png";
            return true;
        }

        if (string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) &&
            profile.Formats.Contains(FileManagerPreviewFormat.Jpeg) &&
            bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            mediaType = "image/jpeg";
            return true;
        }

        return false;
    }

    private static bool IsSafeFileName(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 240 && value is not "." and not ".." &&
        !value.StartsWith('/') && !value.StartsWith('\\') && !value.Contains('/') && !value.Contains('\\') &&
        !value.Contains(':') && value.All(character => !char.IsControl(character));
}
