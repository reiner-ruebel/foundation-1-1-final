namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// The five synchronous File Manager operation intents. This contract does
/// not select a queue, worker, storage implementation, or user-interface
/// interaction model.
/// </summary>
public enum FileManagerOperationKind
{
    CreateFolder = 1,
    Rename = 2,
    Copy = 3,
    Move = 4,
    Delete = 5
}

/// <summary>
/// A bounded logical-resource command. Later user-interface composition may
/// supply its opaque resource IDs from the one controlled session-local
/// selection set; those IDs never convey authority and are authorized again
/// by <see cref="FileManagerOperationService"/>.
/// </summary>
public sealed record FileManagerOperationRequest(
    FileManagerSubject Subject,
    FileManagerOperationKind Kind,
    IReadOnlyList<FileManagerLogicalResourceRequest> Sources,
    FileManagerLogicalResourceRequest? TargetFolder = null,
    string? NewName = null);

/// <summary>
/// A current set of grants supplied by another Foundation authorization
/// coordinator. This keeps the operation provider seam reusable for opaque
/// virtual workspaces without reinterpreting those workspaces as ordinary
/// host roots. Callers must establish every grant immediately before use.
/// </summary>
public sealed record FileManagerAuthorizedOperationRequest(
    FileManagerSubject Subject,
    FileManagerOperationKind Kind,
    IReadOnlyList<FileManagerAuthorizationGrant> SourceGrants,
    FileManagerAuthorizationGrant? TargetFolderGrant = null,
    string? NewName = null);

/// <summary>
/// One provider item binds the requested logical resource to the only safe
/// logical result reference that can be returned for it. Its grant was already
/// established by Foundation before the provider is called.
/// </summary>
public sealed record FileManagerOperationProviderItem(
    FileManagerAuthorizationGrant Grant,
    FileManagerLogicalResourceReference RequestedResource,
    FileManagerLogicalResourceReference AppliedResource);

/// <summary>
/// The provider receives only authorization grants, canonical logical
/// references, the operation intent, and (for create/rename) a canonical
/// segment. A target grant is present only for copy or move.
/// </summary>
public sealed record FileManagerOperationProviderRequest(
    FileManagerOperationKind Kind,
    IReadOnlyList<FileManagerOperationProviderItem> Items,
    FileManagerAuthorizationGrant? TargetFolderGrant,
    string? NewName);

public enum FileManagerOperationOutcome
{
    Success = 1,
    Conflict = 2,
    Rejected = 3,
    Forbidden = 4,
    InvalidRequest = 5,
    Failed = 6,
    Partial = 7
}

/// <summary>
/// Bounded failure information safe to return to a caller. Provider exception
/// text, physical locations, storage IDs, and host terminology are excluded.
/// </summary>
public enum FileManagerOperationFailureCode
{
    None = 0,
    Conflict = 1,
    Rejected = 2,
    Unavailable = 3,
    Failed = 4,
    InvalidProviderResult = 5,
    Cycle = 6
}

public enum FileManagerOperationItemState
{
    Completed = 1,
    Failed = 2
}

/// <summary>
/// A truthful per-item terminal outcome. Both resource references must match
/// the corresponding authorized provider item; callers never receive a
/// provider-discovered path or unrequested resource.
/// </summary>
public sealed record FileManagerOperationItemResult(
    FileManagerLogicalResourceReference RequestedResource,
    FileManagerLogicalResourceReference AppliedResource,
    FileManagerOperationItemState State,
    FileManagerOperationFailureCode FailureCode = FileManagerOperationFailureCode.None);

/// <summary>
/// A provider's terminal synchronous result. An existing operation identifier
/// is only a nullable status-on-return reference; it does not create status,
/// queue work, publish a signal, or grant access to status. Any later read is
/// owner-reauthorized through the existing live-operation status access path.
/// </summary>
public sealed record FileManagerOperationProviderResult(
    FileManagerOperationOutcome Outcome,
    FileManagerOperationFailureCode FailureCode,
    IReadOnlyList<FileManagerOperationItemResult> Items,
    Guid? ExistingOperationId = null);

