namespace Foundation.Dotnet.Application.FileManager;

public enum FileManagerBrowseScope
{
    CurrentFolder = 1,
    CurrentFolderAndSubfolders = 2
}

public enum FileManagerBrowseSortField
{
    Name = 1,
    Uploaded = 2,
    Type = 3,
    Size = 4
}

public enum FileManagerBrowseSortDirection
{
    Ascending = 1,
    Descending = 2
}

public enum FileManagerBrowseItemKind
{
    Folder = 1,
    File = 2
}

public sealed record FileManagerUploadedDateRange(
    DateTimeOffset? FromInclusive,
    DateTimeOffset? ToExclusive)
{
    public static FileManagerUploadedDateRange ForUkCivilDates(DateOnly? from, DateOnly? to)
    {
        if (from is null || to is null || from > to)
        {
            throw new ArgumentException("Both uploaded-date boundaries are required and must be ordered.");
        }

        return new FileManagerUploadedDateRange(
            ToLondonBoundary(from.Value),
            ToLondonBoundary(to.Value.AddDays(1)));
    }

    public static FileManagerUploadedDateRange Last24Hours(DateTimeOffset now) =>
        new(now - TimeSpan.FromHours(24), now);

    private static DateTimeOffset ToLondonBoundary(DateOnly date)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var zone = GetLondonZone();
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    private static TimeZoneInfo GetLondonZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time");
        }
    }
}

public sealed record FileManagerBrowseRequest(
    FileManagerSubject Subject,
    FileManagerLogicalResourceRequest Folder,
    FileManagerBrowseScope Scope,
    string? Search,
    FileManagerBrowseSortField SortField,
    FileManagerBrowseSortDirection SortDirection,
    FileManagerUploadedDateRange? Uploaded,
    int Skip,
    int Take);

public sealed record FileManagerBrowseProviderRequest(
    FileManagerAuthorizationGrant FolderGrant,
    FileManagerBrowseScope Scope,
    string? Search,
    FileManagerBrowseSortField SortField,
    FileManagerBrowseSortDirection SortDirection,
    FileManagerUploadedDateRange? Uploaded,
    int Skip,
    int Take)
{
    /// <summary>
    /// Binds a total to the already authorized browse subject, effective root,
    /// folder, and filter context. Providers return this only when their count
    /// was established for this exact authorized result set.
    /// </summary>
    public FileManagerAuthorizedBrowseTotal EstablishAuthorizedTotal(int totalCount) =>
        new(
            new FileManagerBrowseTotalAuthorization(
                FolderGrant.Subject,
                FolderGrant.EffectiveRoot,
                FolderGrant.Resource,
                Scope,
                Search,
                SortField,
                SortDirection,
                Uploaded),
            totalCount);
}

/// <summary>
/// The subject and result-set context a provider must bind to a server-paged
/// total. Page offset and size are deliberately excluded: the count applies
/// across all pages for this one authorized result set.
/// </summary>
public sealed record FileManagerBrowseTotalAuthorization(
    FileManagerSubject Subject,
    FileManagerEffectiveRoot EffectiveRoot,
    FileManagerLogicalResourceReference Folder,
    FileManagerBrowseScope Scope,
    string? Search,
    FileManagerBrowseSortField SortField,
    FileManagerBrowseSortDirection SortDirection,
    FileManagerUploadedDateRange? Uploaded);

/// <summary>
/// A provider-supplied total that explicitly declares the authorized browse
/// context it counts. Foundation validates the binding before exposing it.
/// </summary>
public sealed record FileManagerAuthorizedBrowseTotal(
    FileManagerBrowseTotalAuthorization Authorization,
    int TotalCount);

/// <summary>
/// An authorized logical breadcrumb segment for a recursive result. The
/// resource reference, rather than a display string alone, lets Foundation
/// verify that this label is an authorized ancestor of the returned item.
/// </summary>
public sealed record FileManagerLogicalLocationSegment(
    FileManagerLogicalResourceRequest Resource,
    string Label);

public sealed record FileManagerBrowseItem(
    string ResourceId,
    FileManagerLogicalResourceRequest Resource,
    FileManagerBrowseItemKind Kind,
    string Name,
    string? TypeLabel,
    long? SizeBytes,
    DateTimeOffset? UploadedAt,
    IReadOnlyList<FileManagerLogicalLocationSegment>? LogicalLocation = null,
    int? ChildCount = null);

public sealed record FileManagerBrowsePage(
    IReadOnlyList<FileManagerBrowseItem> Items,
    FileManagerAuthorizedBrowseTotal? AuthorizedTotal = null);

