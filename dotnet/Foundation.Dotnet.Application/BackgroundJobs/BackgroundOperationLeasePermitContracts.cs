using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Foundation.Dotnet.Application.Audit;

namespace Foundation.Dotnet.Application.BackgroundJobs;

/// <summary>
/// Optional private eligibility boundary. A result is not a bearer credential,
/// replay fence or exactly-once external effect. The authenticated remote host
/// must separately reconcile effects and serialize its owned cohort.
/// </summary>
public interface IBackgroundOperationLeasePermitIssuer
{
    Task<BackgroundOperationLeasePermit> IssueLeasePermitAsync(
        BackgroundOperationLeasePermitRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The host must check current authority and the requested step/cohort/revision
/// against persisted intent on every call. Attribution is not authorization.
/// Implementations must honor cancellation and bound their own dependencies.
/// Absence of this policy denies issuance.
/// </summary>
public interface IBackgroundOperationPermitPolicy
{
    Task<bool> CanIssueAsync(BackgroundOperationPermitAuthorizationRequest request,
        CancellationToken cancellationToken);
}

public sealed record BackgroundOperationLeasePermitRequest(
    [property: JsonIgnore] Guid CohortId,
    [property: JsonIgnore] string EffectName,
    [property: JsonIgnore] long ExpectedStateRevision,
    [property: JsonIgnore] string WorkerChallenge,
    [property: JsonIgnore] TimeSpan Lifetime)
{
    public static readonly TimeSpan MaximumLifetime = TimeSpan.FromSeconds(30);

    public void EnsureValid()
    {
        if (CohortId == Guid.Empty || ExpectedStateRevision < 0 ||
            Lifetime <= TimeSpan.Zero || Lifetime > MaximumLifetime ||
            string.IsNullOrEmpty(EffectName) || EffectName.Length > 128 ||
            EffectName.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '.' and not '_' and not '-') ||
            WorkerChallenge is null || WorkerChallenge.Length != 64 ||
            WorkerChallenge.Any(c => c is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
            throw new ArgumentException("operation-permit-request-rejected");
    }

    public override string ToString() => nameof(BackgroundOperationLeasePermitRequest);
}

public sealed record BackgroundOperationPermitAuthorizationRequest(
    [property: JsonIgnore] Guid OperationId,
    [property: JsonIgnore] string JobType,
    [property: JsonIgnore] string PayloadJson,
    [property: JsonIgnore] FoundationExecutionContextSnapshot ExecutionContext,
    [property: JsonIgnore] BackgroundOperationLeasePermitRequest Step)
{
    public override string ToString() => nameof(BackgroundOperationPermitAuthorizationRequest);
}

public sealed record BackgroundOperationLeasePermit(
    [property: JsonIgnore] Guid OperationId,
    [property: JsonIgnore] Guid LeaseIdentity,
    [property: JsonIgnore] int LeaseAttempt,
    [property: JsonIgnore] string IntentSha256,
    [property: JsonIgnore] string EffectKey,
    [property: JsonIgnore] BackgroundOperationLeasePermitRequest Step,
    [property: JsonIgnore] DateTime IssuedAtUtc,
    [property: JsonIgnore] DateTime ExpiresAtUtc)
{
    public const string IntentFormat = "foundation-operation-intent-v1";

    /// <summary>
    /// Exact, length-framed persisted intent. Distinct from the existing enqueue
    /// idempotency hash; it is available even when no idempotency key was used.
    /// Hosts must not normalize or replace these persisted strings.
    /// </summary>
    public static string ComputeIntentSha256(string jobType, string queueName,
        string? payloadType, string payloadJson, BackgroundOperationDeliveryPreference deliveryPreference)
    {
        ArgumentNullException.ThrowIfNull(jobType);
        ArgumentNullException.ThrowIfNull(queueName);
        ArgumentNullException.ThrowIfNull(payloadJson);
        if (!Enum.IsDefined(deliveryPreference)) throw new ArgumentException("operation-permit-intent-rejected");
        var encoding = new UTF8Encoding(false, true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> length = stackalloc byte[4];
        foreach (string? value in new[] { IntentFormat, jobType, queueName, payloadType, payloadJson })
        {
            // -1 frames an absent payload type; zero frames a present empty string.
            if (value is null)
            {
                BinaryPrimitives.WriteInt32BigEndian(length, -1);
                hash.AppendData(length);
                continue;
            }
            if (encoding.GetByteCount(value) > 1024 * 1024)
                throw new ArgumentException("operation-permit-intent-rejected");
            byte[] bytes = encoding.GetBytes(value);
            BinaryPrimitives.WriteInt32BigEndian(length, bytes.Length);
            hash.AppendData(length); hash.AppendData(bytes);
        }
        BinaryPrimitives.WriteInt32BigEndian(length, (int)deliveryPreference);
        hash.AppendData(length);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public override string ToString() => nameof(BackgroundOperationLeasePermit);
}
