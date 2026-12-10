using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.TableQueries;
using System.Text.Json.Serialization;

namespace Foundation.Dotnet.Application.Identity;

public enum FoundationPermissionState
{
    Granted = 1,
    Denied = 2
}

public enum FoundationUserLifecycleStatus
{
    Invited = 1,
    Active = 2,
    Disabled = 3,
    Locked = 4,
    Deleted = 5,
    Archived = 6
}

public enum FoundationRoleLifecycleStatus
{
    Active = 1,
    Inactive = 2,
    Deleted = 3
}

public enum FoundationRoleTypeFilter
{
    System = 1,
    Custom = 2
}

/// <summary>
/// Describes how an optional field participates in an update without overloading null.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FoundationOptionalFieldUpdateIntent
{
    /// <summary>Retain the currently stored value.</summary>
    Keep = 1,

    /// <summary>Persist the field's empty representation.</summary>
    Clear = 2,

    /// <summary>Validate, normalize, and persist the supplied value.</summary>
    Set = 3
}

public enum FoundationRoleSortField
{
    Name = 1,
    CreatedAtUtc = 2,
    UserCount = 3,
    PermissionCount = 4,
    IsSystemRole = 5,
    Status = 6
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FoundationPermissionMatchMode
{
    All = 1,
    Any = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FoundationEffectivePermissionUserSortField
{
    UserName = 1,
    DisplayName = 2,
    Email = 3,
    CreatedAtUtc = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FoundationEffectivePermissionRoleSortField
{
    Name = 1,
    CreatedAtUtc = 2,
    IsSystemRole = 3
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FoundationEffectivePermissionSourceKind
{
    None = 1,
    RoleGrant = 2,
    DirectGrant = 3,
    DirectDenial = 4,
    CompatibilitySuperPermission = 5
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FoundationCompanyNodeKind
{
    Company = 1,
    Group = 2
}

public sealed record PermissionDefinitionDto(
    string Name,
    string DisplayName,
    string Group,
    string? Description = null);

public sealed class LoginRequestDto
{
    public string UserNameOrEmail { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;
}

public sealed record LoginResultDto(
    bool RequiresTwoFactor,
    string? TwoFactorSessionId,
    TokenResultDto? Token,
    string? Message = null,
    bool RequiresTwoFactorEnrollment = false,
    string? TwoFactorEnrollmentSessionId = null,
    int TwoFactorCountdownSeconds = 0,
    bool RequiresPasswordChange = false,
    string? PasswordChangeSessionId = null,
    PasswordPolicyDto? PasswordPolicy = null);

/// <summary>Safe, server-resolved requirements for one local password entry surface.</summary>
public sealed record PasswordPolicyDto(
    int MinimumLength,
    bool RequireUppercase,
    bool RequireLowercase,
    bool RequireDigit,
    bool RequireSpecialCharacter,
    string DisallowedCharacters);

public sealed class PasswordPolicyPreviewRequestDto
{
    public IReadOnlyList<string>? RoleNames { get; set; }
}

public sealed class PublicPasswordPolicyRequestDto
{
    public string UserId { get; set; } = string.Empty;

    public string Proof { get; set; } = string.Empty;
}

public sealed class ForcedPasswordChangeRequestDto
{
    public string PasswordChangeSessionId { get; set; } = string.Empty;

    public string NewPassword { get; set; } = string.Empty;
}

public sealed record ForcedPasswordChangeResultDto(bool Succeeded, int RevokedSessionCount);

public sealed class ForgotPasswordRequestDto
{
    public string UserNameOrEmail { get; set; } = string.Empty;

    public string? PublicBaseUrl { get; set; }

    public string? ReturnPath { get; set; }
}

public sealed record ForgotPasswordResultDto(
    bool Accepted,
    string Message);

public sealed class ResetPasswordRequestDto
{
    public string UserId { get; set; } = string.Empty;

    public string Token { get; set; } = string.Empty;

    public string NewPassword { get; set; } = string.Empty;
}

public sealed class ChangePasswordRequestDto
{
    public string CurrentPassword { get; set; } = string.Empty;

    public string NewPassword { get; set; } = string.Empty;
}

public sealed record ChangePasswordResultDto(
    bool Succeeded,
    int RevokedSessionCount);

public sealed class CompleteTwoFactorLoginRequestDto
{
    public string TwoFactorSessionId { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;
}

public sealed class RefreshTokenRequestDto
{
    public string RefreshToken { get; set; } = string.Empty;
}

public sealed record TokenResultDto(
    string AccessToken,
    string RefreshToken,
    DateTime ExpiresAtUtc,
    DateTime RefreshTokenExpiresAtUtc,
    string TokenType = "Bearer",
    DateTime? SessionExpiresAtUtc = null);

/// <summary>
/// Replacement access metadata produced by a verified session-activity extension.
/// The refresh secret is deliberately never returned by this endpoint.
/// </summary>
public sealed record SessionExtensionResultDto(
    string AccessToken,
    DateTime ExpiresAtUtc,
    DateTime RefreshTokenExpiresAtUtc,
    DateTime SessionExpiresAtUtc,
    string TokenType = "Bearer");

public sealed record CurrentUserDto(
    Guid? UserId,
    string? UserName,
    string? Email,
    string? DisplayName,
    bool IsAuthenticated,
    Guid? CurrentCompanyId,
    string? CurrentCompanyName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions);

public sealed record TwoFactorSetupDto(
    string SharedKey,
    string AuthenticatorUri);

public sealed record TwoFactorPolicyDto(
    bool RequireForAllUsers,
    int VerificationCountdownSeconds,
    int EnrollmentSessionLifetimeSeconds);

public sealed record CurrentUserTwoFactorStatusDto(
    bool IsRequired,
    bool IsEnrolled,
    bool PolicyRequiresTwoFactor,
    bool CanSetup,
    bool CanReset,
    bool CanDisable,
    int VerificationCountdownSeconds,
    int EnrollmentSessionLifetimeSeconds);

public sealed class ConfirmTwoFactorSetupRequestDto
{
    public string Code { get; set; } = string.Empty;
}

public sealed class TwoFactorEnrollmentSetupRequestDto
{
    public string TwoFactorEnrollmentSessionId { get; set; } = string.Empty;
}

public sealed class LimitedTwoFactorSessionRequestDto
{
    public string? TwoFactorSessionId { get; set; }

    public string? TwoFactorEnrollmentSessionId { get; set; }
}

public sealed class ConfirmTwoFactorEnrollmentRequestDto
{
    public string TwoFactorEnrollmentSessionId { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;
}

public sealed class RequestTwoFactorResetRequestDto
{
    public string TwoFactorSessionId { get; set; } = string.Empty;

    public string? PublicBaseUrl { get; set; }

    public string? ReturnPath { get; set; }
}

public sealed record RequestTwoFactorResetResultDto(
    bool Accepted,
    string Message);

public sealed class TwoFactorResetSetupRequestDto
{
    public string UserId { get; set; } = string.Empty;

    public string ResetValue { get; set; } = string.Empty;
}

public sealed record TwoFactorResetSetupDto(
    string SharedKey,
    string AuthenticatorUri,
    string TwoFactorResetSetupSessionId,
    int TwoFactorCountdownSeconds);

public sealed class ConfirmTwoFactorResetRequestDto
{
    public string TwoFactorResetSetupSessionId { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;
}

public sealed record ConfirmTwoFactorResetResultDto(
    bool Succeeded,
    string Message);

public sealed record RequireTwoFactorForUsersResultDto(
    int EligibleUserCount,
    int UpdatedUserCount,
    int AlreadyRequiredUserCount,
    int SkippedInactiveUserCount,
    int SkippedDeletedUserCount);

public sealed class UserListFilter
{
    public string? Search { get; set; }

    public Guid? CompanyId { get; set; }

    public string? Role { get; set; }

    public bool? IsActive { get; set; }

    public bool? IncludeDeleted { get; set; }

    public FoundationUserLifecycleStatus? LifecycleStatus { get; set; }

    public string? Status { get; set; }

    public bool? TwoFactorEnabled { get; set; }

    public bool? TwoFactorRequired { get; set; }

    public bool? EmailConfirmed { get; set; }

    public bool? Locked { get; set; }

    public IReadOnlyList<string> PermissionNames { get; set; } = [];

    public FoundationPermissionMatchMode? PermissionMatchMode { get; set; }

    public int? Skip { get; set; }

    public int? Take { get; set; }
}

public sealed record FoundationCompanyAssignmentDto(
    Guid Id,
    string Name,
    string? DisplayName,
    bool IsDefault);

public sealed record FoundationUserDto(
    Guid Id,
    string UserName,
    string Email,
    string? DisplayName,
    string? FirstName,
    string? LastName,
    Guid? DefaultCompanyId,
    string? DefaultCompanyName,
    bool IsActive,
    bool IsDeleted,
    bool TwoFactorEnabled,
    bool TwoFactorRequired,
    DateTime? TwoFactorRequiredAtUtc,
    DateTime? TwoFactorEnrollmentCompletedAtUtc,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    IReadOnlyList<string> Roles,
    IReadOnlyList<FoundationCompanyAssignmentDto> Companies,
    FoundationUserLifecycleStatus LifecycleStatus = FoundationUserLifecycleStatus.Active,
    bool EmailConfirmed = false,
    bool IsLocked = false,
    DateTimeOffset? LockoutEnd = null,
    int AccessFailedCount = 0,
    string? ConcurrencyStamp = null,
    DateTime? InvitationSentAtUtc = null,
    DateTime? InvitationAcceptedAtUtc = null,
    DateTime? ActivationExpiresAtUtc = null,
    DateTime? ActivationRevokedAtUtc = null,
    string? InvitationDeliveryMessageId = null)
{
    public bool CanSendFirstActivation { get; init; }
    public bool EmailChangePending { get; init; }
}

public sealed class ConfirmEmailChangeRequestDto
{
    public string UserId { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
}

public sealed record ConfirmEmailChangeResultDto(bool Succeeded, string Message);

public sealed record ResendEmailChangeConfirmationResultDto(bool Delivered);

public sealed class CreateFoundationUserRequest
{
    public string UserName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string? DisplayName { get; set; }

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public bool IsActive { get; set; } = true;

    public bool? TwoFactorRequired { get; set; }

    public IReadOnlyList<string> Roles { get; set; } = [];

    public IReadOnlyList<Guid> CompanyIds { get; set; } = [];

    public Guid? DefaultCompanyId { get; set; }
}

public sealed class InviteFoundationUserRequest
{
    public string UserName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? DisplayName { get; set; }

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public IReadOnlyList<string> Roles { get; set; } = [];

    public IReadOnlyList<Guid> CompanyIds { get; set; } = [];

    public Guid? DefaultCompanyId { get; set; }

    public bool? TwoFactorRequired { get; set; }

    public string? PublicBaseUrl { get; set; }

    public string? ReturnPath { get; set; }
}

public sealed record FoundationActivationDeliveryDto(
    bool Delivered,
    string DeliveryKind,
    string? MessageId,
    DateTime ExpiresAtUtc);

public sealed record InviteFoundationUserResultDto(
    FoundationUserDto User,
    FoundationActivationDeliveryDto Delivery);

public sealed class ResendActivationRequest
{
    public string? PublicBaseUrl { get; set; }

    public string? ReturnPath { get; set; }
}

public sealed record ResendActivationResultDto(
    FoundationUserDto User,
    FoundationActivationDeliveryDto Delivery)
{
    public bool AccountChangedDuringDelivery { get; init; }
}

public sealed record CancelInvitationResultDto(
    FoundationUserDto User);

public sealed class ActivateAccountRequestDto
{
    public string UserId { get; set; } = string.Empty;

    public string ActivationValue { get; set; } = string.Empty;

    public string NewPassword { get; set; } = string.Empty;
}

public sealed record ActivateAccountResultDto(
    bool Succeeded,
    string Message);

public sealed class UpdateFoundationUserRequest
{
    public string? ConcurrencyStamp { get; set; }

    public string? Email { get; set; }

    public string? DisplayName { get; set; }

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public bool? IsActive { get; set; }

    public Guid? DefaultCompanyId { get; set; }
}

public sealed class SetUserRolesRequest
{
    public IReadOnlyList<string> RoleNames { get; set; } = [];
}

public sealed class SetUserCompaniesRequest
{
    public IReadOnlyList<Guid> CompanyIds { get; set; } = [];

    public Guid? DefaultCompanyId { get; set; }
}

public sealed class SetUserPermissionsRequest
{
    public Dictionary<string, FoundationPermissionState> Permissions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ResetUserPermissionsRequest
{
    public bool Confirm { get; set; }
}

public sealed record ResetUserPermissionsResultDto(
    FoundationUserDto User,
    int RemovedOverrideCount,
    int RemovedDirectGrantCount,
    int RemovedDirectDenialCount,
    IReadOnlyList<string> RemovedPermissionNames,
    IReadOnlyList<string> RemovedDirectGrantPermissionNames,
    IReadOnlyList<string> RemovedDirectDenialPermissionNames,
    DateTime CompletedAtUtc);

public sealed record FoundationUserEffectivePermissionDto(
    FoundationPermissionDto Permission,
    FoundationEffectivePermissionExplanationDto EffectivePermission,
    FoundationPermissionState? DirectOverrideState,
    bool Effective,
    FoundationEffectivePermissionSourceKind SourceKind,
    string? SourcePermissionName,
    IReadOnlyList<FoundationEffectivePermissionRoleGrantDto> GrantingRoles,
    bool DirectGrantPresent,
    bool DirectDenialPresent,
    string? CompatibilitySuperPermissionName,
    bool CompatibilityDirectGrantPresent,
    bool CompatibilityDirectDenialPresent,
    bool CanEditDirectOverride,
    string? EditDisabledReason,
    string? InheritedReadOnlyReason,
    string? FalseReason);

public sealed record FoundationUserPermissionDetailDto(
    FoundationUserDto User,
    bool CanEditDirectOverrides,
    string? EditDisabledReason,
    IReadOnlyList<FoundationUserEffectivePermissionDto> Permissions);

public sealed class RoleListFilter
{
    public string? Search { get; set; }

    public bool? IsActive { get; set; }

    public bool? IncludeDeleted { get; set; }

    public FoundationRoleLifecycleStatus? LifecycleStatus { get; set; }

    public string? Status { get; set; }

    public bool? IsSystemRole { get; set; }

    public FoundationRoleTypeFilter? RoleType { get; set; }

    public FoundationRoleSortField? SortBy { get; set; }

    public TableSortDirection? SortDirection { get; set; }

    public int? Skip { get; set; }

    public int? Take { get; set; }
}

public sealed record FoundationRoleDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystemRole,
    bool IsActive,
    bool IsDeleted,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    IReadOnlyList<string> Permissions,
    string? ConcurrencyStamp = null,
    int UserCount = 0,
    int PermissionCount = 0);

public sealed class CreateFoundationRoleRequest
{
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class UpdateFoundationRoleRequest
{
    public string? ConcurrencyStamp { get; set; }

    public string? Name { get; set; }

    /// <summary>
    /// Selects keep, clear, or set behavior for <see cref="Description"/>. When omitted,
    /// null remains compatible with keep and a non-blank value remains compatible with set.
    /// </summary>
    public FoundationOptionalFieldUpdateIntent? DescriptionIntent { get; set; }

    /// <summary>
    /// Supplies the value for a set intent. Keep and clear require this value to be null.
    /// </summary>
    public string? Description { get; set; }

    public bool? IsActive { get; set; }
}

public sealed class SetRolePermissionsRequest
{
    public IReadOnlyList<string> PermissionNames { get; set; } = [];
}

public sealed class CompanyListFilter
{
    public string? Search { get; set; }

    public bool? IsActive { get; set; }

    public bool? IncludeDeleted { get; set; }

    public FoundationCompanyNodeKind? Kind { get; set; }

    public bool? AssignableOnly { get; set; }

    public int? Skip { get; set; }

    public int? Take { get; set; }
}

public sealed class CompanyTreeFilter
{
    public string? Search { get; set; }

    public bool? IncludeDeleted { get; set; } = false;

    public bool? IncludeInactive { get; set; } = true;

    public bool? IncludeCounts { get; set; } = true;
}

public sealed record FoundationCompanyDto(
    Guid Id,
    string Name,
    string? DisplayName,
    string? ExternalCode,
    FoundationCompanyNodeKind Kind,
    bool IsAssignable,
    bool IsActive,
    bool IsDeleted,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string? ConcurrencyStamp = null,
    Guid? ParentCompanyId = null,
    string? ParentCompanyName = null,
    int ChildCount = 0,
    int AssignedUserCount = 0);

public sealed record FoundationCompanyTreeNodeDto(
    Guid Id,
    string Name,
    string? DisplayName,
    string? ExternalCode,
    FoundationCompanyNodeKind Kind,
    bool IsAssignable,
    bool IsActive,
    bool IsDeleted,
    Guid? ParentCompanyId,
    string? ParentCompanyName,
    int ChildCount,
    int AssignedUserCount,
    int BranchCompanyCount,
    int BranchAssignedUserCount,
    int DescendantCompanyCount,
    int DescendantGroupCount,
    bool IsSearchMatch,
    bool HasSearchMatch,
    int Depth,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string? ConcurrencyStamp,
    IReadOnlyList<FoundationCompanyTreeNodeDto> Children);

public sealed class CreateFoundationCompanyRequest
{
    public string Name { get; set; } = string.Empty;

    public FoundationCompanyNodeKind? Kind { get; set; }

    public Guid? ParentCompanyId { get; set; }

    public string? DisplayName { get; set; }

    public string? ExternalCode { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class UpdateFoundationCompanyRequest
{
    public string? ConcurrencyStamp { get; set; }

    public string? Name { get; set; }

    public string? DisplayName { get; set; }

    public string? ExternalCode { get; set; }

    public bool? IsActive { get; set; }
}

public sealed class SetFoundationCompanyParentRequest
{
    public string? ConcurrencyStamp { get; set; }

    public Guid? ParentCompanyId { get; set; }
}

public sealed class SetFoundationCompanyKindRequest
{
    public string? ConcurrencyStamp { get; set; }

    public FoundationCompanyNodeKind Kind { get; set; } = FoundationCompanyNodeKind.Company;
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FoundationCompanyBranchLifecycleOperation
{
    Archive = 1,
    Restore = 2
}

public sealed class FoundationCompanyBranchLifecyclePreviewFilter
{
    public FoundationCompanyBranchLifecycleOperation Operation { get; set; } = FoundationCompanyBranchLifecycleOperation.Archive;
}

public sealed class FoundationCompanyBranchLifecycleRequest
{
    public string? ConcurrencyStamp { get; set; }

    public string? OperationToken { get; set; }
}

public sealed record FoundationCompanyBranchLifecycleAffectedNodeDto(
    Guid Id,
    string Name,
    string? DisplayName,
    FoundationCompanyNodeKind Kind,
    bool IsActive,
    bool IsDeleted,
    Guid? ParentCompanyId);

public sealed record FoundationCompanyBranchLifecyclePreviewDto(
    Guid NodeId,
    string NodeName,
    string? NodeDisplayName,
    FoundationCompanyNodeKind Kind,
    bool IsActive,
    bool IsDeleted,
    Guid? ParentCompanyId,
    string? ParentCompanyName,
    int DirectAssignedUserCount,
    int BranchAssignedUserCount,
    int DescendantCompanyCount,
    int DescendantGroupCount,
    int AffectedNodeCount,
    IReadOnlyList<FoundationCompanyBranchLifecycleAffectedNodeDto> AffectedNodes,
    bool AffectedNodesTruncated,
    bool CanArchive,
    string? ArchiveBlockReason,
    bool CanRestore,
    string? RestoreBlockReason,
    string? ConcurrencyStamp,
    string OperationToken);

public sealed record FoundationCompanyBranchLifecycleResultDto(
    FoundationCompanyBranchLifecycleOperation Operation,
    FoundationCompanyBranchLifecyclePreviewDto Preview,
    DateTime CompletedAtUtc);

public class FoundationIdentityScaleSeedRequest
{
    public string Profile { get; set; } = "admin-scale-v1";

    public int? Seed { get; set; }

    public int? CompanyCount { get; set; }

    public int? UserCount { get; set; }
}

public sealed class FoundationIdentityScaleResetReseedRequest : FoundationIdentityScaleSeedRequest
{
    public const string RequiredConfirmation = "RESET ADMIN-SCALE-V1";

    public string? Confirmation { get; set; }

    public bool IsConfirmed() =>
        string.Equals(Confirmation, RequiredConfirmation, StringComparison.Ordinal);
}

public sealed class FoundationIdentityScaleSeedReport
{
    public string Profile { get; init; } = "admin-scale-v1";

    public int Seed { get; init; }

    public int RequestedCompanyCount { get; init; }

    public int RequestedUserCount { get; init; }

    public DateTime StartedAtUtc { get; init; }

    public DateTime CompletedAtUtc { get; init; }

    public bool ResetPerformed { get; init; }

    public bool Succeeded { get; init; }

    public FoundationIdentityScaleSeedEntityCounts Companies { get; init; } = new();

    public FoundationIdentityScaleSeedEntityCounts Users { get; init; } = new();

    public FoundationIdentityScaleSeedRoleCounts Roles { get; init; } = new();

    public FoundationIdentityScaleSeedCompanyCounts CompanyCounts { get; init; } = new();

    public FoundationIdentityScaleSeedUserCounts UserCounts { get; init; } = new();

    public IReadOnlyList<FoundationIdentityScaleSeedScenarioAccountReport> ScenarioAccounts { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public IReadOnlyList<FoundationIdentityScaleSeedInvariantResult> Invariants { get; init; } = [];
}

public sealed class FoundationIdentityScaleSeedStatus
{
    public string Profile { get; init; } = "admin-scale-v1";

    public bool IsFoundationIdentityEnabled { get; init; }

    public bool IsScaleSeedEnabled { get; init; }

    public bool IsScenarioPasswordConfigured { get; init; }

    public int ConfiguredSeed { get; init; }

    public int ConfiguredCompanyCount { get; init; }

    public int ConfiguredUserCount { get; init; }

    public int MinimumCompanyCount { get; init; }

    public int ScenarioAccountCount { get; init; }

    public int CurrentCompanyCount { get; init; }

    public int CurrentUserCount { get; init; }

    public int CurrentRoleCount { get; init; }

    public FoundationIdentityScaleSeedCompanyCounts CompanyCounts { get; init; } = new();

    public FoundationIdentityScaleSeedUserCounts UserCounts { get; init; } = new();

    public IReadOnlyList<FoundationIdentityScaleSeedScenarioAccountReport> ScenarioAccounts { get; init; } = [];

    public IReadOnlyList<FoundationIdentityScaleSeedInvariantResult> Invariants { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public DateTime RetrievedAtUtc { get; init; }
}

public sealed class FoundationIdentityScaleSeedEntityCounts
{
    public int Created { get; init; }

    public int Updated { get; init; }

    public int Skipped { get; init; }

    public int Deleted { get; init; }
}

public sealed class FoundationIdentityScaleSeedRoleCounts
{
    public int Total { get; init; }

    public int Created { get; init; }

    public int Updated { get; init; }

    public int Skipped { get; init; }

    public int PermissionAssignmentsCreated { get; init; }

    public int UserRoleAssignments { get; init; }
}

public sealed class FoundationIdentityScaleSeedCompanyCounts
{
    public int Total { get; init; }

    public int Root { get; init; }

    public int Child { get; init; }

    public int GrandchildOrDeeper { get; init; }

    public int Active { get; init; }

    public int Inactive { get; init; }

    public int Deleted { get; init; }
}

public sealed class FoundationIdentityScaleSeedUserCounts
{
    public int Total { get; init; }

    public int Active { get; init; }

    public int Disabled { get; init; }

    public int Locked { get; init; }

    public int Deleted { get; init; }

    public int EmailUnconfirmed { get; init; }

    public int TwoFactorEnabled { get; init; }

    public int CompanyAssignments { get; init; }
}

public sealed record FoundationIdentityScaleSeedScenarioAccountReport(
    string UserName,
    string Email,
    string Role,
    string CompanyName,
    string Status,
    bool IsActive,
    bool IsDeleted,
    bool IsLocked);

public sealed record FoundationIdentityScaleSeedInvariantResult(
    string Name,
    bool Passed,
    string Expected,
    string Actual,
    string? Detail = null);

public sealed record FoundationPermissionDto(
    Guid Id,
    string Name,
    string DisplayName,
    string? Description,
    string Group,
    bool IsSystemPermission,
    bool IsActive,
    bool IsDeleted);

public sealed class FoundationEffectivePermissionQueryRequest
{
    public IReadOnlyList<string> PermissionNames { get; set; } = [];

    public FoundationPermissionMatchMode MatchMode { get; set; } = FoundationPermissionMatchMode.All;

    public string? Search { get; set; }

    public int? UserSkip { get; set; }

    public int? UserTake { get; set; }

    public FoundationEffectivePermissionUserSortField? UserSortBy { get; set; }

    public TableSortDirection? UserSortDirection { get; set; }

    public int? RoleSkip { get; set; }

    public int? RoleTake { get; set; }

    public FoundationEffectivePermissionRoleSortField? RoleSortBy { get; set; }

    public TableSortDirection? RoleSortDirection { get; set; }
}

public sealed record FoundationEffectiveRequestedPermissionDto(
    Guid Id,
    string Name,
    string DisplayName,
    string Group,
    string? Description,
    bool IsSystemPermission,
    string? CompatibilitySuperPermissionName);

public sealed record FoundationEffectivePermissionRoleGrantDto(
    Guid RoleId,
    string RoleName,
    string PermissionName);

public sealed record FoundationEffectivePermissionExplanationDto(
    string PermissionName,
    string DisplayName,
    string Group,
    bool Effective,
    FoundationEffectivePermissionSourceKind SourceKind,
    string? SourcePermissionName,
    IReadOnlyList<FoundationEffectivePermissionRoleGrantDto> GrantingRoles,
    bool DirectGrantPresent,
    bool DirectDenialPresent,
    string? CompatibilitySuperPermissionName,
    bool CompatibilityDirectGrantPresent,
    bool CompatibilityDirectDenialPresent,
    string? FalseReason);

public sealed record FoundationEffectivePermissionUserDto(
    Guid Id,
    string UserName,
    string Email,
    string? DisplayName,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    int MatchedPermissionCount,
    IReadOnlyList<FoundationEffectivePermissionExplanationDto> Permissions);

public sealed record FoundationEffectivePermissionRoleDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystemRole,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    int MatchedPermissionCount,
    IReadOnlyList<FoundationEffectivePermissionExplanationDto> Permissions);

public sealed record FoundationEffectivePermissionSummaryDto(
    int RequestedPermissionCount,
    int MatchingUserCount,
    int MatchingRoleCount);

public sealed record FoundationEffectivePermissionQueryResultDto(
    IReadOnlyList<FoundationEffectiveRequestedPermissionDto> RequestedPermissions,
    FoundationPermissionMatchMode MatchMode,
    PagedResult<FoundationEffectivePermissionUserDto> Users,
    PagedResult<FoundationEffectivePermissionRoleDto> Roles,
    FoundationEffectivePermissionSummaryDto Summary);

public sealed class FoundationIdentityAuditEventFilter
{
    public string? Search { get; set; }

    public string? EventType { get; set; }

    public string? Outcome { get; set; }

    public Guid? ActorUserId { get; set; }

    public string? TargetType { get; set; }

    public string? TargetId { get; set; }

    public string? CorrelationId { get; set; }

    public DateTime? OccurredFromUtc { get; set; }

    public DateTime? OccurredToUtc { get; set; }

    public int? Skip { get; set; }

    public int? Take { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FoundationSemanticActivitySortField
{
    OccurredAtUtc = 1,
    EventType = 2,
    EventFamily = 3,
    Outcome = 4
}

public sealed record FoundationIdentityAuditEventDto(
    Guid Id,
    DateTime OccurredAtUtc,
    string EventType,
    string Outcome,
    Guid? ActorUserId,
    string? ActorUserName,
    Guid? ActorCompanyId,
    string? TargetType,
    string? TargetId,
    string? TargetDisplayName,
    string? ReasonCode,
    string? ReasonText,
    string? CorrelationId,
    string? TraceId,
    Guid? HttpAuditLogId,
    string? MetadataJson,
    DateTime CreatedAtUtc);

public sealed class FoundationSemanticActivityFilter
{
    public string? Search { get; set; }

    public DateTime? OccurredFromUtc { get; set; }

    public DateTime? OccurredToUtc { get; set; }

    public IReadOnlyList<Guid> CompanyIds { get; set; } = [];

    public Guid? TargetUserId { get; set; }

    public Guid? ActorUserId { get; set; }

    public string? EventType { get; set; }

    public string? EventFamily { get; set; }

    public string? Outcome { get; set; }

    public string? TargetType { get; set; }

    public bool? KnownUser { get; set; }

    public string? FailureReasonBucket { get; set; }

    public string? AuthFlow { get; set; }

    public string? AuthPhase { get; set; }

    public FoundationSemanticActivitySortField? SortBy { get; set; }

    public TableSortDirection? SortDirection { get; set; }

    public int? Skip { get; set; }

    public int? Take { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool CompleteResult { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<TableSortCondition> RequiredStableSort { get; set; } = [];
}

public sealed record FoundationSemanticActivityActorDto(
    Guid? UserId,
    string? DisplayName,
    Guid? CompanyId);

public sealed record FoundationSemanticActivityTargetDto(
    string? Type,
    string? Id,
    string? DisplayName,
    Guid? UserId,
    Guid? CompanyId,
    string? CompanyName);

public sealed record FoundationSemanticActivityLinkageDto(
    string? CorrelationId,
    string? TraceId,
    Guid? HttpAuditLogId);

public sealed record FoundationSemanticActivityItemDto(
    Guid Id,
    DateTime OccurredAtUtc,
    string EventType,
    string EventFamily,
    string Outcome,
    string Category,
    FoundationSemanticActivityActorDto Actor,
    FoundationSemanticActivityTargetDto Target,
    FoundationSemanticActivityLinkageDto Linkage,
    string? ReasonCode,
    string? ReasonText,
    string? FailureReasonBucket,
    bool? KnownUser,
    string? AuthFlow,
    string? AuthPhase,
    IReadOnlyDictionary<string, object?> SafeMetadata);

public sealed record FoundationSemanticActivitySummaryDto(
    int TotalCount,
    int LoginSuccessCount,
    int KnownLoginFailureCount,
    int UnknownLoginFailureCount,
    int TwoFactorFailureCount,
    int LockoutCount,
    int AccountAssistanceCount,
    int AdministrationChangeCount);

public sealed record FoundationSemanticActivityResultDto(
    IReadOnlyList<FoundationSemanticActivityItemDto> Items,
    FoundationSemanticActivitySummaryDto Summary,
    int TotalCount,
    int Skip,
    int Take);

public sealed class FoundationIdentityAuditEventWriteModel
{
    public string EventType { get; set; } = string.Empty;

    public string Outcome { get; set; } = "Success";

    public string? EventFamily { get; set; }

    public bool? KnownUser { get; set; }

    public string? FailureReasonBucket { get; set; }

    public string? AuthPhase { get; set; }

    public string? AuthFlow { get; set; }

    public Guid? TargetUserId { get; set; }

    public Guid? CompanyId { get; set; }

    public string? TargetType { get; set; }

    public string? TargetId { get; set; }

    public string? TargetDisplayName { get; set; }

    public string? ReasonCode { get; set; }

    public string? ReasonText { get; set; }

    public Guid? HttpAuditLogId { get; set; }

    public string? MetadataJson { get; set; }
}

public interface IFoundationIdentityAuditEventWriter
{
    Task WriteAsync(
        FoundationIdentityAuditEventWriteModel model,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Writes a semantic identity audit event through a caller-owned relational
/// transaction when the application data and Foundation audit store share the
/// same database. The writer never commits or rolls back the supplied
/// transaction.
/// </summary>
public interface IFoundationIdentityTransactionalAuditEventWriter
{
    Task WriteInTransactionAsync(
        FoundationIdentityAuditEventWriteModel model,
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        CancellationToken cancellationToken = default);
}

public interface IFoundationIdentityAuditEventQueryService
{
    Task<PagedResult<FoundationIdentityAuditEventDto>> ListAsync(
        FoundationIdentityAuditEventFilter filter,
        CancellationToken cancellationToken = default);
}

public interface IFoundationSemanticActivityQueryService
{
    Task<FoundationSemanticActivityResultDto> QueryAsync(
        FoundationSemanticActivityFilter filter,
        CancellationToken cancellationToken = default);
}

public interface IFoundationIdentityAdminService
{
    Task<PagedResult<FoundationUserDto>> ListUsersAsync(UserListFilter filter, CancellationToken cancellationToken = default);

    Task<FoundationUserDto?> GetUserAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FoundationUserDto> CreateUserAsync(CreateFoundationUserRequest request, CancellationToken cancellationToken = default);

    Task<InviteFoundationUserResultDto> InviteUserAsync(InviteFoundationUserRequest request, CancellationToken cancellationToken = default);

    Task<ResendActivationResultDto?> ResendActivationAsync(Guid id, ResendActivationRequest request, CancellationToken cancellationToken = default);

    Task<ResendEmailChangeConfirmationResultDto?> ResendEmailChangeConfirmationAsync(Guid id, CancellationToken cancellationToken = default);

    Task<ResendActivationResultDto?> SendFirstActivationAsync(Guid id, ResendActivationRequest request, CancellationToken cancellationToken = default);

    Task<CancelInvitationResultDto?> CancelInvitationAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FoundationUserDto?> UpdateUserAsync(Guid id, UpdateFoundationUserRequest request, CancellationToken cancellationToken = default);

    Task<bool> SoftDeleteUserAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> RestoreUserAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FoundationUserDto?> UnlockUserAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FoundationUserDto?> SetUserRolesAsync(Guid id, SetUserRolesRequest request, CancellationToken cancellationToken = default);

    Task<FoundationUserDto?> SetUserCompaniesAsync(Guid id, SetUserCompaniesRequest request, CancellationToken cancellationToken = default);

    Task<FoundationUserPermissionDetailDto?> GetUserPermissionDetailsAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FoundationUserDto?> SetUserPermissionsAsync(Guid id, SetUserPermissionsRequest request, CancellationToken cancellationToken = default);

    Task<ResetUserPermissionsResultDto?> ResetUserPermissionsAsync(Guid id, ResetUserPermissionsRequest request, CancellationToken cancellationToken = default);

    Task<bool> ResetUserTwoFactorAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FoundationUserDto?> RequireUserTwoFactorAsync(Guid id, CancellationToken cancellationToken = default);

    Task<RequireTwoFactorForUsersResultDto> RequireTwoFactorForAllUsersAsync(CancellationToken cancellationToken = default);

    Task<PagedResult<FoundationRoleDto>> ListRolesAsync(RoleListFilter filter, CancellationToken cancellationToken = default);

    Task<FoundationRoleDto?> GetRoleAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FoundationRoleDto> CreateRoleAsync(CreateFoundationRoleRequest request, CancellationToken cancellationToken = default);

    Task<FoundationRoleDto?> UpdateRoleAsync(Guid id, UpdateFoundationRoleRequest request, CancellationToken cancellationToken = default);

    Task<bool> SoftDeleteRoleAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> RestoreRoleAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FoundationRoleDto?> SetRolePermissionsAsync(Guid id, SetRolePermissionsRequest request, CancellationToken cancellationToken = default);

    Task<PagedResult<FoundationCompanyDto>> ListCompaniesAsync(CompanyListFilter filter, CancellationToken cancellationToken = default);

    Task<FoundationCompanyDto?> GetCompanyAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FoundationCompanyDto> CreateCompanyAsync(CreateFoundationCompanyRequest request, CancellationToken cancellationToken = default);

    Task<FoundationCompanyDto?> UpdateCompanyAsync(Guid id, UpdateFoundationCompanyRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FoundationCompanyTreeNodeDto>> ListCompanyTreeAsync(CompanyTreeFilter filter, CancellationToken cancellationToken = default);

    Task<FoundationCompanyDto?> SetCompanyParentAsync(Guid id, SetFoundationCompanyParentRequest request, CancellationToken cancellationToken = default);

    Task<FoundationCompanyDto?> SetCompanyKindAsync(Guid id, SetFoundationCompanyKindRequest request, CancellationToken cancellationToken = default);

    Task<bool> SoftDeleteCompanyAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> RestoreCompanyAsync(Guid id, CancellationToken cancellationToken = default);

    Task<FoundationCompanyBranchLifecyclePreviewDto?> PreviewCompanyBranchLifecycleAsync(
        Guid id,
        FoundationCompanyBranchLifecycleOperation operation,
        CancellationToken cancellationToken = default);

    Task<FoundationCompanyBranchLifecycleResultDto?> ArchiveCompanyBranchAsync(
        Guid id,
        FoundationCompanyBranchLifecycleRequest request,
        CancellationToken cancellationToken = default);

    Task<FoundationCompanyBranchLifecycleResultDto?> RestoreCompanyBranchAsync(
        Guid id,
        FoundationCompanyBranchLifecycleRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FoundationPermissionDto>> ListPermissionsAsync(CancellationToken cancellationToken = default);

    Task<FoundationEffectivePermissionQueryResultDto> QueryEffectivePermissionsAsync(
        FoundationEffectivePermissionQueryRequest request,
        CancellationToken cancellationToken = default);
}

public interface IFoundationIdentityScaleSeedService
{
    Task<FoundationIdentityScaleSeedStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    Task<FoundationIdentityScaleSeedReport> SeedAsync(
        FoundationIdentityScaleSeedRequest request,
        CancellationToken cancellationToken = default);

    Task<FoundationIdentityScaleSeedReport> ResetReseedAsync(
        FoundationIdentityScaleResetReseedRequest request,
        CancellationToken cancellationToken = default);
}
