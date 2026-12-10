using System.Text.Json.Serialization;

namespace Foundation.Dotnet.Application.LocalWorkers;

/// <summary>Private binding to the existing operation, never another job ledger.</summary>
public sealed record ExternalEffectJournalBinding(
    [property: JsonIgnore] Guid OperationId, [property: JsonIgnore] Guid CohortId,
    [property: JsonIgnore] string IntentSha256)
{
    public void EnsureValid()
    {
        if (OperationId == Guid.Empty || CohortId == Guid.Empty || !ValidSha256(IntentSha256))
            throw new ArgumentException("effect-journal-binding-rejected");
    }
    public static bool ValidSha256(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');
    public override string ToString() => nameof(ExternalEffectJournalBinding);
}

/// <summary>The exact originating begin, including its durable revision.</summary>
public sealed record ExternalEffectPending(
    [property: JsonIgnore] long BeginRevision, [property: JsonIgnore] long UnitOrdinal,
    [property: JsonIgnore] string EffectKey, [property: JsonIgnore] Guid LeaseIdentity,
    [property: JsonIgnore] int LeaseAttempt)
{
    public override string ToString() => nameof(ExternalEffectPending);
}

public enum ExternalEffectVerifiedOutcome { Completed = 1, NotApplied = 2 }

/// <summary>
/// Supplied only by the trusted host after target verification under its cohort
/// fence. InvocationQuiescent must include no possible later commit. A flag/hash
/// does not itself establish that fact or the target's actual effect outcome.
/// </summary>
public sealed record ExternalEffectReconciliation(
    [property: JsonIgnore] ExternalEffectPending Pending,
    [property: JsonIgnore] ExternalEffectVerifiedOutcome Outcome,
    [property: JsonIgnore] string EvidenceSha256,
    [property: JsonIgnore] bool InvocationQuiescent)
{
    public override string ToString() => nameof(ExternalEffectReconciliation);
}

public sealed record ExternalEffectJournalSnapshot(
    [property: JsonIgnore] long Revision, [property: JsonIgnore] long NextUnitOrdinal,
    [property: JsonIgnore] ExternalEffectPending? Pending,
    [property: JsonIgnore] string? RetryEffectKey,
    [property: JsonIgnore] Guid HighestLeaseIdentity, [property: JsonIgnore] int HighestLeaseAttempt)
{
    public override string ToString() => nameof(ExternalEffectJournalSnapshot);
}
