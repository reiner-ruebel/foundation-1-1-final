using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Identity;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class FoundationUser : IdentityUser<Guid>
{
    public string? DisplayName { get; set; }

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public Guid? DefaultCompanyId { get; set; }

    public FoundationCompany? DefaultCompany { get; set; }

    public bool IsActive { get; set; } = true;

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }

    public Guid? DeletedByUserId { get; set; }

    public bool TwoFactorRequired { get; set; }

    public DateTime? TwoFactorRequiredAtUtc { get; set; }

    public DateTime? TwoFactorEnrollmentCompletedAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAtUtc { get; set; }

    /// <summary>Marks a versioned profile edit on a still pending imported account.</summary>
    public DateTime? PendingImportProfileEditedAtUtc { get; set; }

    /// <summary>
    /// Set only by a completed, run-bound pending import for an eligible source
    /// account. A normal login never uses this bit; assisted edits and activation
    /// must consume it before a migration credential claim can be accepted.
    /// </summary>
    public bool PendingCredentialProofEligible { get; set; }

    /// <summary>Migration-only durable admission; the count is not reset by a worker crash.</summary>
    public int PendingCredentialAttemptCount { get; set; }
    public Guid? PendingCredentialAttemptRunId { get; set; }
    public Guid? PendingCredentialAttemptLeaseToken { get; set; }
    public DateTime? PendingCredentialAttemptLeaseExpiresAtUtc { get; set; }

    /// <summary>Migration-only reservation. Never an access token or normal user credential.</summary>
    public Guid? PendingCredentialClaimRunId { get; set; }
    public long? PendingCredentialClaimOtpStep { get; set; }
    public string? PendingCredentialClaimTokenHash { get; set; }
    public DateTime? PendingCredentialClaimExpiresAtUtc { get; set; }

    internal void ClearPendingCredentialProof()
    {
        PendingCredentialProofEligible = false;
        PendingCredentialAttemptLeaseToken = null;
        PendingCredentialAttemptLeaseExpiresAtUtc = null;
        PendingCredentialClaimRunId = null;
        PendingCredentialClaimOtpStep = null;
        PendingCredentialClaimTokenHash = null;
        PendingCredentialClaimExpiresAtUtc = null;
    }

    /// <summary>Blocks sign-in and recovery until the replacement email is confirmed.</summary>
    public DateTime? EmailChangePendingAtUtc { get; set; }

    public DateTime? InvitationSentAtUtc { get; set; }

    public DateTime? InvitationAcceptedAtUtc { get; set; }

    public DateTime? ActivationExpiresAtUtc { get; set; }

    public DateTime? ActivationRevokedAtUtc { get; set; }

    /// <summary>Blocks normal token issuance until the user changes their local password.</summary>
    public bool PasswordChangeRequired { get; set; }

    /// <summary>
    /// Records a locally supplied password that has been checked against the current policy.
    /// Historic stronger-role accounts deliberately start with no confirmation because a hash
    /// cannot prove its original policy.
    /// </summary>
    public DateTime? PasswordPolicyConfirmedAtUtc { get; set; }

    /// <summary>
    /// Optional opaque version embedded in normal access tokens. A value is set when
    /// a password or elevation invalidates existing access, so a fresh sign-in is
    /// required even after the forced-change flag is cleared.
    /// </summary>
    public string? NormalAccessTokenVersion { get; set; }

    public string? InvitationDeliveryMessageId { get; set; }

    public ICollection<FoundationUserCompany> Companies { get; set; } = [];

    public ICollection<FoundationRefreshToken> RefreshTokens { get; set; } = [];

    public ICollection<FoundationUserPermission> PermissionOverrides { get; set; } = [];
}

public sealed class FoundationRole : IdentityRole<Guid>
{
    public string? Description { get; set; }

    public bool IsSystemRole { get; set; }

    public bool IsActive { get; set; } = true;

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }

    public Guid? DeletedByUserId { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAtUtc { get; set; }

    public ICollection<FoundationRolePermission> Permissions { get; set; } = [];
}

public sealed class FoundationUserRole : IdentityUserRole<Guid>;

public sealed class FoundationUserClaim : IdentityUserClaim<Guid>;

public sealed class FoundationRoleClaim : IdentityRoleClaim<Guid>;

public sealed class FoundationUserLogin : IdentityUserLogin<Guid>;

public sealed class FoundationUserToken : IdentityUserToken<Guid>;

