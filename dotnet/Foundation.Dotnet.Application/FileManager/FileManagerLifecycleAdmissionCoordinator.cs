namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Performs the default-deny Foundation admission required before a host may
/// resolve a browser opaque lifecycle identifier. The selected opaque value is
/// only a short-lived, subject-bound presentation association; it never grants
/// authority and every later lifecycle step reauthorizes the exact resource.
/// </summary>
public sealed class FileManagerLifecycleAdmissionCoordinator(
    FileManagerAuthorizationGate authorization,
    IFileManagerOpaqueShareSelectionRegistry selections)
{
    private readonly FileManagerAuthorizationGate _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
    private readonly IFileManagerOpaqueShareSelectionRegistry _selections = selections ?? throw new ArgumentNullException(nameof(selections));

    public async Task<FileManagerLifecycleAdmission?> TryAdmitAsync(
        FileManagerSubject? subject,
        string? opaqueResourceId,
        FileManagerLifecycleAssociationPurpose purpose,
        CancellationToken cancellationToken = default)
    {
        if (subject is null || !FileManagerIdentifier.IsValid(subject.Key) ||
            !IsSafeOpaqueResourceId(opaqueResourceId) || !Enum.IsDefined(purpose) ||
            !_selections.TryResolveSelection(subject, opaqueResourceId!, out var selection) ||
            selection is null || selection.Kind != FileManagerBrowseItemKind.File)
        {
            return null;
        }

        var authorization = await _authorization.AuthorizeAsync(new FileManagerAuthorizationRequest(
            subject,
            new FileManagerLogicalResourceRequest(selection.Resource.RootKey, selection.Resource.Segments),
            ToOperation(purpose)), cancellationToken);
        if (!authorization.IsAllowed || authorization.Grant is null ||
            authorization.Grant.EffectiveRoot.Kind == FileManagerRootKind.Shared ||
            !SameResource(authorization.Grant.Resource, selection.Resource))
        {
            return null;
        }

        return new FileManagerLifecycleAdmission(authorization.Grant.Resource);
    }

    private static FileManagerOperation ToOperation(FileManagerLifecycleAssociationPurpose purpose) => purpose switch
    {
        FileManagerLifecycleAssociationPurpose.Recycle => FileManagerOperation.Delete,
        FileManagerLifecycleAssociationPurpose.Undo or FileManagerLifecycleAssociationPurpose.Activity => FileManagerOperation.Restore,
        _ => throw new InvalidOperationException("The File Manager lifecycle purpose is invalid.")
    };

    private static bool SameResource(FileManagerLogicalResourceReference first, FileManagerLogicalResourceReference second) =>
        string.Equals(first.RootKey, second.RootKey, StringComparison.Ordinal) &&
        first.Segments.SequenceEqual(second.Segments, StringComparer.Ordinal);

    private static bool IsSafeOpaqueResourceId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 256 && value.All(static character => !char.IsControl(character));
}

/// <summary>
/// Internal Foundation proof that an already-presented opaque selection passed
/// current lifecycle admission. It is never sent to a browser and does not
/// replace the exact lifecycle grants established after host resolution.
/// </summary>
public sealed record FileManagerLifecycleAdmission(FileManagerLogicalResourceReference Resource);
