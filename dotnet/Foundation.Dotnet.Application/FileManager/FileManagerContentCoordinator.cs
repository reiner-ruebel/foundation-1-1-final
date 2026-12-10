using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Authorization-first composition for bounded staged content. It delegates
/// bytes and pickup exclusively to the shared artifact services and delegates
/// logical binding/lookup exclusively to the host's opaque provider.
/// </summary>
public sealed class FileManagerContentCoordinator(
    FileManagerAuthorizationGate authorization,
    IFileManagerManifestRegistry registry,
    IFileManagerContentPolicyProvider contentPolicy,
    IFileManagerContentStoragePolicy storagePolicy,
    IFileManagerContentBindingProvider binding,
    IArtifactAcquisitionService acquisition,
    IArtifactStreamService streams,
    IFileManagerUploadCompletedEventPolicyCoordinator? uploadCompletedEvents = null)
{
    private const string ScannerUnavailableFallbackEvidence = "ScannerUnavailableFallbackApplied";

    private readonly FileManagerAuthorizationGate _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
    private readonly IFileManagerManifestRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly IFileManagerContentPolicyProvider _contentPolicy = contentPolicy ?? throw new ArgumentNullException(nameof(contentPolicy));
    private readonly IFileManagerContentStoragePolicy _storagePolicy = storagePolicy ?? throw new ArgumentNullException(nameof(storagePolicy));
    private readonly IFileManagerContentBindingProvider _binding = binding ?? throw new ArgumentNullException(nameof(binding));
    private readonly IArtifactAcquisitionService _acquisition = acquisition ?? throw new ArgumentNullException(nameof(acquisition));
    private readonly IArtifactStreamService _streams = streams ?? throw new ArgumentNullException(nameof(streams));
    private readonly IFileManagerUploadCompletedEventPolicyCoordinator? _uploadCompletedEvents = uploadCompletedEvents;

    /// <summary>
    /// Obtains the declared source-receive profile only after authorizing the
    /// requested logical folder. The returned profile is deliberately not an
    /// authorization grant: <see cref="AcquireAsync"/> always authorizes and
    /// enforces the acquisition again after the host has read its input.
    /// </summary>
    public async Task<FileManagerContentAcquisitionAdmissionResult> AdmitAcquisitionAsync(
        FileManagerContentAcquisitionAdmissionRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            return AdmissionUnavailable();
        }

        var admission = await AuthorizeAcquisitionAsync(request.Subject, request.Folder, cancellationToken);
        return admission.Outcome switch
        {
            FileManagerContentAcquisitionAdmissionOutcome.Allowed => new FileManagerContentAcquisitionAdmissionResult(
                FileManagerContentAcquisitionAdmissionOutcome.Allowed,
                new FileManagerContentReceiveProfile(
                    admission.Limit!.MaxItemCount,
                    admission.Limit.MaxAggregateBytes)),
            FileManagerContentAcquisitionAdmissionOutcome.Forbidden => AdmissionForbidden(),
            _ => AdmissionUnavailable()
        };
    }

    /// <summary>
    /// Returns the manifest-derived receive profile for a folder already
    /// admitted by another current Foundation authorization context. The grant
    /// is validated against this registry; it is not a browser continuation.
    /// </summary>
    public async Task<FileManagerContentAcquisitionAdmissionResult> AdmitAuthorizedAcquisitionAsync(
        FileManagerAuthorizedContentAcquisitionAdmissionRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request?.FolderGrant is null)
        {
            return AdmissionUnavailable();
        }

        var admission = await AuthorizeAuthorizedAcquisitionAsync(request.FolderGrant, cancellationToken);
        return admission.Outcome switch
        {
            FileManagerContentAcquisitionAdmissionOutcome.Allowed => new FileManagerContentAcquisitionAdmissionResult(
                FileManagerContentAcquisitionAdmissionOutcome.Allowed,
                new FileManagerContentReceiveProfile(
                    admission.Limit!.MaxItemCount,
                    admission.Limit.MaxAggregateBytes)),
            FileManagerContentAcquisitionAdmissionOutcome.Forbidden => AdmissionForbidden(),
            _ => AdmissionUnavailable()
        };
    }

    public async Task<FileManagerContentAcquisitionResult> AcquireAsync(
        FileManagerContentAcquisitionRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.Items is null || request.Items.Count == 0)
        {
            return Rejected();
        }

        var admission = await AuthorizeAcquisitionAsync(request.Subject, request.Folder, cancellationToken);
        return await AcquireAuthorizedAsync(admission, request.Items, cancellationToken);
    }

    /// <summary>
    /// Continues staged acquisition only from a freshly evaluated Foundation
    /// grant. It retains every normal acquisition check and never accepts a
    /// host-provided folder, policy, limit, binding, or artifact result.
    /// </summary>
    public async Task<FileManagerContentAcquisitionResult> AcquireAuthorizedAsync(
        FileManagerAuthorizedContentAcquisitionRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request?.FolderGrant is null || request.Items is null || request.Items.Count == 0)
        {
            return Rejected();
        }

        var admission = await AuthorizeAuthorizedAcquisitionAsync(request.FolderGrant, cancellationToken);
        return await AcquireAuthorizedAsync(admission, request.Items, cancellationToken);
    }

    private async Task<FileManagerContentAcquisitionResult> AcquireAuthorizedAsync(
        AuthorizedAcquisitionAdmission admission,
        IReadOnlyList<FileManagerContentInput> items,
        CancellationToken cancellationToken)
    {
        if (admission.Outcome == FileManagerContentAcquisitionAdmissionOutcome.Forbidden)
        {
            return new FileManagerContentAcquisitionResult(FileManagerContentAcquisitionOutcome.Forbidden, 0);
        }

        if (admission.Outcome != FileManagerContentAcquisitionAdmissionOutcome.Allowed ||
            _storagePolicy.DatabaseStorageMaxBytes <= 0)
        {
            return Failed();
        }

        var grant = admission.Grant!;
        var limit = admission.Limit!;
        var contentProfile = admission.ContentProfile!;

        if (!ValidateDeclaredBatch(items, limit))
        {
            return Rejected();
        }

        var policy = await _contentPolicy.GetPolicyAsync(
            new FileManagerContentPolicyRequest(grant, contentProfile), cancellationToken);
        if (!IsUsable(policy))
        {
            return Failed();
        }

        if (!items.All(item => IsPermitted(item, policy!)))
        {
            return Rejected();
        }

        IReadOnlyList<ArtifactAcquisitionResult> acquired;
        try
        {
            acquired = await _acquisition.AcquireBatchAsync(new ArtifactAcquisitionBatchRequest
            {
                Items = items.Select(item => new ArtifactAcquisitionRequest
                {
                    FileName = item.FileName,
                    DeclaredContentType = item.DeclaredContentType,
                    DeclaredLength = item.DeclaredLength,
                    Content = item.Content,
                    Policy = ToArtifactPolicy(limit, policy!),
                    Artifact = new CreateArtifactRequest
                    {
                        ArtifactType = ResolveArtifactType(item.FileName),
                        Title = item.FileName,
                        Group = "FileManagerContent",
                        Producer = "Foundation.FileManager",
                        ProducerVersion = "v1",
                        RetentionCategory = "FileManager"
                    }
                }).ToArray(),
                Policy = ToArtifactPolicy(limit, policy!)
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InvalidOperationException)
        {
            return Rejected();
        }
        catch
        {
            return Failed();
        }

        if (acquired.Count != items.Count || acquired.Any(item => item.ArtifactId == Guid.Empty || item.Metadata.Status != ArtifactStatus.Available))
        {
            return Rejected();
        }

        FileManagerContentBindingResult bound;
        try
        {
            bound = await _binding.BindAsync(new FileManagerContentBindingRequest(
                grant,
                acquired.Select((item, index) => new FileManagerContentArtifact(
                    item.ArtifactId,
                    items[index].FileName,
                    items[index].DeclaredContentType)).ToArray()), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return Failed();
        }

        if (!bound.Succeeded || !MatchesRequestedBindings(bound.Resources, grant, items))
        {
            return Failed();
        }

        var fallbackEvidence = acquired.Any(item =>
            string.Equals(item.ScannerStatus, ArtifactScannerStatus.Unavailable.ToString(), StringComparison.Ordinal))
            ? ScannerUnavailableFallbackEvidence
            : null;
        var upload = CreateUploadCompletedEvent(grant, acquired, items);
        var eventPolicy = await EvaluateUploadCompletedEventAsync(upload, cancellationToken);
        return new FileManagerContentAcquisitionResult(
            FileManagerContentAcquisitionOutcome.Success,
            bound.Resources.Count,
            fallbackEvidence,
            upload.EventId,
            eventPolicy);
    }

    public async Task<FileManagerContentPickupResult> OpenReadAsync(
        FileManagerContentPickupRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            return Unavailable();
        }

        var authorization = await _authorization.AuthorizeAsync(
            new FileManagerAuthorizationRequest(request.Subject, request.File, FileManagerOperation.ReadDownload),
            cancellationToken);
        if (!authorization.IsAllowed)
        {
            return new FileManagerContentPickupResult(FileManagerContentPickupOutcome.Forbidden, null);
        }

        return await OpenReadAuthorizedAsync(
            new FileManagerAuthorizedContentPickupRequest(authorization.Grant!),
            cancellationToken);
    }

    /// <summary>
    /// Opens a stream only after a caller has supplied a current Foundation
    /// grant for the exact file.  The catalog association remains mandatory
    /// and the artifact stream service still invokes its application pickup
    /// authorizer immediately before opening content.
    /// </summary>
    public async Task<FileManagerContentPickupResult> OpenReadAuthorizedAsync(
        FileManagerAuthorizedContentPickupRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request?.FileGrant is null || request.FileGrant.Subject is null ||
            request.FileGrant.Operation != FileManagerOperation.ReadDownload ||
            !FileManagerIdentifier.IsValid(request.FileGrant.Subject.Key) ||
            !FileManagerLogicalResourceReference.TryNormalize(
                new FileManagerLogicalResourceRequest(request.FileGrant.Resource.RootKey, request.FileGrant.Resource.Segments),
                out _))
        {
            return Unavailable();
        }

        FileManagerContentReference? reference;
        try
        {
            reference = await _binding.ResolveAsync(request.FileGrant, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return Unavailable();
        }

        if (reference is null || reference.ArtifactId == Guid.Empty || !IsSafeAssociation(reference.PickupAuthorization))
        {
            return Unavailable();
        }

        var pickupAuthorization = request.PickupAuthorization ?? reference.PickupAuthorization;
        if (!IsSafeAssociation(pickupAuthorization))
        {
            return Unavailable();
        }

        var stream = await _streams.OpenReadAsync(
            new ArtifactOpenRequest(reference.ArtifactId, pickupAuthorization), cancellationToken);
        return stream is null
            ? Unavailable()
            : new FileManagerContentPickupResult(FileManagerContentPickupOutcome.Success, stream);
    }

    private static FileManagerContentAcquisitionResult Rejected() =>
        new(FileManagerContentAcquisitionOutcome.Rejected, 0);

    private static FileManagerContentAcquisitionResult Failed() =>
        new(FileManagerContentAcquisitionOutcome.Failed, 0);

    private static FileManagerContentAcquisitionAdmissionResult AdmissionForbidden() =>
        new(FileManagerContentAcquisitionAdmissionOutcome.Forbidden, null);

    private static FileManagerContentAcquisitionAdmissionResult AdmissionUnavailable() =>
        new(FileManagerContentAcquisitionAdmissionOutcome.Unavailable, null);

    private static FileManagerContentPickupResult Unavailable() =>
        new(FileManagerContentPickupOutcome.Unavailable, null);

    private async Task<AuthorizedAcquisitionAdmission> AuthorizeAcquisitionAsync(
        FileManagerSubject subject,
        FileManagerLogicalResourceRequest folder,
        CancellationToken cancellationToken)
    {
        var authorization = await _authorization.AuthorizeAsync(
            new FileManagerAuthorizationRequest(subject, folder, FileManagerOperation.AcquireUpload),
            cancellationToken);
        if (!authorization.IsAllowed)
        {
            return new AuthorizedAcquisitionAdmission(FileManagerContentAcquisitionAdmissionOutcome.Forbidden, null, null, null);
        }

        var grant = authorization.Grant!;
        var limit = _registry.Manifest.LimitProfiles.SingleOrDefault(profile =>
            string.Equals(profile.Key, grant.RootDescriptor.LimitProfileKey, StringComparison.Ordinal));
        var contentProfile = _registry.Manifest.ContentProfiles.SingleOrDefault(profile =>
            string.Equals(profile.Key, grant.RootDescriptor.ContentProfileKey, StringComparison.Ordinal));
        if (limit is null || contentProfile is null || limit.MaxItemCount <= 0 || limit.MaxAggregateBytes <= 0)
        {
            return new AuthorizedAcquisitionAdmission(FileManagerContentAcquisitionAdmissionOutcome.Unavailable, null, null, null);
        }

        return new AuthorizedAcquisitionAdmission(
            FileManagerContentAcquisitionAdmissionOutcome.Allowed,
            grant,
            limit,
            contentProfile);
    }

    private Task<AuthorizedAcquisitionAdmission> AuthorizeAuthorizedAcquisitionAsync(
        FileManagerAuthorizationGrant grant,
        CancellationToken cancellationToken)
    {
        if (!IsUsableAuthorizedAcquisitionGrant(grant, out var descriptor))
        {
            return Task.FromResult(new AuthorizedAcquisitionAdmission(
                FileManagerContentAcquisitionAdmissionOutcome.Forbidden, null, null, null));
        }

        var limit = _registry.Manifest.LimitProfiles.SingleOrDefault(profile =>
            string.Equals(profile.Key, descriptor!.LimitProfileKey, StringComparison.Ordinal));
        var contentProfile = _registry.Manifest.ContentProfiles.SingleOrDefault(profile =>
            string.Equals(profile.Key, descriptor!.ContentProfileKey, StringComparison.Ordinal));
        return Task.FromResult(limit is null || contentProfile is null || limit.MaxItemCount <= 0 || limit.MaxAggregateBytes <= 0
            ? new AuthorizedAcquisitionAdmission(FileManagerContentAcquisitionAdmissionOutcome.Unavailable, null, null, null)
            : new AuthorizedAcquisitionAdmission(FileManagerContentAcquisitionAdmissionOutcome.Allowed, grant, limit, contentProfile));
    }

    private bool IsUsableAuthorizedAcquisitionGrant(
        FileManagerAuthorizationGrant? grant,
        out FileManagerRootDescriptor? descriptor)
    {
        descriptor = null;
        if (grant is null || grant.Subject is null || grant.Operation != FileManagerOperation.AcquireUpload ||
            !FileManagerIdentifier.IsValid(grant.Subject.Key) || !FileManagerIdentifier.IsValid(grant.EffectiveRoot.DescriptorKey) ||
            !FileManagerIdentifier.IsValid(grant.EffectiveRoot.RootKey) || !Enum.IsDefined(grant.EffectiveRoot.Kind) ||
            !FileManagerLogicalResourceReference.TryNormalize(
                new FileManagerLogicalResourceRequest(grant.Resource.RootKey, grant.Resource.Segments), out _) ||
            !_registry.Manifest.EnabledCapabilities.HasFlag(FileManagerCapability.AcquireUpload))
        {
            return false;
        }

        try
        {
            descriptor = _registry.GetRootDescriptor(grant.EffectiveRoot.DescriptorKey);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        return descriptor == grant.RootDescriptor && descriptor.Kind == grant.EffectiveRoot.Kind;
    }

    private ArtifactAcquisitionPolicy ToArtifactPolicy(
        FileManagerLimitProfile limit,
        FileManagerContentPolicy policy) =>
        new()
        {
            MaxItemBytes = limit.MaxAggregateBytes,
            MaxItemCount = limit.MaxItemCount,
            MaxAggregateBytes = limit.MaxAggregateBytes,
            DatabaseStorageMaxBytes = _storagePolicy.DatabaseStorageMaxBytes,
            AllowUnavailableScanner = policy.AllowUnavailableScanner,
            AllowFaultedScanner = policy.AllowFaultedScanner
        };

    private static bool ValidateDeclaredBatch(
        IReadOnlyList<FileManagerContentInput> items,
        FileManagerLimitProfile limit)
    {
        if (items.Count == 0 || items.Count > limit.MaxItemCount)
        {
            return false;
        }

        long declaredAggregate = 0;
        foreach (var item in items)
        {
            if (item is null || !IsSafeFileName(item.FileName) || item.Content is null ||
                (item.DeclaredLength is long declaredLength && declaredLength <= 0))
            {
                return false;
            }

            if (item.DeclaredLength is long length)
            {
                try
                {
                    declaredAggregate = checked(declaredAggregate + length);
                }
                catch (OverflowException)
                {
                    return false;
                }

                if (length > limit.MaxAggregateBytes || declaredAggregate > limit.MaxAggregateBytes)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsUsable(FileManagerContentPolicy? policy) =>
        policy is not null && policy.AllowedExtensions is not null && policy.AllowedContentTypes is not null;

    private static bool IsPermitted(FileManagerContentInput item, FileManagerContentPolicy policy)
    {
        var extension = Path.GetExtension(item.FileName);
        if (string.IsNullOrWhiteSpace(extension) || !policy.AllowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        var contentType = NormalizeContentType(item.DeclaredContentType);
        return contentType is null || policy.AllowedContentTypes.Contains(contentType, StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsSafeFileName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 240 || value is "." or ".." ||
            value.StartsWith('/') || value.StartsWith('\\') || value.Contains('/') || value.Contains('\\') || value.Contains(':'))
        {
            return false;
        }

        return value.All(character => !char.IsControl(character));
    }

    private static bool IsSafeAssociation(ArtifactPickupAuthorizationContext? association) =>
        association is not null && !string.IsNullOrWhiteSpace(association.AssociationKey) &&
        association.AssociationKey.Length <= 256 && association.AssociationKey.All(character => !char.IsControl(character));

    private static bool MatchesRequestedBindings(
        IReadOnlyList<FileManagerLogicalResourceReference>? resources,
        FileManagerAuthorizationGrant folderGrant,
        IReadOnlyList<FileManagerContentInput> items)
    {
        if (resources is null || resources.Count != items.Count)
        {
            return false;
        }

        return resources.Select((resource, index) =>
                resource is not null &&
                string.Equals(resource.RootKey, folderGrant.Resource.RootKey, StringComparison.Ordinal) &&
                resource.Segments.SequenceEqual(folderGrant.Resource.Segments.Append(items[index].FileName), StringComparer.Ordinal))
            .All(matches => matches);
    }

    private static string? NormalizeContentType(string? contentType) =>
        string.IsNullOrWhiteSpace(contentType) ? null : contentType.Split(';', 2)[0].Trim();

    private static ArtifactType ResolveArtifactType(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".json" => ArtifactType.Json,
        ".csv" => ArtifactType.Csv,
        ".xlsx" => ArtifactType.Excel,
        ".txt" => ArtifactType.Text,
        ".pdf" => ArtifactType.Pdf,
        ".png" => ArtifactType.Png,
        _ => ArtifactType.Other
    };

    private async Task<FileManagerUploadCompletedEventPolicyResult> EvaluateUploadCompletedEventAsync(
        FileManagerUploadCompletedEvent upload,
        CancellationToken cancellationToken)
    {
        if (_uploadCompletedEvents is null)
        {
            return new(FileManagerUploadCompletedEventPolicyOutcome.NoDelivery);
        }

        try
        {
            return await _uploadCompletedEvents.EvaluateAsync(upload, cancellationToken) ??
                new(FileManagerUploadCompletedEventPolicyOutcome.NoDelivery);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return new(FileManagerUploadCompletedEventPolicyOutcome.NoDelivery);
        }
    }

    private static FileManagerUploadCompletedEvent CreateUploadCompletedEvent(
        FileManagerAuthorizationGrant grant,
        IReadOnlyList<ArtifactAcquisitionResult> acquired,
        IReadOnlyList<FileManagerContentInput> acceptedItems)
    {
        // The source items have already passed Foundation leaf-name validation,
        // artifact acquisition, and exact binding. Do not project arbitrary
        // artifact metadata into the policy seam: a host or storage adapter
        // must not turn it into a native path-like value.
        var items = acquired.Select((item, index) => new FileManagerUploadCompletedItem(
            item.ArtifactId,
            acceptedItems[index].FileName,
            item.Metadata.MimeType,
            item.Metadata.ContentLength)).ToArray();
        return new FileManagerUploadCompletedEvent(
            CreateUploadCompletedEventId(grant, items),
            grant,
            items.Length,
            items);
    }

    private static Guid CreateUploadCompletedEventId(
        FileManagerAuthorizationGrant grant,
        IReadOnlyList<FileManagerUploadCompletedItem> items) =>
        FileManagerUploadCompletedEventIdentity.Create(
            grant,
            items.Select(item => item.ArtifactId));

    private sealed record AuthorizedAcquisitionAdmission(
        FileManagerContentAcquisitionAdmissionOutcome Outcome,
        FileManagerAuthorizationGrant? Grant,
        FileManagerLimitProfile? Limit,
        FileManagerContentProfile? ContentProfile);
}
