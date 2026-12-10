namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Safely evaluates the generic successful-upload policy only after content
/// acquisition has become terminal. It intentionally creates no inbox item,
/// outbox intent, template, sender, worker, persistence, or delivery claim.
/// </summary>
public sealed class FileManagerUploadCompletedEventPolicyCoordinator(
    IFileManagerManifestRegistry registry,
    IFileManagerUploadCompletedInboxPublisher? inbox = null) : IFileManagerUploadCompletedEventPolicyCoordinator
{
    private readonly IFileManagerManifestRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly IFileManagerUploadCompletedInboxPublisher? _inbox = inbox;

    public async Task<FileManagerUploadCompletedEventPolicyResult> EvaluateAsync(
        FileManagerUploadCompletedEvent upload,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (!TrySelectProfile(upload, out var profile) || profile is null)
            {
                return NoDelivery();
            }

            var recipients = await _registry.EventRecipients.GetRecipientsAsync(
                new FileManagerUploadCompletedEventRecipientRequest(upload, profile.Key), cancellationToken);
            if (recipients is null || recipients.Count == 0)
            {
                return NoRecipients();
            }

            if (_inbox is not null)
            {
                await _inbox.PublishAsync(upload, recipients, cancellationToken);
            }
            return NoDelivery();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // This is post-terminal policy inspection. A fault must never
            // revise a truthful successful upload into a delivery claim.
            return NoDelivery();
        }
    }

    private bool TrySelectProfile(
        FileManagerUploadCompletedEvent? upload,
        out FileManagerEventProfile? profile)
    {
        profile = null;
        var grant = upload?.FolderGrant;
        if (upload is null || upload.EventId == Guid.Empty || upload.AcceptedItemCount <= 0 ||
            upload.AcceptedItems is null || upload.AcceptedItems.Count != upload.AcceptedItemCount ||
            upload.AcceptedItems.Any(item => item is null || item.ArtifactId == Guid.Empty || !IsSafeLeafName(item.LeafName) || item.ContentLength < 0) ||
            grant is null || grant.Subject is null || grant.Operation != FileManagerOperation.AcquireUpload ||
            !FileManagerIdentifier.IsValid(grant.Subject.Key) ||
            !FileManagerIdentifier.IsValid(grant.EffectiveRoot.DescriptorKey) ||
            !FileManagerIdentifier.IsValid(grant.EffectiveRoot.RootKey) ||
            grant.RootDescriptor is null ||
            !string.Equals(grant.EffectiveRoot.DescriptorKey, grant.RootDescriptor.Key, StringComparison.Ordinal) ||
            !FileManagerIdentifier.IsValid(grant.RootDescriptor.EventProfileKey))
        {
            return false;
        }

        var configuredRoot = _registry.Manifest.Roots.SingleOrDefault(root =>
            string.Equals(root.Key, grant.RootDescriptor.Key, StringComparison.Ordinal) &&
            string.Equals(root.EventProfileKey, grant.RootDescriptor.EventProfileKey, StringComparison.Ordinal));
        if (configuredRoot is null)
        {
            return false;
        }

        var profiles = _registry.Manifest.EventProfiles
            .Where(candidate => string.Equals(candidate.Key, configuredRoot.EventProfileKey, StringComparison.Ordinal))
            .ToArray();
        if (profiles.Length != 1 || !IsUsable(profiles[0]))
        {
            return false;
        }

        profile = profiles[0];
        return true;
    }

    private static bool IsUsable(FileManagerEventProfile profile) =>
        FileManagerIdentifier.IsValid(profile.Key) &&
        profile.EvidenceFields is { Count: > 0 } &&
        profile.EvidenceFields.All(field => Enum.IsDefined(field)) &&
        FileManagerIdentifier.IsValid(profile.ContentKey) &&
        profile.ContentVersion > 0 && profile.AtLeastOnce && profile.DuplicateTolerant;

    private static bool IsSafeLeafName(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 240 && value is not "." and not ".." &&
        !value.StartsWith('/') && !value.StartsWith('\\') && !value.Contains('/') && !value.Contains('\\') &&
        !value.Contains(':') && value.All(character => !char.IsControl(character));

    private static FileManagerUploadCompletedEventPolicyResult NoRecipients() =>
        new(FileManagerUploadCompletedEventPolicyOutcome.NoRecipients);

    private static FileManagerUploadCompletedEventPolicyResult NoDelivery() =>
        new(FileManagerUploadCompletedEventPolicyOutcome.NoDelivery);
}
