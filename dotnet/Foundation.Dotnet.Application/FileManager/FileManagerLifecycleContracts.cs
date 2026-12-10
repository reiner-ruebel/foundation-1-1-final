using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// The two reversible lifecycle intents that File Manager can compose today.
/// They deliberately do not imply a retention period, a worker, or removal.
/// </summary>
public enum FileManagerLifecycleIntent
{
    Recycle = 1,
    Undo = 2
}

public sealed record FileManagerLifecycleRequest(
    FileManagerSubject Subject,
    FileManagerLogicalResourceRequest Resource,
    FileManagerLifecycleIntent Intent);

public enum FileManagerLifecycleOutcome
{
    Success = 1,
    Forbidden = 2,
    Rejected = 3,
    Conflict = 4,
    Failed = 5
}

/// <summary>
/// A safe terminal result. It intentionally contains no host association,
/// artifact identifier, path, storage, recipient, or provider information.
/// </summary>
public sealed record FileManagerLifecycleResult(
    FileManagerLifecycleOutcome Outcome,
    FileManagerLifecycleEventPolicyResult? EventPolicy = null);

/// <summary>
/// The post-terminal File Manager event-policy outcome. These values express
/// only that no delivery is composed; they contain no recipient, delivery,
/// template, sender, worker, or persistence details.
/// </summary>
public enum FileManagerLifecycleEventPolicyOutcome
{
    NoRecipients = 1,
    NoDelivery = 2
}

public sealed record FileManagerLifecycleEventPolicyResult(
    FileManagerLifecycleEventPolicyOutcome Outcome);

/// <summary>
/// Evaluates the selected root event profile only after a terminally
/// successful File Manager lifecycle transition. It is deliberately not a
/// delivery contract.
/// </summary>
public interface IFileManagerLifecycleEventPolicyCoordinator
{
    Task<FileManagerLifecycleEventPolicyResult> EvaluateAsync(
        FileManagerAuthorizationGrant grant,
        FileManagerLifecycleIntent intent,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Opaque host evidence that one exact logical file is eligible to be
/// coordinated with one existing artifact. The artifact identifier is an
/// internal service value, never a browser request or response field.
/// </summary>
public sealed record FileManagerLifecycleAssociation(
    Guid ArtifactId,
    string AssociationKey,
    FileManagerSubject Subject);

public enum FileManagerLifecycleAssociationOutcome
{
    Eligible = 1,
    Unavailable = 2,
    Mismatched = 3,
    MultipleActiveAssociations = 4,
    SharedOrNotPresented = 5,
    ActiveReference = 6,
    Conflict = 7,
    Failed = 8
}

public enum FileManagerLifecycleAssociationPurpose
{
    Recycle = 1,
    Undo = 2,
    Activity = 3
}

public sealed record FileManagerLifecycleAssociationResult(
    FileManagerLifecycleAssociationOutcome Outcome,
    FileManagerLifecycleAssociation? Association = null);

public enum FileManagerLifecycleAssociationUpdateOutcome
{
    Succeeded = 1,
    Conflict = 2,
    Failed = 3
}

public sealed record FileManagerLifecycleAssociationUpdateResult(
    FileManagerLifecycleAssociationUpdateOutcome Outcome);

/// <summary>
/// Host-owned exact-association and logical-state seam. It is called only
/// with a current Foundation grant and may not turn an opaque association into
/// a second authorization mechanism.
/// </summary>
public interface IFileManagerLifecycleAssociationProvider
{
    Task<FileManagerLifecycleAssociationResult> ResolveAsync(
        FileManagerAuthorizationGrant grant,
        FileManagerLifecycleAssociationPurpose purpose,
        CancellationToken cancellationToken = default);

    Task<FileManagerLifecycleAssociationUpdateResult> TransitionAsync(
        FileManagerLifecycleAssociation association,
        FileManagerLifecycleIntent intent,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Coordinates one opaque lifecycle association while a host's logical state,
/// the artifact transition, and one compensation attempt are in flight. The
/// lease is local and bounded to active or waiting association keys; it is not
/// a distributed transaction, retry queue, or background repair mechanism.
/// </summary>
public interface IFileManagerLifecycleAssociationLeaseProvider
{
    ValueTask<IAsyncDisposable> AcquireAsync(
        string associationKey,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// An internal, async-flow-scoped proof that the generic coordinator has
/// already established a File Manager grant and exact association. Artifact
/// authorizers may use it to keep technical artifact routes isolated from
/// File Manager lifecycle composition.
/// </summary>
public sealed record FileManagerArtifactLifecycleAuthorization(
    FileManagerSubject Subject,
    Guid ArtifactId,
    string AssociationKey,
    ArtifactLifecycleAction? Action);

public interface IFileManagerArtifactLifecycleScope
{
    FileManagerArtifactLifecycleAuthorization? Current { get; }

    IDisposable Enter(FileManagerArtifactLifecycleAuthorization authorization);
}

public sealed class FileManagerArtifactLifecycleScope : IFileManagerArtifactLifecycleScope
{
    private readonly AsyncLocal<FileManagerArtifactLifecycleAuthorization?> _current = new();

    public FileManagerArtifactLifecycleAuthorization? Current => _current.Value;

    public IDisposable Enter(FileManagerArtifactLifecycleAuthorization authorization)
    {
        ArgumentNullException.ThrowIfNull(authorization);
        var prior = _current.Value;
        _current.Value = authorization;
        return new Scope(this, prior);
    }

    private sealed class Scope(
        FileManagerArtifactLifecycleScope owner,
        FileManagerArtifactLifecycleAuthorization? prior) : IDisposable
    {
        private FileManagerArtifactLifecycleScope? _owner = owner;

        public void Dispose()
        {
            if (_owner is not null)
            {
                _owner._current.Value = prior;
                _owner = null;
            }
        }
    }
}

public sealed record FileManagerLifecycleActivityRequest(
    FileManagerSubject Subject,
    FileManagerLogicalResourceRequest Resource,
    int Take = 25);

/// <summary>Actor-safe activity shape with no artifact or host details.</summary>
public sealed record FileManagerLifecycleActivityItem(
    FileManagerLifecycleIntent Intent,
    DateTime OccurredAtUtc);

public sealed record FileManagerLifecycleActivityResult(
    FileManagerLifecycleOutcome Outcome,
    IReadOnlyList<FileManagerLifecycleActivityItem> Items);
