namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// The only path to a resource resolver. It validates the logical request and
/// establishes an explicit policy grant before metadata, content, or operation
/// resolution can be attempted.
/// </summary>
public sealed class FileManagerAuthorizationGate(IFileManagerManifestRegistry registry)
{
    private readonly IFileManagerManifestRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));

    public async Task<FileManagerAuthorizationResult> AuthorizeAsync(
        FileManagerAuthorizationRequest? request,
        CancellationToken cancellationToken = default)
    {
        var subject = request?.Subject;
        if (request is null || subject is null || !FileManagerIdentifier.IsValid(subject.Key) ||
            !FileManagerLogicalResourceReference.TryNormalize(request.Resource, out var resource) ||
            !Enum.IsDefined(request.Operation))
        {
            return FileManagerAuthorizationResult.Deny(
                request is not null && !Enum.IsDefined(request.Operation)
                    ? FileManagerDenialCode.UnknownOperation
                    : FileManagerDenialCode.InvalidRequest);
        }

        if (!HasCapability(request.Operation))
        {
            return FileManagerAuthorizationResult.Deny(FileManagerDenialCode.CapabilityDisabled);
        }

        var effectiveRoots = await _registry.EffectiveRoots.GetEffectiveRootsAsync(subject, cancellationToken);
        var effectiveRoot = effectiveRoots.SingleOrDefault(root =>
            FileManagerIdentifier.IsValid(root.DescriptorKey) &&
            FileManagerIdentifier.IsValid(root.RootKey) &&
            root.RootKey == resource!.RootKey &&
            Enum.IsDefined(root.Kind));

        if (effectiveRoot is null)
        {
            return FileManagerAuthorizationResult.Deny(FileManagerDenialCode.RootNotAssigned);
        }

        FileManagerRootDescriptor rootDescriptor;
        try
        {
            rootDescriptor = _registry.GetRootDescriptor(effectiveRoot.DescriptorKey);
        }
        catch (InvalidOperationException)
        {
            return FileManagerAuthorizationResult.Deny(FileManagerDenialCode.RootNotAssigned);
        }

        if (rootDescriptor.Kind != effectiveRoot.Kind)
        {
            return FileManagerAuthorizationResult.Deny(FileManagerDenialCode.RootNotAssigned);
        }

        var profile = await _registry.Profiles.GetProfileAsync(
            new FileManagerProfileLookupRequest(rootDescriptor, request.Operation), cancellationToken);
        if (profile is null || !IsProfileDeclared(rootDescriptor, profile.ProfileKey, request.Operation))
        {
            return FileManagerAuthorizationResult.Deny(FileManagerDenialCode.MissingProfile);
        }

        var direct = await GetDecisionAsync(subject, effectiveRoot, resource!, request.Operation, cancellationToken);
        if (direct is not null)
        {
            if (!direct.IsAllowed)
            {
                return FileManagerAuthorizationResult.Deny(FileManagerDenialCode.ExplicitDeny);
            }

            return Allow(subject, effectiveRoot, resource!, request.Operation, rootDescriptor);
        }

        var parent = resource!.Parent();
        while (!ReferenceEquals(parent, resource) && parent.Segments.Count < resource.Segments.Count)
        {
            var inherited = await GetDecisionAsync(subject, effectiveRoot, parent, request.Operation, cancellationToken);
            if (inherited is not null && inherited.IsAllowed && inherited.IsInheritable)
            {
                return Allow(subject, effectiveRoot, resource, request.Operation, rootDescriptor);
            }

            if (parent.Segments.Count == 0)
            {
                break;
            }

            parent = parent.Parent();
        }

        return FileManagerAuthorizationResult.Deny(FileManagerDenialCode.NoExplicitAllow);
    }

    private async Task<FileManagerPolicyDecision?> GetDecisionAsync(
        FileManagerSubject subject,
        FileManagerEffectiveRoot root,
        FileManagerLogicalResourceReference scope,
        FileManagerOperation operation,
        CancellationToken cancellationToken)
    {
        var decision = await _registry.Policy.GetPolicyAsync(
            new FileManagerPolicyRequest(subject, root, scope, operation), cancellationToken);
        return decision is not null && IsExactScope(decision.Scope, scope)
            ? decision
            : null;
    }

    private bool HasCapability(FileManagerOperation operation) =>
        operation switch
        {
            FileManagerOperation.BrowseMetadata => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.BrowseMetadata),
            FileManagerOperation.ReadDownload => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.ReadDownload),
            FileManagerOperation.AcquireUpload => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.AcquireUpload),
            FileManagerOperation.CreateFolder => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.CreateFolder),
            FileManagerOperation.Rename => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Rename),
            FileManagerOperation.Copy => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Copy),
            FileManagerOperation.Move => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Move),
            FileManagerOperation.Delete => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Delete),
            FileManagerOperation.Restore => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Restore),
            FileManagerOperation.Share => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Share),
            FileManagerOperation.Archive => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Archive),
            FileManagerOperation.Preview => _registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.Preview),
            _ => false
        };

    private static bool IsProfileDeclared(FileManagerRootDescriptor root, string? profileKey, FileManagerOperation operation)
    {
        if (!FileManagerIdentifier.IsValid(profileKey))
        {
            return false;
        }

        return operation switch
        {
            FileManagerOperation.AcquireUpload => string.Equals(root.LimitProfileKey, profileKey, StringComparison.Ordinal),
            FileManagerOperation.Archive => string.Equals(root.ArchiveProfileKey, profileKey, StringComparison.Ordinal),
            FileManagerOperation.Preview => string.Equals(root.PreviewProfileKey, profileKey, StringComparison.Ordinal),
            _ => string.Equals(root.ContentProfileKey, profileKey, StringComparison.Ordinal)
        };
    }

    private static bool IsExactScope(FileManagerLogicalResourceReference actual, FileManagerLogicalResourceReference expected) =>
        actual.RootKey == expected.RootKey && actual.Segments.SequenceEqual(expected.Segments, StringComparer.Ordinal);

    private static FileManagerAuthorizationResult Allow(
        FileManagerSubject subject,
        FileManagerEffectiveRoot root,
        FileManagerLogicalResourceReference resource,
        FileManagerOperation operation,
        FileManagerRootDescriptor descriptor) =>
        new(new FileManagerAuthorizationGrant(subject, root, resource, operation, descriptor), FileManagerDenialCode.None);
}

