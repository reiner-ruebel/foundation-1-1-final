namespace Foundation.Dotnet.Application.Identity;

public sealed class FoundationIdentityOptions
{
    public const string SectionName = "Foundation:Identity";

    public bool Enabled { get; set; } = true;

    public FoundationIdentityJwtOptions Jwt { get; set; } = new();

    /// <summary>
    /// Server-owned normal authentication inactivity session policy.
    /// </summary>
    public FoundationIdentitySessionOptions Session { get; set; } = new();

    public FoundationIdentityPasswordOptions Password { get; set; } = new();

    public FoundationIdentityPasswordRecoveryOptions PasswordRecovery { get; set; } = new();

    public FoundationIdentityActivationOptions Activation { get; set; } = new();

    public FoundationIdentityAuthAbuseGuardOptions AuthAbuseGuard { get; set; } = new();

    /// <summary>
    /// Optional, separately keyed evidence collection. It has no authority over the
    /// authentication-abuse guard and remains inert without its dedicated secret.
    /// </summary>
    public FoundationAuthAbuseEvidenceOptions AuthAbuseEvidence { get; set; } = new();

    public FoundationIdentityLockoutOptions Lockout { get; set; } = new();

    public FoundationIdentityTwoFactorOptions TwoFactor { get; set; } = new();

    public FoundationIdentityRoleAssignmentOptions RoleAssignment { get; set; } = new();

    public FoundationUserCompanyAssignmentOptions UserCompanyAssignment { get; set; } = new();

    public FoundationIdentitySeedOptions Seed { get; set; } = new();

    public FoundationIdentityScaleSeedOptions ScaleSeed { get; set; } = new();
}

public sealed class FoundationIdentityRoleAssignmentOptions
{
    /// <summary>Host-selected roles that must be assigned without any other role.</summary>
    public List<string> ExclusiveRoleNames { get; set; } = [];
}

public sealed class FoundationIdentityJwtOptions
{
    public string Issuer { get; set; } = "Foundation";

    public string Audience { get; set; } = "Foundation";

    public string? SigningKey { get; set; }

    public int AccessTokenLifetimeMinutes { get; set; } = 30;

    public int RefreshTokenLifetimeDays { get; set; } = 14;

    /// <summary>Access-token cap for explicit host-approved client grants; independent of human inactivity.</summary>
    public int ClientAccessTokenLifetimeMinutes { get; set; } = 15;

    /// <summary>Enable only after all auth instances and the shared schema understand client purpose.</summary>
    public bool ClientGrantsEnabled { get; set; }
}

public sealed class FoundationIdentityPasswordOptions
{
    public int RequiredLength { get; set; } = 10;

    public int? UserRequiredLength { get; set; }

    public int? AdminRequiredLength { get; set; }

    /// <summary>
    /// Host-selected role names that require the stronger password policy. Foundation keeps
    /// the list generic so applications can opt in their own privileged roles.
    /// </summary>
    public List<string> StrongerPasswordRoleNames { get; set; } = ["Admin"];

    /// <summary>
    /// Lifetime of the one-purpose session issued after successful credentials (and 2FA)
    /// when a password change is mandatory.
    /// </summary>
    public int ForcedChangeSessionLifetimeMinutes { get; set; } = 10;

    public bool RequireDigit { get; set; } = true;

    public bool RequireLowercase { get; set; } = true;

    public bool RequireUppercase { get; set; } = true;

    public bool RequireNonAlphanumeric { get; set; }

    public string DisallowedCharacters { get; set; } = string.Empty;

    public int EffectiveUserRequiredLength => Math.Max(1, UserRequiredLength ?? RequiredLength);

    public int EffectiveAdminRequiredLength => Math.Max(EffectiveUserRequiredLength, AdminRequiredLength ?? EffectiveUserRequiredLength);
}

public sealed class FoundationIdentitySessionOptions
{
    /// <summary>Inactivity lifetime refreshed by a verified user-activity extension.</summary>
    public int UserLifetimeMinutes { get; set; } = 15;

    /// <summary>Inactivity lifetime for a user with any privileged role.</summary>
    public int PrivilegedLifetimeMinutes { get; set; } = 30;

    /// <summary>
    /// Host-selected privileged role names. Matching is case-insensitive so an
    /// application can keep its own role naming while Foundation owns the policy.
    /// </summary>
    public List<string> PrivilegedRoleNames { get; set; } = ["Admin", "Operator"];
}

public sealed class FoundationIdentityPasswordRecoveryOptions
{
    public bool Enabled { get; set; } = true;

    public int ResetTokenLifetimeMinutes { get; set; } = 60;

    public string PublicResetPasswordPath { get; set; } = "/reset-password";

    public string? PublicBaseUrl { get; set; }

    public bool AllowRequestPublicBaseUrl { get; set; }

    public bool AllowRequestReturnPath { get; set; } = true;

    public bool AllowRequestDerivedPublicBaseUrl { get; set; } = true;
}

public sealed class FoundationIdentityActivationOptions
{
    public bool Enabled { get; set; } = true;

    public int ActivationTokenLifetimeMinutes { get; set; } = 60;

    public string PublicActivateAccountPath { get; set; } = "/activate-account";

    public string? PublicBaseUrl { get; set; }

    public bool AllowRequestPublicBaseUrl { get; set; }

    public bool AllowRequestReturnPath { get; set; } = true;

    public bool AllowRequestDerivedPublicBaseUrl { get; set; } = true;
}

