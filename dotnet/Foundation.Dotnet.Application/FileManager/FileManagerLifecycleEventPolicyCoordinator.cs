namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Performs the bounded File Manager event-policy inspection that follows a
/// successful Recycle or Undo. It deliberately stops at the recipient policy:
/// no intent, outbox, template, sender, worker, persistence, or notification
/// behavior is composed here.
/// </summary>
public sealed class FileManagerLifecycleEventPolicyCoordinator(
    IFileManagerManifestRegistry registry) : IFileManagerLifecycleEventPolicyCoordinator
{
    private readonly IFileManagerManifestRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));

    public async Task<FileManagerLifecycleEventPolicyResult> EvaluateAsync(
        FileManagerAuthorizationGrant grant,
        FileManagerLifecycleIntent intent,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (!TrySelectProfile(grant, intent, out var profile) || profile is null)
            {
                return NoDelivery();
            }

            var recipients = await _registry.EventRecipients.GetRecipientsAsync(
                new FileManagerLifecycleEventRecipientRequest(grant.Subject, profile.Key, intent),
                cancellationToken);
            return recipients is null || recipients.Count == 0
                ? NoRecipients()
                : NoDelivery();
        }
        catch (Exception)
        {
            // Event policy is intentionally post-terminal and non-blocking.
            // An unavailable or malformed policy never changes a truthful
            // lifecycle success into a delivery claim, retry, or repair path.
            return NoDelivery();
        }
    }

    private bool TrySelectProfile(
        FileManagerAuthorizationGrant? grant,
        FileManagerLifecycleIntent intent,
        out FileManagerEventProfile? profile)
    {
        profile = null;
        if (grant is null || grant.Subject is null ||
            !FileManagerIdentifier.IsValid(grant.Subject.Key) ||
            !Enum.IsDefined(intent) ||
            !FileManagerIdentifier.IsValid(grant.EffectiveRoot.DescriptorKey) ||
            grant.RootDescriptor is null ||
            !FileManagerIdentifier.IsValid(grant.RootDescriptor.Key) ||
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

    private static FileManagerLifecycleEventPolicyResult NoRecipients() =>
        new(FileManagerLifecycleEventPolicyOutcome.NoRecipients);

    private static FileManagerLifecycleEventPolicyResult NoDelivery() =>
        new(FileManagerLifecycleEventPolicyOutcome.NoDelivery);
}