public sealed class FileManagerAuthorizedResourceGateway(
    FileManagerAuthorizationGate gate,
    IFileManagerManifestRegistry registry)
{
    private readonly FileManagerAuthorizationGate _gate = gate ?? throw new ArgumentNullException(nameof(gate));
    private readonly IFileManagerManifestRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));

    public async Task<FileManagerAuthorizedResourceResult> ResolveAsync(
        FileManagerAuthorizationRequest request,
        CancellationToken cancellationToken = default)
    {
        var authorization = await _gate.AuthorizeAsync(request, cancellationToken);
        if (!authorization.IsAllowed)
        {
            return new FileManagerAuthorizedResourceResult(authorization, null);
        }

        var resource = await _registry.ResourceResolver.ResolveAsync(authorization.Grant!, cancellationToken);
        if (resource is null || resource.RootKey != authorization.Grant!.Resource.RootKey ||
            !FileManagerIdentifier.IsValid(resource.RootKey) || !FileManagerIdentifier.IsValid(resource.ResourceKey) ||
            !FileManagerIdentifier.IsValid(resource.OpaqueLocationKey))
        {
            return new FileManagerAuthorizedResourceResult(
                FileManagerAuthorizationResult.Deny(FileManagerDenialCode.ResourceMismatch), null);
        }

        return new FileManagerAuthorizedResourceResult(authorization, resource);
    }
}
