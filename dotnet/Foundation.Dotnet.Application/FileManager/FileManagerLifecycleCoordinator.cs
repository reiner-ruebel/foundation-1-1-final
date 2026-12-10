using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Authorization-first composition of a single logical File Manager item and
/// its existing Foundation artifact lifecycle. The two stores are deliberately
/// not treated as a distributed transaction: logical state changes first and
/// is boundedly compensated if artifact transition does not succeed.
/// </summary>
public sealed class FileManagerLifecycleCoordinator(
    FileManagerAuthorizationGate authorization,
    IFileManagerManifestRegistry registry,
    IFileManagerLifecycleAssociationProvider associations,
    IArtifactLifecycleService artifacts,
    IFileManagerArtifactLifecycleScope lifecycleScope,
    IFileManagerLifecycleAssociationLeaseProvider leases,
    IFileManagerLifecycleEventPolicyCoordinator eventPolicies)
{
    private const int DefaultActivityTake = 25;
    private const int MaxActivityTake = 100;

    private readonly FileManagerAuthorizationGate _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
    private readonly IFileManagerManifestRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly IFileManagerLifecycleAssociationProvider _associations = associations ?? throw new ArgumentNullException(nameof(associations));
    private readonly IArtifactLifecycleService _artifacts = artifacts ?? throw new ArgumentNullException(nameof(artifacts));
    private readonly IFileManagerArtifactLifecycleScope _lifecycleScope = lifecycleScope ?? throw new ArgumentNullException(nameof(lifecycleScope));
    private readonly IFileManagerLifecycleAssociationLeaseProvider _leases = leases ?? throw new ArgumentNullException(nameof(leases));
    private readonly IFileManagerLifecycleEventPolicyCoordinator _eventPolicies = eventPolicies ?? throw new ArgumentNullException(nameof(eventPolicies));

    public async Task<FileManagerLifecycleResult> ExecuteAsync(
        FileManagerLifecycleRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateRequest(request, out var normalizedResource) || normalizedResource is null)
        {
            return Rejected();
        }

        var operation = ToOperation(request!.Intent);
        var authorization = await _authorization.AuthorizeAsync(new FileManagerAuthorizationRequest(
            request.Subject,
            new FileManagerLogicalResourceRequest(normalizedResource.RootKey, normalizedResource.Segments),
            operation), cancellationToken);
        if (!authorization.IsAllowed || authorization.Grant is null)
        {
            return Forbidden();
        }

        if (!IsUndoable(authorization.Grant.RootDescriptor, FileManagerOperation.Delete))
        {
            return Rejected();
        }

        var association = await _associations.ResolveAsync(authorization.Grant, ToPurpose(request.Intent), cancellationToken);
        if (association.Outcome != FileManagerLifecycleAssociationOutcome.Eligible ||
            !IsValidAssociation(association.Association, authorization.Grant.Subject))
        {
            return MapAssociation(association.Outcome);
        }

        // The first resolve supplies only the opaque coordination key. A
        // waiting request must re-establish both authorization and current
        // association eligibility after it owns the exact-key lease.
        var leasedAssociation = association.Association!;
        var associationKey = leasedAssociation.AssociationKey;
        await using var lease = await _leases.AcquireAsync(associationKey, cancellationToken);

        authorization = await _authorization.AuthorizeAsync(new FileManagerAuthorizationRequest(
            request.Subject,
            new FileManagerLogicalResourceRequest(normalizedResource.RootKey, normalizedResource.Segments),
            operation), cancellationToken);
        if (!authorization.IsAllowed || authorization.Grant is null)
        {
            return Forbidden();
        }

        if (!IsUndoable(authorization.Grant.RootDescriptor, FileManagerOperation.Delete))
        {
            return Rejected();
        }

        association = await _associations.ResolveAsync(authorization.Grant, ToPurpose(request.Intent), cancellationToken);
        if (association.Outcome != FileManagerLifecycleAssociationOutcome.Eligible ||
            !IsValidAssociation(association.Association, authorization.Grant.Subject))
        {
            return MapAssociation(association.Outcome);
        }

        if (!IsSameAssociation(association.Association!, leasedAssociation, authorization.Grant.Subject))
        {
            return Conflict();
        }

        var logicalTransition = await _associations.TransitionAsync(association.Association!, request.Intent, cancellationToken);
        if (logicalTransition.Outcome != FileManagerLifecycleAssociationUpdateOutcome.Succeeded)
        {
            return MapUpdate(logicalTransition.Outcome);
        }

        var artifactAction = ToArtifactAction(request.Intent);
        ArtifactLifecycleResult artifactTransition;
        try
        {
            using (_lifecycleScope.Enter(new FileManagerArtifactLifecycleAuthorization(
                       authorization.Grant.Subject,
                       association.Association!.ArtifactId,
                       association.Association.AssociationKey,
                       artifactAction)))
            {
                artifactTransition = await _artifacts.TransitionAsync(
                    new ArtifactLifecycleRequest(association.Association.ArtifactId, artifactAction), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            await TryCompensateAsync(association.Association!, Inverse(request.Intent), CancellationToken.None);
            throw;
        }
        catch
        {
            await TryCompensateAsync(association.Association!, Inverse(request.Intent), CancellationToken.None);
            return Failed();
        }

        if (artifactTransition.Succeeded)
        {
            var eventPolicy = await _eventPolicies.EvaluateAsync(
                authorization.Grant,
                request.Intent,
                CancellationToken.None);
            return Success(eventPolicy);
        }

        // The artifact transition wrote no success activity on failure. Restore
        // the logical state once; never schedule retries or background repair.
        await TryCompensateAsync(association.Association!, Inverse(request.Intent), CancellationToken.None);
        return artifactTransition.Failure == ArtifactLifecycleFailure.InvalidState
            ? Conflict()
            : Failed();
    }

    public async Task<FileManagerLifecycleActivityResult> GetActivityAsync(
        FileManagerLifecycleActivityRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateActivityRequest(request, out var normalizedResource) || normalizedResource is null)
        {
            return new(FileManagerLifecycleOutcome.Rejected, []);
        }

        var authorization = await _authorization.AuthorizeAsync(new FileManagerAuthorizationRequest(
            request!.Subject,
            new FileManagerLogicalResourceRequest(normalizedResource.RootKey, normalizedResource.Segments),
            FileManagerOperation.Restore), cancellationToken);
        if (!authorization.IsAllowed || authorization.Grant is null ||
            !IsUndoable(authorization.Grant.RootDescriptor, FileManagerOperation.Delete))
        {
            return new(FileManagerLifecycleOutcome.Forbidden, []);
        }

        var association = await _associations.ResolveAsync(authorization.Grant, FileManagerLifecycleAssociationPurpose.Activity, cancellationToken);
        if (association.Outcome != FileManagerLifecycleAssociationOutcome.Eligible ||
            !IsValidAssociation(association.Association, authorization.Grant.Subject))
        {
            return new(MapAssociation(association.Outcome).Outcome, []);
        }

        IReadOnlyList<ArtifactLifecycleActivityDto> activity;
        using (_lifecycleScope.Enter(new FileManagerArtifactLifecycleAuthorization(
                   authorization.Grant.Subject,
                   association.Association!.ArtifactId,
                   association.Association.AssociationKey,
                   Action: null)))
        {
            activity = await _artifacts.GetActivityAsync(
                association.Association.ArtifactId,
                Math.Clamp(request.Take <= 0 ? DefaultActivityTake : request.Take, 1, MaxActivityTake),
                cancellationToken);
        }

        var items = activity
            .Where(item => string.Equals(item.ActorUserId, authorization.Grant.Subject.Key, StringComparison.Ordinal))
            .Where(item => item.Action is ArtifactLifecycleAction.Recycle or ArtifactLifecycleAction.Restore)
            .Select(item => new FileManagerLifecycleActivityItem(
                item.Action == ArtifactLifecycleAction.Recycle ? FileManagerLifecycleIntent.Recycle : FileManagerLifecycleIntent.Undo,
                item.OccurredAtUtc))
            .ToArray();
        return new(FileManagerLifecycleOutcome.Success, items);
    }

    private async Task TryCompensateAsync(
        FileManagerLifecycleAssociation association,
        FileManagerLifecycleIntent intent,
        CancellationToken cancellationToken)
    {
        try
        {
            await _associations.TransitionAsync(association, intent, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // A second store may already be unavailable. There is no worker,
            // timer, or success claim to hide that condition.
        }
    }

    private bool IsUndoable(FileManagerRootDescriptor root, FileManagerOperation operation) =>
        _registry.Manifest.RetentionProfiles.Any(profile =>
            string.Equals(profile.Key, root.RetentionProfileKey, StringComparison.Ordinal) &&
            profile.FutureUndoableOperations.Contains(operation));

    private static bool TryValidateRequest(
        FileManagerLifecycleRequest? request,
        out FileManagerLogicalResourceReference? resource)
    {
        resource = null;
        return request is not null && request.Subject is not null &&
               FileManagerIdentifier.IsValid(request.Subject.Key) &&
               Enum.IsDefined(request.Intent) &&
               FileManagerLogicalResourceReference.TryNormalize(request.Resource, out resource) &&
               resource is not null && resource.Segments.Count > 0;
    }

    private static bool TryValidateActivityRequest(
        FileManagerLifecycleActivityRequest? request,
        out FileManagerLogicalResourceReference? resource)
    {
        resource = null;
        return request is not null && request.Subject is not null &&
               FileManagerIdentifier.IsValid(request.Subject.Key) &&
               FileManagerLogicalResourceReference.TryNormalize(request.Resource, out resource) &&
               resource is not null && resource.Segments.Count > 0;
    }

    private static bool IsValidAssociation(FileManagerLifecycleAssociation? association, FileManagerSubject subject) =>
        association is { Subject: not null } && association.ArtifactId != Guid.Empty &&
        FileManagerIdentifier.IsValid(association.AssociationKey) &&
        string.Equals(association.Subject.Key, subject.Key, StringComparison.Ordinal);

    private static bool IsSameAssociation(
        FileManagerLifecycleAssociation association,
        FileManagerLifecycleAssociation leasedAssociation,
        FileManagerSubject subject) =>
        IsValidAssociation(association, subject) &&
        association.ArtifactId == leasedAssociation.ArtifactId &&
        string.Equals(association.AssociationKey, leasedAssociation.AssociationKey, StringComparison.Ordinal);

    private static FileManagerOperation ToOperation(FileManagerLifecycleIntent intent) => intent switch
    {
        FileManagerLifecycleIntent.Recycle => FileManagerOperation.Delete,
        FileManagerLifecycleIntent.Undo => FileManagerOperation.Restore,
        _ => throw new InvalidOperationException("The File Manager lifecycle intent is invalid.")
    };

    private static ArtifactLifecycleAction ToArtifactAction(FileManagerLifecycleIntent intent) => intent switch
    {
        FileManagerLifecycleIntent.Recycle => ArtifactLifecycleAction.Recycle,
        FileManagerLifecycleIntent.Undo => ArtifactLifecycleAction.Restore,
        _ => throw new InvalidOperationException("The File Manager lifecycle intent is invalid.")
    };

    private static FileManagerLifecycleIntent Inverse(FileManagerLifecycleIntent intent) => intent switch
    {
        FileManagerLifecycleIntent.Recycle => FileManagerLifecycleIntent.Undo,
        FileManagerLifecycleIntent.Undo => FileManagerLifecycleIntent.Recycle,
        _ => throw new InvalidOperationException("The File Manager lifecycle intent is invalid.")
    };

    private static FileManagerLifecycleAssociationPurpose ToPurpose(FileManagerLifecycleIntent intent) => intent switch
    {
        FileManagerLifecycleIntent.Recycle => FileManagerLifecycleAssociationPurpose.Recycle,
        FileManagerLifecycleIntent.Undo => FileManagerLifecycleAssociationPurpose.Undo,
        _ => throw new InvalidOperationException("The File Manager lifecycle intent is invalid.")
    };

    private static FileManagerLifecycleResult MapAssociation(FileManagerLifecycleAssociationOutcome outcome) => outcome switch
    {
        FileManagerLifecycleAssociationOutcome.Conflict => Conflict(),
        FileManagerLifecycleAssociationOutcome.Failed => Failed(),
        _ => Rejected()
    };

    private static FileManagerLifecycleResult MapUpdate(FileManagerLifecycleAssociationUpdateOutcome outcome) => outcome switch
    {
        FileManagerLifecycleAssociationUpdateOutcome.Conflict => Conflict(),
        _ => Failed()
    };

    private static FileManagerLifecycleResult Success(FileManagerLifecycleEventPolicyResult? eventPolicy = null) =>
        new(FileManagerLifecycleOutcome.Success, eventPolicy);
    private static FileManagerLifecycleResult Forbidden() => new(FileManagerLifecycleOutcome.Forbidden);
    private static FileManagerLifecycleResult Rejected() => new(FileManagerLifecycleOutcome.Rejected);
    private static FileManagerLifecycleResult Conflict() => new(FileManagerLifecycleOutcome.Conflict);
    private static FileManagerLifecycleResult Failed() => new(FileManagerLifecycleOutcome.Failed);
}
