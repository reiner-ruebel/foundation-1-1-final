namespace Foundation.Dotnet.Application.Identity;

public static class FoundationPermissionNames
{
    public const string AuditView = "foundation.audit.view";
    public const string JobsView = "foundation.jobs.view";
    public const string JobsCancel = "foundation.jobs.cancel";
    public const string ArtifactsView = "foundation.artifacts.view";
    public const string ArtifactsDownload = "foundation.artifacts.download";
    public const string TablesQuery = "foundation.tables.query";
    public const string TablesImport = "foundation.tables.import";
    public const string CacheView = "foundation.cache.view";
    public const string CacheManage = "foundation.cache.manage";
    public const string ExternalApisTest = "foundation.externalApis.test";
    public const string SettingsReadOwn = "foundation.settings.readOwn";
    public const string SettingsUpdateOwn = "foundation.settings.updateOwn";
    public const string SettingsReadGlobal = "foundation.settings.readGlobal";
    public const string SettingsUpdateGlobal = "foundation.settings.updateGlobal";
    public const string IdentityView = "foundation.identity.view";
    public const string IdentityManage = "foundation.identity.manage";
    public const string DeliveryOutboxManage = "foundation.delivery.outbox.manage";
    public const string UsersView = "foundation.users.view";
    public const string UsersCreate = "foundation.users.create";
    public const string UsersInvite = "foundation.users.invite";
    public const string UsersUpdate = "foundation.users.update";
    public const string UsersDisable = "foundation.users.disable";
    public const string UsersRestore = "foundation.users.restore";
    public const string UsersUnlock = "foundation.users.unlock";
    public const string UsersResetTwoFactor = "foundation.users.resetTwoFactor";
    public const string UsersRequireTwoFactor = "foundation.users.requireTwoFactor";
    public const string UsersRequireTwoFactorAll = "foundation.users.requireTwoFactorAll";
    public const string UsersAssignRoles = "foundation.users.assignRoles";
    public const string UsersAssignCompanies = "foundation.users.assignCompanies";
    public const string UsersAssignPermissions = "foundation.users.assignPermissions";
    public const string RolesView = "foundation.roles.view";
    public const string RolesManage = "foundation.roles.manage";
    public const string CompaniesView = "foundation.companies.view";
    public const string CompaniesManage = "foundation.companies.manage";
    public const string PermissionsView = "foundation.permissions.view";
    public const string PermissionsManage = "foundation.permissions.manage";
    public const string IdentityAuditView = "foundation.identity.audit.view";
    public const string IdentityScaleSeedManage = "foundation.identity.scaleSeed.manage";

    public static readonly IReadOnlyList<PermissionDefinitionDto> Defaults =
    [
        new(AuditView, "View audit logs", "Audit", "Read Foundation HTTP audit logs."),
        new(JobsView, "View background jobs", "Background Jobs", "Read Foundation durable background jobs."),
        new(JobsCancel, "Cancel background jobs", "Background Jobs", "Cancel Foundation durable background jobs."),
        new(ArtifactsView, "View artifacts", "Artifacts", "List and inspect Foundation artifacts."),
        new(ArtifactsDownload, "Download artifacts", "Artifacts", "Download Foundation artifact content."),
        new(TablesQuery, "Query tables", "Table Queries", "Run Foundation table queries."),
        new(TablesImport, "Import tables", "Table Queries", "Import registered Foundation table data."),
        new(CacheView, "View cache", "Cache", "Read Foundation cache metadata."),
        new(CacheManage, "Manage cache", "Cache", "Invalidate Foundation cache entries."),
        new(ExternalApisTest, "Test external APIs", "External APIs", "Run configured Foundation external API diagnostics."),
        new(SettingsReadOwn, "Read own settings", "Settings", "Read own Foundation settings."),
        new(SettingsUpdateOwn, "Update own settings", "Settings", "Update own Foundation settings."),
        new(SettingsReadGlobal, "Read global settings", "Settings", "Read Foundation global app setting defaults."),
        new(SettingsUpdateGlobal, "Update global settings", "Settings", "Update Foundation global app setting defaults."),
        new(IdentityView, "View identity", "Identity", "Read Foundation identity/admin data."),
        new(IdentityManage, "Manage identity", "Identity", "Manage Foundation identity/admin data."),
        new(DeliveryOutboxManage, "Manage delivery outbox", "Identity", "Inspect local non-production Foundation delivery outbox messages."),
        new(UsersView, "View users", "Identity", "Read Foundation users."),
        new(UsersCreate, "Create users", "Identity", "Create Foundation users."),
        new(UsersInvite, "Invite users", "Identity", "Create, resend, and cancel Foundation user account invitations."),
        new(UsersUpdate, "Update users", "Identity", "Update Foundation user profiles and active state."),
        new(UsersDisable, "Disable users", "Identity", "Disable or soft-delete Foundation users."),
        new(UsersRestore, "Restore users", "Identity", "Restore disabled or soft-deleted Foundation users."),
        new(UsersUnlock, "Unlock users", "Identity", "Unlock Foundation users and reset failed-access count."),
        new(UsersResetTwoFactor, "Reset user 2FA", "Identity", "Reset authenticator two-factor setup for Foundation users."),
        new(UsersRequireTwoFactor, "Require user 2FA", "Identity", "Mark a Foundation user as required to enroll authenticator two-factor authentication."),
        new(UsersRequireTwoFactorAll, "Require all users 2FA", "Identity", "Mark eligible Foundation users as required to enroll authenticator two-factor authentication."),
        new(UsersAssignRoles, "Assign user roles", "Identity", "Replace Foundation user role assignments."),
        new(UsersAssignCompanies, "Assign user companies", "Identity", "Replace Foundation user company assignments."),
        new(UsersAssignPermissions, "Assign user permissions", "Identity", "Replace Foundation user permission overrides."),
        new(RolesView, "View roles", "Identity", "Read Foundation roles."),
        new(RolesManage, "Manage roles", "Identity", "Manage Foundation roles and role permissions."),
        new(CompaniesView, "View companies", "Identity", "Read Foundation companies."),
        new(CompaniesManage, "Manage companies", "Identity", "Manage Foundation companies."),
        new(PermissionsView, "View permissions", "Identity", "Read Foundation permission definitions."),
        new(PermissionsManage, "Manage permissions", "Identity", "Manage Foundation permission assignments."),
        new(IdentityAuditView, "View identity audit", "Identity", "Read Foundation semantic identity audit events."),
        new(IdentityScaleSeedManage, "Manage identity scale seed", "Identity", "Run and inspect the local admin-scale-v1 Foundation identity scale seed.")
    ];

    public static string? GetCompatibilityPermission(string permissionName) =>
        permissionName switch
        {
            UsersView or RolesView or CompaniesView or PermissionsView or IdentityAuditView => IdentityView,
            UsersCreate or UsersInvite or UsersUpdate or UsersDisable or UsersRestore or UsersUnlock or UsersResetTwoFactor
                or UsersRequireTwoFactor or UsersRequireTwoFactorAll
                or UsersAssignRoles or UsersAssignCompanies or UsersAssignPermissions
                or RolesManage or CompaniesManage or PermissionsManage or IdentityScaleSeedManage
                or DeliveryOutboxManage => IdentityManage,
            _ => null
        };
}