public sealed class FoundationIdentityAuthAbuseGuardOptions
{
    public bool Enabled { get; set; } = true;

    public int LoginWindowSeconds { get; set; } = 60;

    public int MaxFailedAttemptsPerIpPerWindow { get; set; } = 10;

    public int MaxFailedAttemptsPerUserPerWindow { get; set; } = 5;

    public int BlockDurationMinutes { get; set; } = 15;

    public bool ApplyToUnknownUsers { get; set; } = true;

    public bool ApplyToKnownUsers { get; set; } = true;

    public bool ApplyToTwoFactor { get; set; } = true;

    public int ReturnStatusCode { get; set; } = 429;

    public bool SuppressRepeatedAuditAfterBlocked { get; set; } = true;

    public int AuditSuppressionSummaryIntervalMinutes { get; set; } = 5;

    public string? DevelopmentIpOverrideHeader { get; set; } = "X-Foundation-Test-Remote-IP";

    public FoundationIdentityAuthAbusePhasePolicyOptions PasswordLogin { get; set; } = new();

    public FoundationIdentityAuthAbusePhasePolicyOptions TwoFactorLogin { get; set; } = new();

    public FoundationIdentityAuthAbusePhasePolicyOptions TwoFactorEnrollment { get; set; } = new();

    public FoundationIdentityAuthAbusePhasePolicyOptions TwoFactorReset { get; set; } = new();

    public FoundationIdentityAuthAbusePhasePolicyOptions AccountActivation { get; set; } = new();

    public bool HasValidPhasePolicies() =>
        PasswordLogin.HasValidValues() &&
        TwoFactorLogin.HasValidValues() &&
        TwoFactorEnrollment.HasValidValues() &&
        TwoFactorReset.HasValidValues() &&
        AccountActivation.HasValidValues();
}

public sealed class FoundationIdentityAuthAbusePhasePolicyOptions
{
    public bool? EnforceIpLimit { get; set; }

    public int? LoginWindowSeconds { get; set; }

    public int? MaxFailedAttemptsPerIpPerWindow { get; set; }

    public int? MaxFailedAttemptsPerUserPerWindow { get; set; }

    public int? BlockDurationMinutes { get; set; }

    public bool HasValidValues() =>
        (!LoginWindowSeconds.HasValue || LoginWindowSeconds > 0) &&
        (!MaxFailedAttemptsPerIpPerWindow.HasValue || MaxFailedAttemptsPerIpPerWindow > 0) &&
        (!MaxFailedAttemptsPerUserPerWindow.HasValue || MaxFailedAttemptsPerUserPerWindow > 0) &&
        (!BlockDurationMinutes.HasValue || BlockDurationMinutes > 0);
}

public sealed class FoundationIdentityLockoutOptions
{
    public bool AllowedForNewUsers { get; set; } = true;

    public int MaxFailedAccessAttempts { get; set; } = 5;

    public int DefaultLockoutMinutes { get; set; } = 15;
}

public sealed class FoundationIdentityTwoFactorOptions
{
    public bool RequireTwoFactorForUsers { get; set; } = true;

    public bool RequireForAllUsers
    {
        get => RequireTwoFactorForUsers;
        set => RequireTwoFactorForUsers = value;
    }

    public bool AllowDevelopmentBypass { get; set; } = true;

    public bool AllowProductionBypass { get; set; }

    public string DevelopmentBypassCode { get; set; } = "999999";

    public bool BypassForSeedAdmin { get; set; } = true;

    public bool AllowOptionalCurrentUserSetup { get; set; }

    public int TwoFactorSessionLifetimeMinutes { get; set; } = 5;

    public int EnrollmentSessionLifetimeSeconds { get; set; } = 120;

    public int VerificationCountdownSeconds { get; set; } = 120;

    public string TotpHashMode { get; set; } = "Sha512";

    public int TotpStepSeconds { get; set; } = 30;
}

public sealed class FoundationUserCompanyAssignmentOptions
{
    public int MinAssignedCompanies { get; set; }

    public int? MaxAssignedCompanies { get; set; }

    public bool RequireDefaultCompany { get; set; }

    public bool DefaultCompanyMustBeAssigned { get; set; } = true;

    public bool AllowSelfCompanyAssignment { get; set; }
}

public sealed class FoundationIdentitySeedOptions
{
    public bool Enabled { get; set; } = true;

    public string AdminEmail { get; set; } = "admin@example.com";

    public string AdminUserName { get; set; } = "admin";

    public string? AdminPassword { get; set; }

    public string AdminCompanyName { get; set; } = "Default";

    public bool CreateOperator { get; set; }

    public string OperatorEmail { get; set; } = "operator@example.com";

    public string OperatorUserName { get; set; } = "operator";

    public string? OperatorPassword { get; set; }

    public string OperatorCompanyName { get; set; } = "Default";

    public bool CreateTestUser { get; set; } = true;

    public string TestUserEmail { get; set; } = "test@example.com";

    public string TestUserName { get; set; } = "test";

    public string? TestUserPassword { get; set; }

    public string TestUserCompanyName { get; set; } = "Default";
}

public sealed class FoundationIdentityScaleSeedOptions
{
    public bool Enabled { get; set; }

    public string Profile { get; set; } = "admin-scale-v1";

    public int Seed { get; set; } = 17004;

    public int CompanyCount { get; set; } = 250;

    public int UserCount { get; set; } = 1200;

    public string? ScenarioPassword { get; set; }
}
