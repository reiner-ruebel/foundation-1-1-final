namespace Foundation.Dotnet.Application.FileManager;

/// <summary>
/// Authorization-first coordinator for internal, consent-based grants.  Every
/// new transition/access evaluates current state and the UTC clock; callers
/// must not cache a prior allow.  It deliberately does not attempt to cancel
/// a stream or synchronous operation that has already been opened.
/// </summary>
public sealed class FileManagerShareCoordinator(
    FileManagerAuthorizationGate authorization,
    IFileManagerManifestRegistry registry,
    IFileManagerShareStore store,
    IFileManagerOpaqueShareSelectionRegistry opaqueSelections,
    TimeProvider? clock = null,
    IFileManagerPendingShareNotificationPublisher? pendingShareNotifications = null,
    IFileManagerAcceptedShareNotificationPublisher? acceptedShareNotifications = null)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);
    private readonly FileManagerAuthorizationGate _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
    private readonly IFileManagerManifestRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    private readonly IFileManagerShareStore _store = store ?? throw new ArgumentNullException(nameof(store));
    private readonly IFileManagerOpaqueShareSelectionRegistry _opaqueSelections = opaqueSelections ?? throw new ArgumentNullException(nameof(opaqueSelections));
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly IFileManagerPendingShareNotificationPublisher? _pendingShareNotifications = pendingShareNotifications;
    private readonly IFileManagerAcceptedShareNotificationPublisher? _acceptedShareNotifications = acceptedShareNotifications;

    /// <summary>
    /// Performs the Foundation-owned, source-free admission decision before an
    /// opaque selection is considered. Exact source authorization happens in
    /// <see cref="TryAdmitOpaqueSourceAsync"/> before a host resolver,
    /// classifier, recipient resolver, or durable store can be reached.
    /// </summary>
    public async Task<bool> CanCreateFromOpaqueSourceAsync(
        FileManagerSubject? subject,
        CancellationToken cancellationToken = default)
    {
        if (subject is null || !FileManagerIdentifier.IsValid(subject.Key)) return false;
        var roots = await _registry.EffectiveRoots.GetEffectiveRootsAsync(subject, cancellationToken);
        foreach (var root in roots)
        {
            if (root is null || root.Kind == FileManagerRootKind.Shared || !FileManagerIdentifier.IsValid(root.RootKey))
            {
                continue;
            }

            var authorization = await _authorization.AuthorizeAsync(
                new FileManagerAuthorizationRequest(subject, new FileManagerLogicalResourceRequest(root.RootKey, []), FileManagerOperation.Share),
                cancellationToken);
            if (authorization.IsAllowed)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Reauthorizes one opaque selection against the exact logical source that
    /// was already presented to this subject. The selection association cannot
    /// grant access or disclose metadata; it only lets Foundation reject an
    /// exact denied/shared source before any host source provider is invoked.
    /// </summary>
    public async Task<FileManagerShareSourceAdmission?> TryAdmitOpaqueSourceAsync(
        FileManagerSubject? subject,
        string? opaqueSourceId,
        CancellationToken cancellationToken = default)
    {
        if (subject is null || !FileManagerIdentifier.IsValid(subject.Key) || !IsSafeOpaqueSourceId(opaqueSourceId) ||
            !await CanCreateFromOpaqueSourceAsync(subject, cancellationToken) ||
            !_opaqueSelections.TryResolve(subject, opaqueSourceId!, out var source) || source is null)
        {
            return null;
        }

        var exact = await _authorization.AuthorizeAsync(
            new FileManagerAuthorizationRequest(subject, new FileManagerLogicalResourceRequest(source.RootKey, source.Segments), FileManagerOperation.Share),
            cancellationToken);
        if (!exact.IsAllowed || exact.Grant is null || exact.Grant.EffectiveRoot.Kind == FileManagerRootKind.Shared)
        {
            return null;
        }

        return new FileManagerShareSourceAdmission(exact.Grant.Resource);
    }

    public async Task<bool> CanCreateFromOpaqueSourceAsync(
        FileManagerSubject? subject,
        string? opaqueSourceId,
        CancellationToken cancellationToken = default) =>
        await TryAdmitOpaqueSourceAsync(subject, opaqueSourceId, cancellationToken) is not null;

    public async Task<FileManagerShareSubmissionResult> CreateAsync(FileManagerShareCreateRequest? request, CancellationToken cancellationToken = default)
    {
        if (!IsCreateRequestValid(request)) return FileManagerShareSubmissionResult.Rejected();

        var shareGrant = await _authorization.AuthorizeAsync(new FileManagerAuthorizationRequest(
            request!.Grantor, request.Source, FileManagerOperation.Share), cancellationToken);
        if (!shareGrant.IsAllowed || shareGrant.Grant is null) return FileManagerShareSubmissionResult.Forbidden();
        if (shareGrant.Grant.EffectiveRoot.Kind == FileManagerRootKind.Shared) return FileManagerShareSubmissionResult.Forbidden();

        var source = await _registry.ShareSources.GetSourceAsync(shareGrant.Grant, cancellationToken);
        if (source is null || !Enum.IsDefined(source.Kind)) return FileManagerShareSubmissionResult.Rejected();

        // Resolve exactly once, after creator/source authorization.  A null,
        // self, or malformed host answer remains an open non-deliverable grant
        // so the externally observable submission shape does not reveal it.
        var submittedReference = request.SubmittedRecipientReference.Trim();
        var resolved = await _registry.InternalShareSubjects.ResolveExactAsync(
            new FileManagerInternalShareSubjectLookup(request.Grantor, submittedReference), cancellationToken);
        var recipient = resolved?.SubjectKey is { } resolvedSubject && IsValidRecipient(resolvedSubject, request.Grantor.Key)
            ? resolvedSubject
            : null;
        var now = _clock.GetUtcNow();
        var grant = new FileManagerShareGrant(
            Guid.NewGuid(), shareGrant.Grant.Resource, source.Kind, request.Grantor.Key, recipient,
            submittedReference, request.Mode, FileManagerShareState.Open,
            now, now.Add(Lifetime), false, now);
        await _store.AddAsync(grant,
        [
            Event(grant.Id, FileManagerShareEventCode.Requested, now, request.Grantor.Key),
            Event(grant.Id, FileManagerShareEventCode.ResolutionAttempted, now, request.Grantor.Key)
        ], cancellationToken);
        await PublishPendingShareNotificationAsync(grant, cancellationToken);
        return FileManagerShareSubmissionResult.Submitted();
    }

    /// <summary>
    /// Resolves a host opaque source only from inside the Foundation share
    /// boundary. A source-free Foundation Share decision runs first; the exact
    /// logical source is then authorized again by <see cref="CreateAsync"/>
    /// before classification, recipient resolution or storage can occur.
    /// </summary>
    public async Task<FileManagerShareSubmissionResult> CreateFromOpaqueSourceAsync(
        FileManagerOpaqueShareCreateRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || request.Grantor is null || !FileManagerIdentifier.IsValid(request.Grantor.Key) ||
            !IsSafeOpaqueSourceId(request.OpaqueSourceId) || !IsSafeSubmittedReference(request.SubmittedRecipientReference) ||
            !Enum.IsDefined(request.Mode))
        {
            return FileManagerShareSubmissionResult.Rejected();
        }

        var admission = await TryAdmitOpaqueSourceAsync(request.Grantor, request.OpaqueSourceId, cancellationToken);
        if (admission is null)
        {
            return FileManagerShareSubmissionResult.Forbidden();
        }

        var source = await _registry.OpaqueShareSources.ResolveAsync(
            new FileManagerOpaqueShareSourceLookup(request.Grantor, request.OpaqueSourceId), cancellationToken);
        if (source is null)
        {
            return FileManagerShareSubmissionResult.Rejected();
        }

        if (!FileManagerLogicalResourceReference.TryNormalize(source, out var normalizedSource) ||
            !IsSame(admission.Source, normalizedSource!))
        {
            return FileManagerShareSubmissionResult.Rejected();
        }

        return await CreateAsync(new FileManagerShareCreateRequest(
            request.Grantor,
            source,
            request.SubmittedRecipientReference,
            request.Mode), cancellationToken);
    }

    public Task<IReadOnlyList<FileManagerShareCreatorPresentation>> ListForCreatorAsync(
        FileManagerSubject subject, FileManagerLogicalResourceReference source, CancellationToken cancellationToken = default) =>
        ListCreatorCoreAsync(subject, source, cancellationToken);

    /** Lists only the caller's own durable grants so the caller can manage
     * every current request, even when the Explorer selection changes. */
    public Task<IReadOnlyList<FileManagerShareCreatorPresentation>> ListForCreatorAsync(
        FileManagerSubject subject, CancellationToken cancellationToken = default) =>
        ListCreatorCoreAsync(subject, null, cancellationToken);

    private async Task<IReadOnlyList<FileManagerShareCreatorPresentation>> ListCreatorCoreAsync(FileManagerSubject subject, FileManagerLogicalResourceReference? source, CancellationToken cancellationToken)
    {
        if (!FileManagerIdentifier.IsValid(subject.Key)) return [];
        var grants = source is null
            ? await _store.ListForCreatorAsync(subject.Key, cancellationToken)
            : await _store.ListForCreatorAsync(subject.Key, source, cancellationToken);
        var now = _clock.GetUtcNow();
        var result = new List<FileManagerShareCreatorPresentation>(grants.Count);
        foreach (var grant in grants)
        {
            var current = await ExpireIfRequiredAsync(grant, now, cancellationToken);
            result.Add(new FileManagerShareCreatorPresentation(current.Id, current.SubmittedReference, current.SourceKind, current.Source, current.Mode, EffectiveState(current, now), current.ExpiresAtUtc, current.UpdatedAtUtc,
                current.ReceiptConsentGranted ? current.GranteeSubjectKey : null));
        }
        return result;
    }

    public async Task<IReadOnlyList<FileManagerShareRecipientPresentation>> ListForRecipientAsync(FileManagerSubject subject, CancellationToken cancellationToken = default)
    {
        if (!FileManagerIdentifier.IsValid(subject.Key)) return [];
        var grants = await _store.ListForRecipientAsync(subject.Key, cancellationToken);
        var now = _clock.GetUtcNow();
        var result = new List<FileManagerShareRecipientPresentation>(grants.Count);
        foreach (var grant in grants)
        {
            var current = await ExpireIfRequiredAsync(grant, now, cancellationToken);
            result.Add(new FileManagerShareRecipientPresentation(current.Id, current.SourceKind, current.Source, current.Mode, EffectiveState(current, now), current.ExpiresAtUtc, current.UpdatedAtUtc, current.GrantorSubjectKey));
        }
        return result;
    }

    /// <summary>
    /// Lists the caller's managed and incoming grants for presentation-history
    /// clearance without reconciling expiry into the durable grant/event log.
    /// Ordinary list/access paths retain their existing expiry reconciliation.
    /// </summary>
    public async Task<IReadOnlyList<FileManagerShareHistoryCandidate>> ListParticipantHistoryCandidatesAsync(
        FileManagerSubject subject,
        CancellationToken cancellationToken = default)
    {
        if (!FileManagerIdentifier.IsValid(subject.Key)) return [];
        var managed = await _store.ListForCreatorAsync(subject.Key, cancellationToken);
        var incoming = await _store.ListForRecipientAsync(subject.Key, cancellationToken);
        var now = _clock.GetUtcNow();
        return managed
            .Concat(incoming)
            .GroupBy(item => item.Id)
            .Select(group => group.OrderByDescending(item => item.UpdatedAtUtc).First())
            .Select(grant =>
            {
                var state = EffectiveState(grant, now);
                var changedAt = state == FileManagerShareState.Expired && grant.State != FileManagerShareState.Expired
                    ? grant.ExpiresAtUtc
                    : grant.UpdatedAtUtc;
                return new FileManagerShareHistoryCandidate(grant.Id, state, changedAt);
            })
            .ToArray();
    }

    public Task<FileManagerShareTransitionResult> AcceptAsync(FileManagerShareTransitionRequest request, CancellationToken cancellationToken = default) =>
        TransitionAsync(request, FileManagerShareState.Confirmed, FileManagerShareEventCode.Accepted, cancellationToken);
    public Task<FileManagerShareTransitionResult> DeclineAsync(FileManagerShareTransitionRequest request, CancellationToken cancellationToken = default) =>
        TransitionAsync(request, FileManagerShareState.Declined, FileManagerShareEventCode.Declined, cancellationToken);
    public Task<FileManagerShareTransitionResult> ParkAsync(FileManagerShareTransitionRequest request, CancellationToken cancellationToken = default) =>
        TransitionAsync(request, FileManagerShareState.Parked, FileManagerShareEventCode.Parked, cancellationToken);
    public Task<FileManagerShareTransitionResult> ReopenAsync(FileManagerShareTransitionRequest request, CancellationToken cancellationToken = default) =>
        TransitionAsync(request, FileManagerShareState.Confirmed, FileManagerShareEventCode.Reopened, cancellationToken);
    public Task<FileManagerShareTransitionResult> RevokeAsync(FileManagerShareTransitionRequest request, CancellationToken cancellationToken = default) =>
        TransitionAsync(request, FileManagerShareState.Revoked, FileManagerShareEventCode.Revoked, cancellationToken);

    public async Task<FileManagerShareAccessResult> AuthorizeAccessAsync(FileManagerShareAccessRequest? request, CancellationToken cancellationToken = default)
    {
        if (request is null || !FileManagerIdentifier.IsValid(request.Subject.Key) || request.GrantId == Guid.Empty ||
            request.RelativeSegments is null || request.RelativeSegments.Any(segment => !FileManagerLogicalSegment.IsValid(segment)) || !Enum.IsDefined(request.Operation))
            return new(false);

        var grant = await _store.FindAsync(request.GrantId, cancellationToken);
        if (grant is null || !SameSubject(grant.GranteeSubjectKey, request.Subject.Key)) return new(false);
        var now = _clock.GetUtcNow();
        grant = await ExpireIfRequiredAsync(grant, now, cancellationToken);
        var state = EffectiveState(grant, now);
        if (state != FileManagerShareState.Confirmed || !Allows(grant.Mode, request.Operation) ||
            grant.SourceKind == FileManagerShareSourceKind.File && request.RelativeSegments.Count != 0)
        {
            await RecordDeniedAsync(grant.Id, request.Subject.Key, now, cancellationToken);
            return new(false, State: state);
        }
        var source = new FileManagerLogicalResourceReference(grant.Source.RootKey, grant.Source.Segments.Concat(request.RelativeSegments).ToArray());
        return new(true, source, grant.SourceKind, state, grant.GrantorSubjectKey, grant.Mode);
    }

    public async Task<IReadOnlyList<FileManagerShareOperatorEventPresentation>> ListEventsAsync(FileManagerSubject subject, IFileManagerShareOperatorAuthorizer operatorAuthorizer, CancellationToken cancellationToken = default)
    {
        if (operatorAuthorizer is null || !await operatorAuthorizer.CanReadEventsAsync(subject, cancellationToken)) return [];
        return (await _store.ListEventsAsync(200, cancellationToken))
            .Select(item => new FileManagerShareOperatorEventPresentation(item.GrantId, item.Code, item.OccurredAtUtc, item.ActorSubjectKey)).ToArray();
    }

    public async Task RecordContentUseAsync(FileManagerSubject subject, Guid grantId, CancellationToken cancellationToken = default)
    {
        var access = await AuthorizeAccessAsync(new FileManagerShareAccessRequest(subject, grantId, [], FileManagerOperation.ReadDownload), cancellationToken);
        if (access.IsAllowed)
        {
            var grant = await _store.FindAsync(grantId, cancellationToken);
            if (grant is not null) await _store.UpdateAsync(grant, [Event(grantId, FileManagerShareEventCode.SharedContentUsed, _clock.GetUtcNow(), subject.Key)], cancellationToken);
        }
    }

    private async Task<FileManagerShareTransitionResult> TransitionAsync(FileManagerShareTransitionRequest? request, FileManagerShareState target, FileManagerShareEventCode code, CancellationToken cancellationToken)
    {
        if (request is null || request.GrantId == Guid.Empty || !FileManagerIdentifier.IsValid(request.Subject.Key)) return new(false, null);
        var grant = await _store.FindAsync(request.GrantId, cancellationToken);
        if (grant is null) return new(false, null);
        var now = _clock.GetUtcNow();
        grant = await ExpireIfRequiredAsync(grant, now, cancellationToken);
        var isRecipient = SameSubject(grant.GranteeSubjectKey, request.Subject.Key);
        var isCreator = SameSubject(grant.GrantorSubjectKey, request.Subject.Key);
        var allowed = (target, code) switch
        {
            (FileManagerShareState.Confirmed, FileManagerShareEventCode.Reopened) => isCreator && grant.State == FileManagerShareState.Parked,
            (FileManagerShareState.Confirmed or FileManagerShareState.Declined, _) => isRecipient && grant.State == FileManagerShareState.Open,
            (FileManagerShareState.Parked, _) => isCreator && grant.State == FileManagerShareState.Confirmed,
            (FileManagerShareState.Revoked, _) => isCreator && grant.State is FileManagerShareState.Open or FileManagerShareState.Confirmed or FileManagerShareState.Parked,
            _ => false
        };
        if (!allowed || EffectiveState(grant, now) == FileManagerShareState.Expired) return new(false, EffectiveState(grant, now));
        var consent = grant.ReceiptConsentGranted;
        var events = new List<FileManagerShareEvent>();
        if (isRecipient && request.ReceiptConsent is bool receipt)
        {
            consent = receipt;
            events.Add(Event(grant.Id, FileManagerShareEventCode.ReceiptConsentRecorded, now, request.Subject.Key));
        }
        var updated = grant with { State = target, ReceiptConsentGranted = consent, UpdatedAtUtc = now };
        events.Insert(0, Event(grant.Id, code, now, request.Subject.Key));
        await _store.UpdateAsync(updated, events, cancellationToken);
        if (code == FileManagerShareEventCode.Accepted && consent)
        {
            await PublishAcceptedShareNotificationAsync(updated, cancellationToken);
        }
        return new(true, target);
    }

    private async Task<FileManagerShareGrant> ExpireIfRequiredAsync(FileManagerShareGrant grant, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (grant.State != FileManagerShareState.Expired && grant.ExpiresAtUtc <= now)
        {
            grant = grant with { State = FileManagerShareState.Expired, UpdatedAtUtc = now };
            await _store.UpdateAsync(grant, [Event(grant.Id, FileManagerShareEventCode.Expired, now)], cancellationToken);
        }
        return grant;
    }

    private Task RecordDeniedAsync(Guid id, string subject, DateTimeOffset now, CancellationToken cancellationToken) =>
        _store.FindAsync(id, cancellationToken).ContinueWith(async found =>
        {
            if (found.Result is not null) await _store.UpdateAsync(found.Result, [Event(id, FileManagerShareEventCode.SharedAccessDenied, now, subject)], cancellationToken);
        }, cancellationToken).Unwrap();

    private async Task PublishPendingShareNotificationAsync(FileManagerShareGrant grant, CancellationToken cancellationToken)
    {
        if (_pendingShareNotifications is null || grant.State != FileManagerShareState.Open ||
            grant.GranteeSubjectKey is null || grant.ExpiresAtUtc <= _clock.GetUtcNow())
        {
            return;
        }

        try
        {
            await _pendingShareNotifications.PublishAsync(
                new FileManagerPendingShareNotificationCandidate(
                    grant.GranteeSubjectKey,
                    grant.Id,
                    grant.ExpiresAtUtc),
                cancellationToken);
        }
        catch
        {
            // A notification is strictly auxiliary to an already committed
            // share. Do not compensate, mutate, retry, or alter the bounded
            // submission result when host composition is unavailable.
        }
    }

    private async Task PublishAcceptedShareNotificationAsync(FileManagerShareGrant grant, CancellationToken cancellationToken)
    {
        if (_acceptedShareNotifications is null ||
            grant.State != FileManagerShareState.Confirmed ||
            !grant.ReceiptConsentGranted ||
            grant.ExpiresAtUtc <= _clock.GetUtcNow())
        {
            return;
        }

        try
        {
            await _acceptedShareNotifications.PublishAsync(
                new FileManagerAcceptedShareNotificationCandidate(
                    grant.GrantorSubjectKey,
                    grant.Id,
                    grant.ExpiresAtUtc),
                cancellationToken);
        }
        catch
        {
            // The transition is already committed. Hosts may recover the
            // idempotent auxiliary receipt without changing acceptance.
        }
    }

    private static FileManagerShareState EffectiveState(FileManagerShareGrant grant, DateTimeOffset now) => grant.ExpiresAtUtc <= now ? FileManagerShareState.Expired : grant.State;
    private static FileManagerShareEvent Event(Guid grantId, FileManagerShareEventCode code, DateTimeOffset at, string? actor = null) => new(Guid.NewGuid(), grantId, code, at, actor);
    private static bool IsValidRecipient(string? subject, string grantor) => FileManagerIdentifier.IsValid(subject) && !SameSubject(subject, grantor);
    private static bool SameSubject(string? first, string? second) =>
        string.Equals(first, second, StringComparison.Ordinal) ||
        Guid.TryParse(first, out var firstId) && Guid.TryParse(second, out var secondId) && firstId != Guid.Empty && firstId == secondId;
    private static bool IsSame(FileManagerLogicalResourceReference first, FileManagerLogicalResourceReference second) =>
        string.Equals(first.RootKey, second.RootKey, StringComparison.Ordinal) && first.Segments.SequenceEqual(second.Segments, StringComparer.Ordinal);
    private static bool IsCreateRequestValid(FileManagerShareCreateRequest? request) => request is not null && request.Grantor is not null && FileManagerIdentifier.IsValid(request.Grantor.Key) &&
        FileManagerLogicalResourceReference.TryNormalize(request.Source, out _) && IsSafeSubmittedReference(request.SubmittedRecipientReference) && Enum.IsDefined(request.Mode);
    private static bool IsSafeOpaqueSourceId(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256 && value.All(character => !char.IsControl(character));
    private static bool IsSafeSubmittedReference(string? value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 320 && value.Trim().All(character => !char.IsControl(character));
    private static bool Allows(FileManagerShareAccessMode mode, FileManagerOperation operation) => mode switch
    {
        FileManagerShareAccessMode.ReadOnly => operation is FileManagerOperation.BrowseMetadata or FileManagerOperation.ReadDownload,
        FileManagerShareAccessMode.Full => operation is FileManagerOperation.BrowseMetadata or FileManagerOperation.ReadDownload or FileManagerOperation.AcquireUpload or FileManagerOperation.CreateFolder or FileManagerOperation.Rename or FileManagerOperation.Copy or FileManagerOperation.Move or FileManagerOperation.Delete,
        _ => false
    };
}