public sealed class FoundationCompany
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? ConcurrencyStamp { get; set; } = Guid.NewGuid().ToString("N");

    public string? DisplayName { get; set; }

    public string? ExternalCode { get; set; }

    public FoundationCompanyNodeKind Kind { get; set; } = FoundationCompanyNodeKind.Company;

    public Guid? ParentCompanyId { get; set; }

    public FoundationCompany? ParentCompany { get; set; }

    public bool IsActive { get; set; } = true;

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }

    public Guid? DeletedByUserId { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAtUtc { get; set; }

    public ICollection<FoundationCompany> Children { get; set; } = [];

    public ICollection<FoundationUserCompany> Users { get; set; } = [];
}

public sealed class FoundationUserCompany
{
    public Guid UserId { get; set; }

    public FoundationUser? User { get; set; }

    public Guid CompanyId { get; set; }

    public FoundationCompany? Company { get; set; }

    public bool IsDefault { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class FoundationPermission
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Group { get; set; } = string.Empty;

    public bool IsSystemPermission { get; set; } = true;

    public bool IsActive { get; set; } = true;

    public bool IsDeleted { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAtUtc { get; set; }

    public ICollection<FoundationRolePermission> Roles { get; set; } = [];

    public ICollection<FoundationUserPermission> Users { get; set; } = [];
}

public sealed class FoundationRolePermission
{
    public Guid RoleId { get; set; }

    public FoundationRole? Role { get; set; }

    public Guid PermissionId { get; set; }

    public FoundationPermission? Permission { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class FoundationUserPermission
{
    public Guid UserId { get; set; }

    public FoundationUser? User { get; set; }

    public Guid PermissionId { get; set; }

    public FoundationPermission? Permission { get; set; }

    public FoundationPermissionState State { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAtUtc { get; set; }
}

public sealed class FoundationRefreshToken
{
    public string Purpose { get; set; } = FoundationTokenPurposes.Interactive;

    public Guid? ClientCompanyId { get; set; }

    public Guid? GrantRootId { get; set; }

    public DateTime? GrantRevokedAtUtc { get; set; }

    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public FoundationUser? User { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? RevokedAtUtc { get; set; }

    public string? ReplacedByTokenHash { get; set; }

    public string? CreatedByIp { get; set; }

    public string? RevokedByIp { get; set; }

    public string? UserAgent { get; set; }

    public string? ReasonRevoked { get; set; }

    public Guid? ImpersonationSessionId { get; set; }

    public bool IsActive(DateTime now) => RevokedAtUtc is null && ExpiresAtUtc > now;
}

public sealed class FoundationImpersonationSession
{
    public Guid Id { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid EffectiveUserId { get; set; }

    public Guid ActorSessionId { get; set; }

    public Guid? EffectiveSessionId { get; set; }

    public DateTime StartedAtUtc { get; set; }

    public DateTime AbsoluteExpiresAtUtc { get; set; }

    public DateTime? EndedAtUtc { get; set; }

    public string StartReason { get; set; } = FoundationImpersonationReasons.OperatorSupport;

    public string? EndReason { get; set; }

    public string? CorrelationId { get; set; }
}

public sealed class FoundationImpersonationTransition
{
    public Guid Id { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public Guid ActorUserId { get; set; }

    public Guid EffectiveUserId { get; set; }

    public Guid BoundSessionId { get; set; }

    public Guid? ImpersonationSessionId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? ConsumedAtUtc { get; set; }

    public string? CorrelationId { get; set; }
}

public sealed class FoundationIdentityAuditEvent
{
    public Guid Id { get; set; }

    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;

    public string EventType { get; set; } = string.Empty;

    public string Outcome { get; set; } = "Success";

    public string? EventFamily { get; set; }

    public bool? KnownUser { get; set; }

    public string? FailureReasonBucket { get; set; }

    public string? AuthPhase { get; set; }

    public string? AuthFlow { get; set; }

    public Guid? ActorUserId { get; set; }

    public string? ActorUserName { get; set; }

    public Guid? ActorCompanyId { get; set; }

    public Guid? TargetUserId { get; set; }

    public Guid? CompanyId { get; set; }

    public string? TargetType { get; set; }

    public string? TargetId { get; set; }

    public string? TargetDisplayName { get; set; }

    public string? ReasonCode { get; set; }

    public string? ReasonText { get; set; }

    public string? CorrelationId { get; set; }

    public string? TraceId { get; set; }

    public Guid? HttpAuditLogId { get; set; }

    public string? MetadataJson { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