public enum FileManagerBrowseOutcome
{
    Success = 1,
    Forbidden = 2,
    InvalidRequest = 3
}

public sealed record FileManagerBrowseResult(
    FileManagerBrowseOutcome Outcome,
    IReadOnlyList<FileManagerBrowseItem> Items,
    int? TotalCount,
    FileManagerAuthorizationResult? Authorization = null)
{
    public static FileManagerBrowseResult Forbidden(FileManagerAuthorizationResult authorization) =>
        new(FileManagerBrowseOutcome.Forbidden, [], null, authorization);

    public static FileManagerBrowseResult Invalid() => new(FileManagerBrowseOutcome.InvalidRequest, [], null);
}

/// <summary>
/// Supplies metadata only after the Foundation browse service has authorized the
/// requested logical folder. Implementations must never return a physical path.
/// </summary>
public interface IFileManagerBrowseProvider
{
    Task<FileManagerBrowsePage> BrowseAsync(
        FileManagerBrowseProviderRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The authorization-first browse path. It does not accept provider metadata
/// until the requested folder is granted, then rechecks every returned logical
/// resource before exposing it to a host.
/// </summary>
public sealed class FileManagerBrowseService(
    FileManagerAuthorizationGate authorizationGate,
    IFileManagerBrowseProvider provider)
{
    private readonly FileManagerAuthorizationGate _authorizationGate = authorizationGate ?? throw new ArgumentNullException(nameof(authorizationGate));
    private readonly IFileManagerBrowseProvider _provider = provider ?? throw new ArgumentNullException(nameof(provider));

    public async Task<FileManagerBrowseResult> BrowseAsync(
        FileManagerBrowseRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidRequest(request))
        {
            return FileManagerBrowseResult.Invalid();
        }

        var folderAuthorization = await _authorizationGate.AuthorizeAsync(
            new FileManagerAuthorizationRequest(request!.Subject, request.Folder, FileManagerOperation.BrowseMetadata),
            cancellationToken);
        if (!folderAuthorization.IsAllowed || folderAuthorization.Grant is null)
        {
            return FileManagerBrowseResult.Forbidden(folderAuthorization);
        }

        var page = await _provider.BrowseAsync(
            new FileManagerBrowseProviderRequest(
                folderAuthorization.Grant,
                request.Scope,
                request.Search?.Trim(),
                request.SortField,
                request.SortDirection,
                request.Uploaded,
                request.Skip,
                request.Take),
            cancellationToken);

        var allowed = new List<FileManagerBrowseItem>(page.Items.Count);
        var rejectedItem = false;
        foreach (var item in page.Items)
        {
            if (!IsInRequestedScope(item, folderAuthorization.Grant.Resource, request.Scope) ||
                !FileManagerIdentifier.IsValid(item.ResourceId) ||
                !IsSafeDisplayName(item.Name))
            {
                rejectedItem = true;
                continue;
            }

            var itemAuthorization = await _authorizationGate.AuthorizeAsync(
                new FileManagerAuthorizationRequest(request.Subject, item.Resource, FileManagerOperation.BrowseMetadata),
                cancellationToken);
            if (!itemAuthorization.IsAllowed)
            {
                rejectedItem = true;
                continue;
            }

            IReadOnlyList<FileManagerLogicalLocationSegment>? location = null;
            if (request.Scope == FileManagerBrowseScope.CurrentFolderAndSubfolders)
            {
                location = await GetAuthorizedLogicalLocationAsync(
                    request.Subject,
                    folderAuthorization.Grant.Resource,
                    item,
                    cancellationToken);
                if (location is null)
                {
                    rejectedItem = true;
                    continue;
                }
            }

            allowed.Add(item with
            {
                LogicalLocation = location
            });
        }

        var totalCount = !rejectedItem && IsAuthorizedTotalForRequest(page.AuthorizedTotal, request, folderAuthorization.Grant, allowed.Count)
            ? (int?)page.AuthorizedTotal!.TotalCount
            : null;
        return new FileManagerBrowseResult(FileManagerBrowseOutcome.Success, allowed, totalCount, folderAuthorization);
    }

    private static bool IsValidRequest(FileManagerBrowseRequest? request) =>
        request is not null && request.Subject is not null && request.Folder is not null &&
        Enum.IsDefined(request.Scope) && Enum.IsDefined(request.SortField) && Enum.IsDefined(request.SortDirection) &&
        request.Skip >= 0 && request.Take is > 0 and <= 100 &&
        request.Search is null or { Length: <= 256 } &&
        (request.Uploaded is null ||
         (request.Uploaded.FromInclusive is not null && request.Uploaded.ToExclusive is not null && request.Uploaded.FromInclusive < request.Uploaded.ToExclusive));

    private static bool IsInRequestedScope(
        FileManagerBrowseItem item,
        FileManagerLogicalResourceReference folder,
        FileManagerBrowseScope scope)
    {
        if (!FileManagerLogicalResourceReference.TryNormalize(item.Resource, out var resource) || resource is null ||
            !string.Equals(resource.RootKey, folder.RootKey, StringComparison.Ordinal) ||
            resource.Segments.Count <= folder.Segments.Count ||
            !resource.Segments.Take(folder.Segments.Count).SequenceEqual(folder.Segments, StringComparer.Ordinal))
        {
            return false;
        }

        return scope == FileManagerBrowseScope.CurrentFolderAndSubfolders ||
               resource.Segments.Count == folder.Segments.Count + 1;
    }

    private static bool IsSafeDisplayName(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 256 && value.All(character => !char.IsControl(character));

    private static bool IsAuthorizedTotalForRequest(
        FileManagerAuthorizedBrowseTotal? total,
        FileManagerBrowseRequest request,
        FileManagerAuthorizationGrant grant,
        int allowedItemCount)
    {
        var authorization = total?.Authorization;
        if (total is null || total.TotalCount < (long)request.Skip + allowedItemCount || allowedItemCount > request.Take || authorization is null ||
            authorization.Subject is null || authorization.EffectiveRoot is null || authorization.Folder is null)
        {
            return false;
        }

        return string.Equals(authorization.Subject.Key, request.Subject.Key, StringComparison.Ordinal) &&
               IsSameEffectiveRoot(authorization.EffectiveRoot, grant.EffectiveRoot) &&
               IsSameResource(authorization.Folder, grant.Resource) &&
               authorization.Scope == request.Scope &&
               string.Equals(authorization.Search, request.Search?.Trim(), StringComparison.Ordinal) &&
               authorization.SortField == request.SortField &&
               authorization.SortDirection == request.SortDirection &&
               Equals(authorization.Uploaded, request.Uploaded);
    }

    private static bool IsSameEffectiveRoot(FileManagerEffectiveRoot first, FileManagerEffectiveRoot second) =>
        string.Equals(first.DescriptorKey, second.DescriptorKey, StringComparison.Ordinal) &&
        string.Equals(first.RootKey, second.RootKey, StringComparison.Ordinal) &&
        first.Kind == second.Kind;

    private static bool IsSameResource(FileManagerLogicalResourceReference first, FileManagerLogicalResourceReference second) =>
        string.Equals(first.RootKey, second.RootKey, StringComparison.Ordinal) &&
        first.Segments.SequenceEqual(second.Segments, StringComparer.Ordinal);

    private async Task<IReadOnlyList<FileManagerLogicalLocationSegment>?> GetAuthorizedLogicalLocationAsync(
        FileManagerSubject subject,
        FileManagerLogicalResourceReference effectiveRoot,
        FileManagerBrowseItem item,
        CancellationToken cancellationToken)
    {
        if (item.LogicalLocation is null ||
            !FileManagerLogicalResourceReference.TryNormalize(item.Resource, out var resource) || resource is null ||
            !string.Equals(resource.RootKey, effectiveRoot.RootKey, StringComparison.Ordinal) ||
            item.LogicalLocation.Count != Math.Max(0, resource.Segments.Count - 1))
        {
            return null;
        }

        var authorized = new List<FileManagerLogicalLocationSegment>(item.LogicalLocation.Count);
        for (var index = 0; index < item.LogicalLocation.Count; index++)
        {
            var supplied = item.LogicalLocation[index];
            if (supplied is null || !FileManagerLogicalSegment.IsValid(supplied.Label) ||
                !FileManagerLogicalResourceReference.TryNormalize(supplied.Resource, out var locationResource) || locationResource is null ||
                !string.Equals(locationResource.RootKey, effectiveRoot.RootKey, StringComparison.Ordinal) ||
                locationResource.Segments.Count != index + 1 ||
                !locationResource.Segments.SequenceEqual(resource.Segments.Take(index + 1), StringComparer.Ordinal))
            {
                return null;
            }

            var authorization = await _authorizationGate.AuthorizeAsync(
                new FileManagerAuthorizationRequest(subject, supplied.Resource, FileManagerOperation.BrowseMetadata),
                cancellationToken);
            if (!authorization.IsAllowed)
            {
                return null;
            }

            authorized.Add(new FileManagerLogicalLocationSegment(
                new FileManagerLogicalResourceRequest(locationResource.RootKey, locationResource.Segments),
                supplied.Label));
        }

        return authorized;
    }
}