public sealed record FileManagerOperationResult(
    FileManagerOperationOutcome Outcome,
    FileManagerOperationFailureCode FailureCode,
    IReadOnlyList<FileManagerOperationItemResult> Items,
    FileManagerAuthorizationResult? Authorization = null,
    Guid? ExistingOperationId = null)
{
    public static FileManagerOperationResult Invalid(FileManagerOperationFailureCode failureCode = FileManagerOperationFailureCode.Rejected) =>
        new(FileManagerOperationOutcome.InvalidRequest, failureCode, []);

    public static FileManagerOperationResult Forbidden(FileManagerAuthorizationResult authorization) =>
        new(FileManagerOperationOutcome.Forbidden, FileManagerOperationFailureCode.Rejected, [], authorization);

    public static FileManagerOperationResult FailedForInvalidProviderResult() =>
        new(FileManagerOperationOutcome.Failed, FileManagerOperationFailureCode.InvalidProviderResult, []);
}

/// <summary>
/// Authorization-first synchronous operation gateway. It finishes all
/// normalization and grant preflight before its single provider call, and it
/// returns only a validated terminal provider result. It has no queue, worker,
/// status publisher, live hub, or operation-store dependency.
/// </summary>
public sealed class FileManagerOperationService(
    FileManagerAuthorizationGate authorizationGate,
    IFileManagerManifestRegistry registry)
{
    private readonly FileManagerAuthorizationGate _authorizationGate = authorizationGate ?? throw new ArgumentNullException(nameof(authorizationGate));
    private readonly IFileManagerManifestRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));

    public async Task<FileManagerOperationResult> ExecuteAsync(
        FileManagerOperationRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (!TryNormalizeRequest(request, out var normalized) || normalized is null)
        {
            return FileManagerOperationResult.Invalid();
        }

        var sourceGrants = new List<FileManagerAuthorizationGrant>(normalized.Sources.Count);
        foreach (var source in normalized.Sources)
        {
            var authorization = await _authorizationGate.AuthorizeAsync(
                new FileManagerAuthorizationRequest(normalized.Subject, ToRequest(source), ToOperation(normalized.Kind)),
                cancellationToken);
            if (!authorization.IsAllowed || authorization.Grant is null)
            {
                return FileManagerOperationResult.Forbidden(authorization);
            }

            sourceGrants.Add(authorization.Grant);
        }

        FileManagerAuthorizationGrant? targetGrant = null;
        if (normalized.TargetFolder is not null)
        {
            var authorization = await _authorizationGate.AuthorizeAsync(
                new FileManagerAuthorizationRequest(normalized.Subject, ToRequest(normalized.TargetFolder), ToOperation(normalized.Kind)),
                cancellationToken);
            if (!authorization.IsAllowed || authorization.Grant is null)
            {
                return FileManagerOperationResult.Forbidden(authorization);
            }

            targetGrant = authorization.Grant;
        }

        return await ExecuteAuthorizedAsync(new FileManagerAuthorizedOperationRequest(
            normalized.Subject,
            normalized.Kind,
            sourceGrants,
            targetGrant,
            normalized.NewName), cancellationToken);
    }

    /// <summary>Executes the existing provider seam from freshly established
    /// Foundation grants. It performs the same shape, containment and provider
    /// result validation as the ordinary root path.</summary>
    public async Task<FileManagerOperationResult> ExecuteAuthorizedAsync(
        FileManagerAuthorizedOperationRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.SourceGrants is null)
        {
            return FileManagerOperationResult.Invalid();
        }

        var raw = new FileManagerOperationRequest(
            request.Subject,
            request.Kind,
            request.SourceGrants.Select(grant => new FileManagerLogicalResourceRequest(grant.Resource.RootKey, grant.Resource.Segments)).ToArray(),
            request.TargetFolderGrant is null ? null : new FileManagerLogicalResourceRequest(request.TargetFolderGrant.Resource.RootKey, request.TargetFolderGrant.Resource.Segments),
            request.NewName);
        if (!TryNormalizeRequest(raw, out var normalized) || normalized is null ||
            !MatchAuthorizedGrants(request, normalized))
        {
            return FileManagerOperationResult.Invalid();
        }

        if (IsSameOrDescendantTarget(normalized))
        {
            return FileManagerOperationResult.Invalid(FileManagerOperationFailureCode.Cycle);
        }

        var providerRequest = CreateProviderRequest(normalized, request.SourceGrants, request.TargetFolderGrant);
        try
        {
            var providerResult = await _registry.Operations.ExecuteAsync(providerRequest, cancellationToken);
            return TryMapProviderResult(providerRequest, providerResult, out var result)
                ? result
                : FileManagerOperationResult.FailedForInvalidProviderResult();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new FileManagerOperationResult(
                FileManagerOperationOutcome.Failed,
                FileManagerOperationFailureCode.Failed,
                []);
        }
    }

    private static bool MatchAuthorizedGrants(
        FileManagerAuthorizedOperationRequest request,
        NormalizedOperationRequest normalized)
    {
        var operation = ToOperation(normalized.Kind);
        if (request.SourceGrants.Count != normalized.Sources.Count ||
            request.SourceGrants.Any(grant => grant is null || grant.Subject is null ||
                !string.Equals(grant.Subject.Key, request.Subject.Key, StringComparison.Ordinal) ||
                grant.Operation != operation) ||
            request.TargetFolderGrant is not null &&
            (request.TargetFolderGrant.Subject is null ||
             !string.Equals(request.TargetFolderGrant.Subject.Key, request.Subject.Key, StringComparison.Ordinal) ||
             request.TargetFolderGrant.Operation != operation))
        {
            return false;
        }

        return request.SourceGrants.Select(grant => grant.Resource)
                   .SequenceEqual(normalized.Sources, LogicalResourceReferenceComparer.Instance) &&
               (normalized.TargetFolder is null || request.TargetFolderGrant is not null &&
                LogicalResourceReferenceComparer.Instance.Equals(request.TargetFolderGrant.Resource, normalized.TargetFolder));
    }

    private static bool TryNormalizeRequest(
        FileManagerOperationRequest? request,
        out NormalizedOperationRequest? normalized)
    {
        normalized = null;
        if (request is null || request.Subject is null || !FileManagerIdentifier.IsValid(request.Subject.Key) ||
            !Enum.IsDefined(request.Kind) || request.Sources is null)
        {
            return false;
        }

        var sources = new List<FileManagerLogicalResourceReference>(request.Sources.Count);
        foreach (var source in request.Sources)
        {
            if (!FileManagerLogicalResourceReference.TryNormalize(source, out var normalizedSource) || normalizedSource is null ||
                normalizedSource.Segments.Count == 0)
            {
                return false;
            }

            sources.Add(normalizedSource);
        }

        if (sources.Distinct(LogicalResourceReferenceComparer.Instance).Count() != sources.Count ||
            !TryNormalizeTarget(request.TargetFolder, out var target))
        {
            return false;
        }

        if (request.NewName is not null && !FileManagerLogicalSegment.IsValid(request.NewName))
        {
            return false;
        }

        var hasNewName = request.NewName is not null;
        var isValidShape = request.Kind switch
        {
            FileManagerOperationKind.CreateFolder => sources.Count == 0 && target is not null && hasNewName,
            FileManagerOperationKind.Rename => sources.Count == 1 && target is null && hasNewName,
            FileManagerOperationKind.Copy or FileManagerOperationKind.Move => sources.Count > 0 && target is not null && !hasNewName,
            FileManagerOperationKind.Delete => sources.Count > 0 && target is null && !hasNewName,
            _ => false
        };
        if (!isValidShape)
        {
            return false;
        }

        normalized = new NormalizedOperationRequest(request.Subject, request.Kind, sources, target, request.NewName);
        return true;
    }

    private static bool TryNormalizeTarget(
        FileManagerLogicalResourceRequest? request,
        out FileManagerLogicalResourceReference? target)
    {
        target = null;
        return request is null || FileManagerLogicalResourceReference.TryNormalize(request, out target);
    }

    private static bool IsSameOrDescendantTarget(NormalizedOperationRequest request)
    {
        if (request.Kind is not (FileManagerOperationKind.Copy or FileManagerOperationKind.Move) || request.TargetFolder is null)
        {
            return false;
        }

        return request.Sources.Any(source =>
            string.Equals(source.RootKey, request.TargetFolder.RootKey, StringComparison.Ordinal) &&
            request.TargetFolder.Segments.Count >= source.Segments.Count &&
            request.TargetFolder.Segments.Take(source.Segments.Count).SequenceEqual(source.Segments, StringComparer.Ordinal));
    }

    private static FileManagerOperationProviderRequest CreateProviderRequest(
        NormalizedOperationRequest request,
        IReadOnlyList<FileManagerAuthorizationGrant> sourceGrants,
        FileManagerAuthorizationGrant? targetGrant)
    {
        var items = request.Kind switch
        {
            FileManagerOperationKind.CreateFolder =>
            [new FileManagerOperationProviderItem(
                targetGrant!,
                request.TargetFolder!,
                Append(request.TargetFolder!, request.NewName!))],
            FileManagerOperationKind.Rename =>
            [new FileManagerOperationProviderItem(
                sourceGrants[0],
                request.Sources[0],
                Append(request.Sources[0].Parent(), request.NewName!))],
            FileManagerOperationKind.Copy or FileManagerOperationKind.Move => sourceGrants
                .Select((grant, index) => new FileManagerOperationProviderItem(
                    grant,
                    request.Sources[index],
                    Append(request.TargetFolder!, request.Sources[index].Segments[^1])))
                .ToArray(),
            FileManagerOperationKind.Delete => sourceGrants
                .Select((grant, index) => new FileManagerOperationProviderItem(grant, request.Sources[index], request.Sources[index]))
                .ToArray(),
            _ => throw new InvalidOperationException("The normalized File Manager operation kind is invalid.")
        };

        return new FileManagerOperationProviderRequest(
            request.Kind,
            items,
            request.Kind is FileManagerOperationKind.Copy or FileManagerOperationKind.Move ? targetGrant : null,
            request.NewName);
    }

    private static bool TryMapProviderResult(
        FileManagerOperationProviderRequest request,
        FileManagerOperationProviderResult? providerResult,
        out FileManagerOperationResult result)
    {
        result = FileManagerOperationResult.FailedForInvalidProviderResult();
        if (providerResult is null || !Enum.IsDefined(providerResult.Outcome) || !Enum.IsDefined(providerResult.FailureCode) ||
            providerResult.Items is null || providerResult.ExistingOperationId == Guid.Empty ||
            !AreSafeItemResults(request.Items, providerResult.Items))
        {
            return false;
        }

        var completed = providerResult.Items.Count(item => item.State == FileManagerOperationItemState.Completed);
        var failed = providerResult.Items.Count(item => item.State == FileManagerOperationItemState.Failed);
        var hasOnlyValidStates = completed + failed == providerResult.Items.Count;
        var allRequestedItemsReported = providerResult.Items.Count == request.Items.Count;
        var isTruthful = providerResult.Outcome switch
        {
            FileManagerOperationOutcome.Success =>
                providerResult.FailureCode == FileManagerOperationFailureCode.None && allRequestedItemsReported && completed == request.Items.Count,
            FileManagerOperationOutcome.Conflict =>
                providerResult.FailureCode == FileManagerOperationFailureCode.Conflict && completed == 0,
            FileManagerOperationOutcome.Rejected =>
                providerResult.FailureCode is FileManagerOperationFailureCode.Rejected or FileManagerOperationFailureCode.Unavailable && completed == 0,
            FileManagerOperationOutcome.Failed =>
                providerResult.FailureCode is FileManagerOperationFailureCode.Failed or FileManagerOperationFailureCode.Unavailable && completed == 0,
            FileManagerOperationOutcome.Partial =>
                providerResult.FailureCode == FileManagerOperationFailureCode.Failed && allRequestedItemsReported && completed > 0 && failed > 0,
            _ => false
        };
        if (!hasOnlyValidStates || !isTruthful)
        {
            return false;
        }

        result = new FileManagerOperationResult(
            providerResult.Outcome,
            providerResult.FailureCode,
            providerResult.Items,
            ExistingOperationId: providerResult.ExistingOperationId);
        return true;
    }

    private static bool AreSafeItemResults(
        IReadOnlyList<FileManagerOperationProviderItem> requested,
        IReadOnlyList<FileManagerOperationItemResult> returned)
    {
        if (returned.Any(item => item is null || !Enum.IsDefined(item.State) || !Enum.IsDefined(item.FailureCode) ||
                                 item.State == FileManagerOperationItemState.Completed && item.FailureCode != FileManagerOperationFailureCode.None ||
                                 item.State == FileManagerOperationItemState.Failed && item.FailureCode == FileManagerOperationFailureCode.None))
        {
            return false;
        }

        var expected = requested.Select(item => new ItemIdentity(item.RequestedResource, item.AppliedResource)).ToHashSet(ItemIdentityComparer.Instance);
        var actual = returned.Select(item => new ItemIdentity(item.RequestedResource, item.AppliedResource)).ToArray();
        return actual.Distinct(ItemIdentityComparer.Instance).Count() == actual.Length && actual.All(expected.Contains);
    }

    private static FileManagerOperation ToOperation(FileManagerOperationKind kind) => kind switch
    {
        FileManagerOperationKind.CreateFolder => FileManagerOperation.CreateFolder,
        FileManagerOperationKind.Rename => FileManagerOperation.Rename,
        FileManagerOperationKind.Copy => FileManagerOperation.Copy,
        FileManagerOperationKind.Move => FileManagerOperation.Move,
        FileManagerOperationKind.Delete => FileManagerOperation.Delete,
        _ => throw new InvalidOperationException("The normalized File Manager operation kind is invalid.")
    };

    private static FileManagerLogicalResourceRequest ToRequest(FileManagerLogicalResourceReference resource) =>
        new(resource.RootKey, resource.Segments);

    private static FileManagerLogicalResourceReference Append(FileManagerLogicalResourceReference parent, string segment) =>
        new(parent.RootKey, parent.Segments.Append(segment).ToArray());

    private sealed record NormalizedOperationRequest(
        FileManagerSubject Subject,
        FileManagerOperationKind Kind,
        IReadOnlyList<FileManagerLogicalResourceReference> Sources,
        FileManagerLogicalResourceReference? TargetFolder,
        string? NewName);

    private sealed record ItemIdentity(
        FileManagerLogicalResourceReference Requested,
        FileManagerLogicalResourceReference Applied);

    private sealed class LogicalResourceReferenceComparer : IEqualityComparer<FileManagerLogicalResourceReference>
    {
        public static readonly LogicalResourceReferenceComparer Instance = new();

        public bool Equals(FileManagerLogicalResourceReference? first, FileManagerLogicalResourceReference? second) =>
            first is not null && second is not null &&
            string.Equals(first.RootKey, second.RootKey, StringComparison.Ordinal) &&
            first.Segments.SequenceEqual(second.Segments, StringComparer.Ordinal);

        public int GetHashCode(FileManagerLogicalResourceReference value)
        {
            var hash = new HashCode();
            hash.Add(value.RootKey, StringComparer.Ordinal);
            foreach (var segment in value.Segments)
            {
                hash.Add(segment, StringComparer.Ordinal);
            }

            return hash.ToHashCode();
        }
    }

    private sealed class ItemIdentityComparer : IEqualityComparer<ItemIdentity>
    {
        public static readonly ItemIdentityComparer Instance = new();

        public bool Equals(ItemIdentity? first, ItemIdentity? second) =>
            first is not null && second is not null &&
            LogicalResourceReferenceComparer.Instance.Equals(first.Requested, second.Requested) &&
            LogicalResourceReferenceComparer.Instance.Equals(first.Applied, second.Applied);

        public int GetHashCode(ItemIdentity value) =>
            HashCode.Combine(
                LogicalResourceReferenceComparer.Instance.GetHashCode(value.Requested),
                LogicalResourceReferenceComparer.Instance.GetHashCode(value.Applied));
    }
}
