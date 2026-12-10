using Foundation.Dotnet.Application.Exceptions;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class FoundationIdentityScaleSeedService(
    FoundationDbContext db,
    UserManager<FoundationUser> userManager,
    RoleManager<FoundationRole> roleManager,
    IOptions<FoundationIdentityOptions> options,
    IFoundationIdentityAdminService adminService,
    ILogger<FoundationIdentityScaleSeedService> logger) : IFoundationIdentityScaleSeedService
{
    private const string SupportedProfile = "admin-scale-v1";
    private const string UserNamePrefix = "scale.v1.";
    private const string EmailDomain = "admin-scale-v1.example.test";
    private const string CompanyExternalCodePrefix = "ADMIN-SCALE-V1-";
    private const string CompanyNamePrefix = "admin-scale-v1-company-";
    private const int MinimumCompanyCount = 12;

    private static readonly string[] RoleNames =
    [
        "Admin",
        "User",
        "Underwriter",
        "Manager",
        "DataManager",
        "Reporting",
        "Auditor"
    ];

    private static readonly ScenarioDefinition[] ScenarioDefinitions =
    [
        new("scale.v1.admin", "Scale Admin", "Admin", "active administrator", 1, ScenarioLifecycle.Active),
        new("scale.v1.user", "Scale User", "User", "active standard user", 2, ScenarioLifecycle.Active),
        new("scale.v1.underwriter.grandchild", "Scale Underwriter Grandchild", "Underwriter", "grandchild underwriter", 3, ScenarioLifecycle.Active),
        new("scale.v1.disabled", "Scale Disabled", "User", "disabled user", 2, ScenarioLifecycle.Disabled),
        new("scale.v1.locked", "Scale Locked", "User", "locked user", 2, ScenarioLifecycle.Locked),
        new("scale.v1.deleted", "Scale Deleted", "User", "soft-deleted user", 2, ScenarioLifecycle.Deleted),
        new("scale.v1.unconfirmed", "Scale Unconfirmed", "User", "email-unconfirmed user", 2, ScenarioLifecycle.EmailUnconfirmed),
        new("scale.v1.twofactor", "Scale Two Factor", "User", "two-factor-enabled user", 2, ScenarioLifecycle.TwoFactorEnabled),
        new("scale.v1.manager", "Scale Manager", "Manager", "identity manager", 1, ScenarioLifecycle.Active),
        new("scale.v1.reporting", "Scale Reporting", "Reporting", "reporting user", 3, ScenarioLifecycle.Active)
    ];

    public async Task<FoundationIdentityScaleSeedReport> SeedAsync(
        FoundationIdentityScaleSeedRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var context = ResolveSeedContext(request);
        var scenarioPassword = ResolveScenarioPassword();
        var resetCounts = new ResetCounts(0, 0);

        return await SeedCoreAsync(context, scenarioPassword, resetPerformed: false, resetCounts, cancellationToken);
    }

    public async Task<FoundationIdentityScaleSeedReport> ResetReseedAsync(
        FoundationIdentityScaleResetReseedRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!request.IsConfirmed())
        {
            throw ValidationProblem(
                $"Confirmation must equal '{FoundationIdentityScaleResetReseedRequest.RequiredConfirmation}'.");
        }

        var context = ResolveSeedContext(request);
        var scenarioPassword = ResolveScenarioPassword();
        var resetCounts = await ResetProfileDataAsync(cancellationToken);

        return await SeedCoreAsync(context, scenarioPassword, resetPerformed: true, resetCounts, cancellationToken);
    }

    public async Task<FoundationIdentityScaleSeedStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var retrievedAtUtc = DateTime.UtcNow;
        var identityOptions = options.Value;
        var scaleOptions = identityOptions.ScaleSeed;
        var isScenarioPasswordConfigured = !string.IsNullOrWhiteSpace(
            FoundationSecretResolver.Resolve(scaleOptions.ScenarioPassword));
        var warnings = BuildStatusWarnings(identityOptions, isScenarioPasswordConfigured).ToList();
        var snapshot = await LoadProfileSnapshotAsync(cancellationToken);
        var depthByCompanyId = ComputeDepths(snapshot.Companies);
        var companyById = snapshot.Companies.ToDictionary(company => company.Id);
        var now = DateTimeOffset.UtcNow;
        var scenarioAccounts = BuildScenarioReport(snapshot.Users, snapshot.UserCompanies, companyById, now);

        if (snapshot.Companies.Count == 0 && snapshot.Users.Count == 0)
        {
            warnings.Add("No admin-scale-v1 synthetic identity data is currently present.");
        }

        var lockedCount = snapshot.Users.Count(user => IsLocked(user, now));
        var invariants = BuildStatusInvariants(
            scaleOptions.CompanyCount,
            scaleOptions.UserCount,
            snapshot.Companies,
            snapshot.Users,
            snapshot.UserCompanies,
            depthByCompanyId,
            companyById,
            scenarioAccounts);

        return new FoundationIdentityScaleSeedStatus
        {
            Profile = SupportedProfile,
            IsFoundationIdentityEnabled = identityOptions.Enabled,
            IsScaleSeedEnabled = scaleOptions.Enabled &&
                                 string.Equals(scaleOptions.Profile, SupportedProfile, StringComparison.OrdinalIgnoreCase),
            IsScenarioPasswordConfigured = isScenarioPasswordConfigured,
            ConfiguredSeed = scaleOptions.Seed,
            ConfiguredCompanyCount = scaleOptions.CompanyCount,
            ConfiguredUserCount = scaleOptions.UserCount,
            MinimumCompanyCount = MinimumCompanyCount,
            ScenarioAccountCount = ScenarioDefinitions.Length,
            CurrentCompanyCount = snapshot.Companies.Count,
            CurrentUserCount = snapshot.Users.Count,
            CurrentRoleCount = snapshot.RoleCount,
            CompanyCounts = new FoundationIdentityScaleSeedCompanyCounts
            {
                Total = snapshot.Companies.Count,
                Root = snapshot.Companies.Count(company => company.ParentCompanyId is null),
                Child = snapshot.Companies.Count(company => depthByCompanyId.GetValueOrDefault(company.Id) == 1),
                GrandchildOrDeeper = snapshot.Companies.Count(company => depthByCompanyId.GetValueOrDefault(company.Id) >= 2),
                Active = snapshot.Companies.Count(company => company.IsActive && !company.IsDeleted),
                Inactive = snapshot.Companies.Count(company => !company.IsActive && !company.IsDeleted),
                Deleted = snapshot.Companies.Count(company => company.IsDeleted)
            },
            UserCounts = new FoundationIdentityScaleSeedUserCounts
            {
                Total = snapshot.Users.Count,
                Active = snapshot.Users.Count(user => user.IsActive && !user.IsDeleted),
                Disabled = snapshot.Users.Count(user => !user.IsActive && !user.IsDeleted),
                Locked = lockedCount,
                Deleted = snapshot.Users.Count(user => user.IsDeleted),
                EmailUnconfirmed = snapshot.Users.Count(user => !user.EmailConfirmed),
                TwoFactorEnabled = snapshot.Users.Count(user => user.TwoFactorEnabled),
                CompanyAssignments = snapshot.UserCompanies.Count
            },
            ScenarioAccounts = scenarioAccounts,
            Invariants = invariants,
            Warnings = warnings,
            RetrievedAtUtc = retrievedAtUtc
        };
    }

    private async Task<FoundationIdentityScaleSeedReport> SeedCoreAsync(
        SeedContext context,
        string scenarioPassword,
        bool resetPerformed,
        ResetCounts resetCounts,
        CancellationToken cancellationToken)
    {
        var startedAtUtc = DateTime.UtcNow;
        var warnings = new List<string>
        {
            "Bulk user-company assignments are written directly after invariant checks to keep the development scale profile practical.",
            "Synthetic lifecycle flags for disabled, locked, deleted, unconfirmed, and two-factor users are applied directly because no admin workflow exists for those bulk states."
        };

        await EnsurePermissionsAsync(cancellationToken);
        var roleMutation = await EnsureRolesAsync(cancellationToken);
        var companyMutation = await EnsureCompaniesAsync(context, cancellationToken);
        var userMutation = await EnsureUsersAsync(context, scenarioPassword, cancellationToken);

        var report = await BuildReportAsync(
            context,
            startedAtUtc,
            resetPerformed,
            resetCounts,
            roleMutation,
            companyMutation,
            userMutation,
            warnings,
            cancellationToken);

        if (report.Invariants.Any(invariant => !invariant.Passed))
        {
            throw new FoundationProblemException(
                StatusCodes.Status422UnprocessableEntity,
                "Scale identity seed invariant failed",
                "The admin-scale-v1 seed completed writes but failed one or more reconciliation invariants. Use the profile reset/reseed endpoint against a disposable local database.",
                "https://foundation.dotnet/problems/identity-scale-seed-invariant-failed",
                new Dictionary<string, object?>
                {
                    ["profile"] = context.Profile,
                    ["failedInvariants"] = report.Invariants.Where(invariant => !invariant.Passed).Select(invariant => invariant.Name).ToArray()
                });
        }

        return report;
    }

    private SeedContext ResolveSeedContext(FoundationIdentityScaleSeedRequest request)
    {
        var identityOptions = options.Value;
        var scaleOptions = identityOptions.ScaleSeed;
        var profile = string.IsNullOrWhiteSpace(request.Profile)
            ? scaleOptions.Profile
            : request.Profile.Trim();

        if (!identityOptions.Enabled)
        {
            throw ValidationProblem("Foundation Identity must be enabled before admin-scale-v1 can be seeded.");
        }

        if (!scaleOptions.Enabled)
        {
            throw ValidationProblem("Foundation:Identity:ScaleSeed:Enabled must be true before admin-scale-v1 can be seeded.");
        }

        if (!string.Equals(profile, SupportedProfile, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(scaleOptions.Profile, SupportedProfile, StringComparison.OrdinalIgnoreCase))
        {
            throw ValidationProblem($"Only the '{SupportedProfile}' scale seed profile is supported.");
        }

        var seed = request.Seed ?? scaleOptions.Seed;
        var companyCount = request.CompanyCount ?? scaleOptions.CompanyCount;
        var userCount = request.UserCount ?? scaleOptions.UserCount;

        if (companyCount < MinimumCompanyCount)
        {
            throw ValidationProblem($"CompanyCount must be at least {MinimumCompanyCount} for the admin-scale-v1 hierarchy.");
        }

        if (userCount < ScenarioDefinitions.Length)
        {
            throw ValidationProblem($"UserCount must be at least {ScenarioDefinitions.Length} so all admin-scale-v1 scenario accounts can be created.");
        }

        return new SeedContext(SupportedProfile, seed, companyCount, userCount);
    }

    private string ResolveScenarioPassword()
    {
        var scenarioPassword = FoundationSecretResolver.Resolve(options.Value.ScaleSeed.ScenarioPassword);
        if (string.IsNullOrWhiteSpace(scenarioPassword))
        {
            throw ValidationProblem("Foundation:Identity:ScaleSeed:ScenarioPassword must be configured for admin-scale-v1 scenario accounts.");
        }

        FoundationPasswordPolicy.ThrowIfInvalid(
            scenarioPassword,
            isAdmin: true,
            options.Value.Password);

        return scenarioPassword;
    }

    private static IEnumerable<string> BuildStatusWarnings(
        FoundationIdentityOptions identityOptions,
        bool isScenarioPasswordConfigured)
    {
        if (!identityOptions.Enabled)
        {
            yield return "Foundation Identity is disabled.";
        }

        if (!identityOptions.ScaleSeed.Enabled)
        {
            yield return "Foundation:Identity:ScaleSeed:Enabled is false.";
        }

        if (!string.Equals(identityOptions.ScaleSeed.Profile, SupportedProfile, StringComparison.OrdinalIgnoreCase))
        {
            yield return $"Only the '{SupportedProfile}' scale seed profile is supported.";
        }

        if (identityOptions.ScaleSeed.CompanyCount < MinimumCompanyCount)
        {
            yield return $"Foundation:Identity:ScaleSeed:CompanyCount is below the {MinimumCompanyCount} minimum.";
        }

        if (identityOptions.ScaleSeed.UserCount < ScenarioDefinitions.Length)
        {
            yield return $"Foundation:Identity:ScaleSeed:UserCount is below the {ScenarioDefinitions.Length} scenario-account minimum.";
        }

        if (!isScenarioPasswordConfigured)
        {
            yield return "Foundation:Identity:ScaleSeed:ScenarioPassword is not configured.";
        }
    }

    private async Task EnsurePermissionsAsync(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        foreach (var definition in FoundationPermissionNames.Defaults)
        {
            if (await db.Permissions.AnyAsync(item => item.Name == definition.Name, cancellationToken))
            {
                continue;
            }

            db.Permissions.Add(new FoundationPermission
            {
                Id = Guid.NewGuid(),
                Name = definition.Name,
                DisplayName = definition.DisplayName,
                Description = definition.Description,
                Group = definition.Group,
                IsSystemPermission = true,
                CreatedAtUtc = now
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<RoleMutation> EnsureRolesAsync(CancellationToken cancellationToken)
    {
        var created = 0;
        var updated = 0;
        var skipped = 0;
        var now = DateTime.UtcNow;

        foreach (var roleName in RoleNames)
        {
            var role = await roleManager.FindByNameAsync(roleName);
            if (role is null)
            {
                role = new FoundationRole
                {
                    Id = Guid.NewGuid(),
                    Name = roleName,
                    Description = CreateRoleDescription(roleName),
                    IsSystemRole = IsSystemRole(roleName),
                    IsActive = true,
                    CreatedAtUtc = now
                };

                ThrowIfFailed(await roleManager.CreateAsync(role), $"create role {roleName}");
                created++;
                continue;
            }

            if (!role.IsActive || role.IsDeleted)
            {
                role.IsActive = true;
                role.IsDeleted = false;
                role.DeletedAtUtc = null;
                role.UpdatedAtUtc = now;
                ThrowIfFailed(await roleManager.UpdateAsync(role), $"reactivate role {roleName}");
                updated++;
                continue;
            }

            skipped++;
        }

        var permissionAssignmentsCreated = await EnsureRolePermissionsAsync(cancellationToken);
        return new RoleMutation(created, updated, skipped, permissionAssignmentsCreated);
    }

    private async Task<int> EnsureRolePermissionsAsync(CancellationToken cancellationToken)
    {
        var roles = await db.Roles
            .Where(role => role.Name != null && RoleNames.Contains(role.Name))
            .ToDictionaryAsync(role => role.Name!, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var permissions = await db.Permissions
            .Where(permission => permission.IsActive && !permission.IsDeleted)
            .ToDictionaryAsync(permission => permission.Name, StringComparer.OrdinalIgnoreCase, cancellationToken);

        var created = 0;
        var now = DateTime.UtcNow;
        foreach (var roleName in RoleNames)
        {
            if (!roles.TryGetValue(roleName, out var role))
            {
                continue;
            }

            var permissionNames = GetPermissionNamesForRole(roleName, permissions.Keys);
            var permissionIds = permissionNames
                .Where(permissions.ContainsKey)
                .Select(permissionName => permissions[permissionName].Id)
                .Distinct()
                .ToArray();
            var existingPermissionIds = await db.RolePermissions
                .Where(rolePermission => rolePermission.RoleId == role.Id)
                .Select(rolePermission => rolePermission.PermissionId)
                .ToListAsync(cancellationToken);

            foreach (var permissionId in permissionIds.Except(existingPermissionIds))
            {
                db.RolePermissions.Add(new FoundationRolePermission
                {
                    RoleId = role.Id,
                    PermissionId = permissionId,
                    CreatedAtUtc = now
                });
                created++;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return created;
    }

    private async Task<CompanyMutation> EnsureCompaniesAsync(
        SeedContext context,
        CancellationToken cancellationToken)
    {
        var definitions = BuildCompanyDefinitions(context.CompanyCount, context.Seed);
        var byExternalCode = await db.Companies
            .Where(company => company.ExternalCode != null && company.ExternalCode.StartsWith(CompanyExternalCodePrefix))
            .ToDictionaryAsync(company => company.ExternalCode!, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var idsByIndex = new Dictionary<int, Guid>();
        var created = 0;
        var updated = 0;
        var skipped = 0;

        foreach (var definition in definitions)
        {
            Guid? parentCompanyId = definition.ParentIndex is null
                ? null
                : idsByIndex[definition.ParentIndex.Value];
            if (byExternalCode.TryGetValue(definition.ExternalCode, out var company))
            {
                idsByIndex[definition.Index] = company.Id;
                if (ApplyCompanyDefinition(company, definition, parentCompanyId))
                {
                    updated++;
                }
                else
                {
                    skipped++;
                }

                continue;
            }

            var createdCompany = await adminService.CreateCompanyAsync(
                new CreateFoundationCompanyRequest
                {
                    Name = definition.Name,
                    DisplayName = definition.DisplayName,
                    ExternalCode = definition.ExternalCode,
                    ParentCompanyId = parentCompanyId,
                    IsActive = definition.IsDeleted ? true : definition.IsActive
                },
                cancellationToken);
            idsByIndex[definition.Index] = createdCompany.Id;
            created++;
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var definition in definitions.Where(definition => definition.IsDeleted))
        {
            var companyId = idsByIndex[definition.Index];
            var company = await db.Companies.FirstAsync(item => item.Id == companyId, cancellationToken);
            if (company.IsDeleted)
            {
                continue;
            }

            if (!await adminService.SoftDeleteCompanyAsync(companyId, cancellationToken))
            {
                throw ValidationProblem($"Could not soft-delete synthetic company '{definition.Name}'.");
            }

            updated++;
        }

        return new CompanyMutation(created, updated, skipped);
    }

    private static bool ApplyCompanyDefinition(
        FoundationCompany company,
        CompanyDefinition definition,
        Guid? parentCompanyId)
    {
        var changed = false;

        if (!string.Equals(company.Name, definition.Name, StringComparison.Ordinal))
        {
            company.Name = definition.Name;
            changed = true;
        }

        if (!string.Equals(company.DisplayName, definition.DisplayName, StringComparison.Ordinal))
        {
            company.DisplayName = definition.DisplayName;
            changed = true;
        }

        if (!string.Equals(company.ExternalCode, definition.ExternalCode, StringComparison.Ordinal))
        {
            company.ExternalCode = definition.ExternalCode;
            changed = true;
        }

        if (company.ParentCompanyId != parentCompanyId)
        {
            company.ParentCompanyId = parentCompanyId;
            changed = true;
        }

        var expectedActive = definition.IsDeleted ? false : definition.IsActive;
        if (company.IsActive != expectedActive)
        {
            company.IsActive = expectedActive;
            changed = true;
        }

        if (definition.IsDeleted && !company.IsDeleted)
        {
            company.IsDeleted = true;
            company.DeletedAtUtc = DateTime.UtcNow;
            changed = true;
        }
        else if (!definition.IsDeleted && company.IsDeleted)
        {
            company.IsDeleted = false;
            company.DeletedAtUtc = null;
            changed = true;
        }

        if (changed)
        {
            company.UpdatedAtUtc = DateTime.UtcNow;
            company.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        }

        return changed;
    }

    private async Task<UserMutation> EnsureUsersAsync(
        SeedContext context,
        string scenarioPassword,
        CancellationToken cancellationToken)
    {
        var companies = await LoadProfileCompaniesByIndexAsync(cancellationToken);
        var assignableCompanies = companies.Values
            .Where(company => company.IsActive && !company.IsDeleted)
            .OrderBy(company => company.ExternalCode)
            .ToArray();
        if (assignableCompanies.Length == 0)
        {
            throw ValidationProblem("The admin-scale-v1 profile has no active companies available for user assignment.");
        }

        var definitions = BuildUserDefinitions(context.UserCount, context.Seed, companies, assignableCompanies);
        var created = 0;
        var updated = 0;
        var skipped = 0;
        var roleAssignments = 0;

        foreach (var definition in definitions)
        {
            var password = definition.IsScenario
                ? scenarioPassword
                : CreateBulkPassword(context.Seed, definition.Ordinal);
            var user = await userManager.FindByNameAsync(definition.UserName)
                ?? await db.Users.FirstOrDefaultAsync(item => item.Email == definition.Email, cancellationToken);
            var userCreated = false;

            if (user is null)
            {
                FoundationPasswordPolicy.ThrowIfInvalid(
                    password,
                    definition.Roles.Contains("Admin", StringComparer.OrdinalIgnoreCase),
                    options.Value.Password);

                user = new FoundationUser
                {
                    Id = Guid.NewGuid(),
                    UserName = definition.UserName,
                    Email = definition.Email,
                    DisplayName = definition.DisplayName,
                    FirstName = definition.FirstName,
                    LastName = definition.LastName,
                    DefaultCompanyId = definition.Company.Id,
                    EmailConfirmed = definition.EmailConfirmed,
                    IsActive = definition.IsActive,
                    IsDeleted = definition.IsDeleted,
                    DeletedAtUtc = definition.IsDeleted ? DateTime.UtcNow : null,
                    LockoutEnabled = true,
                    LockoutEnd = definition.LockoutEnd,
                    AccessFailedCount = definition.AccessFailedCount,
                    TwoFactorEnabled = definition.TwoFactorEnabled,
                    CreatedAtUtc = DateTime.UtcNow
                };

                ThrowIfFailed(await userManager.CreateAsync(user, password), $"create user {definition.UserName}");
                created++;
                userCreated = true;
            }
            else if (!IsProfileUser(user))
            {
                throw ValidationProblem($"User '{definition.UserName}' already exists and is not marked as admin-scale-v1 synthetic data.");
            }

            var userChanged = ApplyUserDefinition(user, definition);
            var existingRoles = await userManager.GetRolesAsync(user);
            foreach (var role in definition.Roles.Except(existingRoles, StringComparer.OrdinalIgnoreCase))
            {
                ThrowIfFailed(await userManager.AddToRoleAsync(user, role), $"assign role {role} to {definition.UserName}");
                roleAssignments++;
            }

            var assignmentChanged = await ReplaceProfileUserCompanyAsync(user, definition.Company.Id, cancellationToken);
            if (userChanged)
            {
                ThrowIfFailed(await userManager.UpdateAsync(user), $"update user {definition.UserName}");
            }

            await db.SaveChangesAsync(cancellationToken);

            if (!userCreated && (userChanged || assignmentChanged))
            {
                updated++;
            }
            else if (!userCreated)
            {
                skipped++;
            }
        }

        return new UserMutation(created, updated, skipped, roleAssignments);
    }

    private async Task<Dictionary<int, FoundationCompany>> LoadProfileCompaniesByIndexAsync(CancellationToken cancellationToken)
    {
        var companies = await db.Companies
            .Where(company => company.ExternalCode != null && company.ExternalCode.StartsWith(CompanyExternalCodePrefix))
            .ToListAsync(cancellationToken);

        return companies
            .Select(company => new { Company = company, Index = TryParseCompanyIndex(company.ExternalCode) })
            .Where(item => item.Index is not null)
            .ToDictionary(item => item.Index!.Value, item => item.Company);
    }

    private static bool ApplyUserDefinition(FoundationUser user, UserDefinition definition)
    {
        var changed = false;

        if (!string.Equals(user.DisplayName, definition.DisplayName, StringComparison.Ordinal))
        {
            user.DisplayName = definition.DisplayName;
            changed = true;
        }

        if (!string.Equals(user.FirstName, definition.FirstName, StringComparison.Ordinal))
        {
            user.FirstName = definition.FirstName;
            changed = true;
        }

        if (!string.Equals(user.LastName, definition.LastName, StringComparison.Ordinal))
        {
            user.LastName = definition.LastName;
            changed = true;
        }

        if (!string.Equals(user.Email, definition.Email, StringComparison.Ordinal))
        {
            user.Email = definition.Email;
            changed = true;
        }

        if (!string.Equals(user.UserName, definition.UserName, StringComparison.Ordinal))
        {
            user.UserName = definition.UserName;
            changed = true;
        }

        if (user.DefaultCompanyId != definition.Company.Id)
        {
            user.DefaultCompanyId = definition.Company.Id;
            changed = true;
        }

        if (user.EmailConfirmed != definition.EmailConfirmed)
        {
            user.EmailConfirmed = definition.EmailConfirmed;
            changed = true;
        }

        if (user.IsActive != definition.IsActive)
        {
            user.IsActive = definition.IsActive;
            changed = true;
        }

        if (user.IsDeleted != definition.IsDeleted)
        {
            user.IsDeleted = definition.IsDeleted;
            user.DeletedAtUtc = definition.IsDeleted ? DateTime.UtcNow : null;
            changed = true;
        }

        if (user.LockoutEnd != definition.LockoutEnd)
        {
            user.LockoutEnd = definition.LockoutEnd;
            changed = true;
        }

        if (user.AccessFailedCount != definition.AccessFailedCount)
        {
            user.AccessFailedCount = definition.AccessFailedCount;
            changed = true;
        }

        if (user.TwoFactorEnabled != definition.TwoFactorEnabled)
        {
            user.TwoFactorEnabled = definition.TwoFactorEnabled;
            changed = true;
        }

        if (changed)
        {
            user.UpdatedAtUtc = DateTime.UtcNow;
        }

        return changed;
    }

    private async Task<bool> ReplaceProfileUserCompanyAsync(
        FoundationUser user,
        Guid companyId,
        CancellationToken cancellationToken)
    {
        var existing = await db.UserCompanies
            .Where(item => item.UserId == user.Id)
            .ToListAsync(cancellationToken);
        if (existing.Count == 1 &&
            existing[0].CompanyId == companyId &&
            existing[0].IsDefault &&
            user.DefaultCompanyId == companyId)
        {
            return false;
        }

        db.UserCompanies.RemoveRange(existing);
        db.UserCompanies.Add(new FoundationUserCompany
        {
            UserId = user.Id,
            CompanyId = companyId,
            IsDefault = true,
            CreatedAtUtc = DateTime.UtcNow
        });
        user.DefaultCompanyId = companyId;
        return true;
    }

    private async Task<ResetCounts> ResetProfileDataAsync(CancellationToken cancellationToken)
    {
        var users = await db.Users
            .Where(user =>
                (user.UserName != null && user.UserName.StartsWith(UserNamePrefix)) ||
                (user.Email != null && user.Email.EndsWith("@" + EmailDomain)))
            .ToListAsync(cancellationToken);
        var userIds = users.Select(user => user.Id).ToArray();

        if (userIds.Length > 0)
        {
            db.UserCompanies.RemoveRange(db.UserCompanies.Where(item => userIds.Contains(item.UserId)));
            db.UserRoles.RemoveRange(db.UserRoles.Where(item => userIds.Contains(item.UserId)));
            db.UserPermissions.RemoveRange(db.UserPermissions.Where(item => userIds.Contains(item.UserId)));
            db.RefreshTokens.RemoveRange(db.RefreshTokens.Where(item => userIds.Contains(item.UserId)));
            db.UserClaims.RemoveRange(db.UserClaims.Where(item => userIds.Contains(item.UserId)));
            db.UserLogins.RemoveRange(db.UserLogins.Where(item => userIds.Contains(item.UserId)));
            db.UserTokens.RemoveRange(db.UserTokens.Where(item => userIds.Contains(item.UserId)));
            db.Users.RemoveRange(users);
            await db.SaveChangesAsync(cancellationToken);
        }

        var deletedCompanies = await DeleteProfileCompaniesAsync(cancellationToken);
        return new ResetCounts(users.Count, deletedCompanies);
    }

    private async Task<int> DeleteProfileCompaniesAsync(CancellationToken cancellationToken)
    {
        var profileCompanyIds = await db.Companies
            .Where(company => company.ExternalCode != null && company.ExternalCode.StartsWith(CompanyExternalCodePrefix))
            .Select(company => company.Id)
            .ToListAsync(cancellationToken);
        if (profileCompanyIds.Count == 0)
        {
            return 0;
        }

        var protectedCompanyIds = await db.UserCompanies
            .Where(item => profileCompanyIds.Contains(item.CompanyId))
            .Select(item => item.CompanyId)
            .Distinct()
            .ToListAsync(cancellationToken);
        protectedCompanyIds.AddRange(await db.Users
            .Where(user => user.DefaultCompanyId != null && profileCompanyIds.Contains(user.DefaultCompanyId.Value))
            .Select(user => user.DefaultCompanyId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken));
        var protectedSet = protectedCompanyIds.ToHashSet();
        var deleted = 0;

        while (true)
        {
            var remainingProfileCompanies = await db.Companies
                .Where(company => profileCompanyIds.Contains(company.Id))
                .Select(company => company.Id)
                .ToListAsync(cancellationToken);
            if (remainingProfileCompanies.Count == 0)
            {
                return deleted;
            }

            var remainingSet = remainingProfileCompanies.ToHashSet();
            var childParentIds = await db.Companies
                .Where(company => company.ParentCompanyId != null && remainingSet.Contains(company.ParentCompanyId.Value))
                .Select(company => company.ParentCompanyId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken);
            var childParentSet = childParentIds.ToHashSet();
            var removableIds = remainingProfileCompanies
                .Where(companyId => !protectedSet.Contains(companyId) && !childParentSet.Contains(companyId))
                .ToArray();

            if (removableIds.Length == 0)
            {
                logger.LogWarning(
                    "admin-scale-v1 reset left {CompanyCount} marked companies because they still have manual references or child companies.",
                    remainingProfileCompanies.Count);
                return deleted;
            }

            db.CompanyMetadataValues.RemoveRange(db.CompanyMetadataValues.Where(value => removableIds.Contains(value.CompanyId)));
            db.Companies.RemoveRange(db.Companies.Where(company => removableIds.Contains(company.Id)));
            deleted += removableIds.Length;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<ProfileSnapshot> LoadProfileSnapshotAsync(CancellationToken cancellationToken)
    {
        var companies = await db.Companies.AsNoTracking()
            .Where(company => company.ExternalCode != null && company.ExternalCode.StartsWith(CompanyExternalCodePrefix))
            .ToListAsync(cancellationToken);
        var users = await db.Users.AsNoTracking()
            .Where(user =>
                (user.UserName != null && user.UserName.StartsWith(UserNamePrefix)) ||
                (user.Email != null && user.Email.EndsWith("@" + EmailDomain)))
            .ToListAsync(cancellationToken);
        var userIds = users.Select(user => user.Id).ToArray();
        var userCompanies = await db.UserCompanies.AsNoTracking()
            .Where(item => userIds.Contains(item.UserId))
            .ToListAsync(cancellationToken);
        var roleIds = await db.Roles.AsNoTracking()
            .Where(role => role.Name != null && RoleNames.Contains(role.Name))
            .Select(role => role.Id)
            .ToArrayAsync(cancellationToken);
        var userRoleAssignments = await db.UserRoles.AsNoTracking()
            .Where(item => userIds.Contains(item.UserId) && roleIds.Contains(item.RoleId))
            .CountAsync(cancellationToken);

        return new ProfileSnapshot(companies, users, userCompanies, roleIds.Length, userRoleAssignments);
    }

    private async Task<FoundationIdentityScaleSeedReport> BuildReportAsync(
        SeedContext context,
        DateTime startedAtUtc,
        bool resetPerformed,
        ResetCounts resetCounts,
        RoleMutation roleMutation,
        CompanyMutation companyMutation,
        UserMutation userMutation,
        IReadOnlyList<string> warnings,
        CancellationToken cancellationToken)
    {
        var completedAtUtc = DateTime.UtcNow;
        var snapshot = await LoadProfileSnapshotAsync(cancellationToken);
        var depthByCompanyId = ComputeDepths(snapshot.Companies);
        var now = DateTimeOffset.UtcNow;
        var companyById = snapshot.Companies.ToDictionary(company => company.Id);
        var scenarioAccounts = BuildScenarioReport(snapshot.Users, snapshot.UserCompanies, companyById, now);
        var invariants = BuildInvariants(
            context,
            snapshot.Companies,
            snapshot.Users,
            snapshot.UserCompanies,
            depthByCompanyId,
            companyById,
            scenarioAccounts,
            now);
        var lockedCount = snapshot.Users.Count(user => IsLocked(user, now));
        var report = new FoundationIdentityScaleSeedReport
        {
            Profile = context.Profile,
            Seed = context.Seed,
            RequestedCompanyCount = context.CompanyCount,
            RequestedUserCount = context.UserCount,
            StartedAtUtc = startedAtUtc,
            CompletedAtUtc = completedAtUtc,
            ResetPerformed = resetPerformed,
            Succeeded = invariants.All(invariant => invariant.Passed),
            Companies = new FoundationIdentityScaleSeedEntityCounts
            {
                Created = companyMutation.Created,
                Updated = companyMutation.Updated,
                Skipped = companyMutation.Skipped,
                Deleted = resetCounts.CompaniesDeleted
            },
            Users = new FoundationIdentityScaleSeedEntityCounts
            {
                Created = userMutation.Created,
                Updated = userMutation.Updated,
                Skipped = userMutation.Skipped,
                Deleted = resetCounts.UsersDeleted
            },
            Roles = new FoundationIdentityScaleSeedRoleCounts
            {
                Total = snapshot.RoleCount,
                Created = roleMutation.Created,
                Updated = roleMutation.Updated,
                Skipped = roleMutation.Skipped,
                PermissionAssignmentsCreated = roleMutation.PermissionAssignmentsCreated,
                UserRoleAssignments = snapshot.UserRoleAssignments
            },
            CompanyCounts = new FoundationIdentityScaleSeedCompanyCounts
            {
                Total = snapshot.Companies.Count,
                Root = snapshot.Companies.Count(company => company.ParentCompanyId is null),
                Child = snapshot.Companies.Count(company => depthByCompanyId.GetValueOrDefault(company.Id) == 1),
                GrandchildOrDeeper = snapshot.Companies.Count(company => depthByCompanyId.GetValueOrDefault(company.Id) >= 2),
                Active = snapshot.Companies.Count(company => company.IsActive && !company.IsDeleted),
                Inactive = snapshot.Companies.Count(company => !company.IsActive && !company.IsDeleted),
                Deleted = snapshot.Companies.Count(company => company.IsDeleted)
            },
            UserCounts = new FoundationIdentityScaleSeedUserCounts
            {
                Total = snapshot.Users.Count,
                Active = snapshot.Users.Count(user => user.IsActive && !user.IsDeleted),
                Disabled = snapshot.Users.Count(user => !user.IsActive && !user.IsDeleted),
                Locked = lockedCount,
                Deleted = snapshot.Users.Count(user => user.IsDeleted),
                EmailUnconfirmed = snapshot.Users.Count(user => !user.EmailConfirmed),
                TwoFactorEnabled = snapshot.Users.Count(user => user.TwoFactorEnabled),
                CompanyAssignments = snapshot.UserCompanies.Count
            },
            ScenarioAccounts = scenarioAccounts,
            Warnings = warnings,
            Invariants = invariants
        };

        return report;
    }

    private static IReadOnlyList<FoundationIdentityScaleSeedScenarioAccountReport> BuildScenarioReport(
        IReadOnlyList<FoundationUser> users,
        IReadOnlyList<FoundationUserCompany> userCompanies,
        IReadOnlyDictionary<Guid, FoundationCompany> companyById,
        DateTimeOffset now)
    {
        var userByName = users
            .Where(user => user.UserName is not null)
            .ToDictionary(user => user.UserName!, StringComparer.OrdinalIgnoreCase);
        var assignmentByUserId = userCompanies
            .Where(assignment => assignment.IsDefault)
            .GroupBy(assignment => assignment.UserId)
            .ToDictionary(group => group.Key, group => group.First());
        var accounts = new List<FoundationIdentityScaleSeedScenarioAccountReport>();

        foreach (var scenario in ScenarioDefinitions)
        {
            if (!userByName.TryGetValue(scenario.UserName, out var user))
            {
                continue;
            }

            var companyName = assignmentByUserId.TryGetValue(user.Id, out var assignment) &&
                              companyById.TryGetValue(assignment.CompanyId, out var company)
                ? company.DisplayName ?? company.Name
                : string.Empty;

            accounts.Add(new FoundationIdentityScaleSeedScenarioAccountReport(
                user.UserName ?? scenario.UserName,
                user.Email ?? string.Empty,
                scenario.Role,
                companyName,
                ResolveLifecycleStatus(user, now),
                user.IsActive,
                user.IsDeleted,
                IsLocked(user, now)));
        }

        return accounts;
    }

    private static IReadOnlyList<FoundationIdentityScaleSeedInvariantResult> BuildInvariants(
        SeedContext context,
        IReadOnlyList<FoundationCompany> companies,
        IReadOnlyList<FoundationUser> users,
        IReadOnlyList<FoundationUserCompany> userCompanies,
        IReadOnlyDictionary<Guid, int> depthByCompanyId,
        IReadOnlyDictionary<Guid, FoundationCompany> companyById,
        IReadOnlyList<FoundationIdentityScaleSeedScenarioAccountReport> scenarioAccounts,
        DateTimeOffset now)
    {
        var results = new List<FoundationIdentityScaleSeedInvariantResult>();
        var assignmentsByUserId = userCompanies.GroupBy(assignment => assignment.UserId).ToDictionary(group => group.Key, group => group.ToArray());
        var grandchildCompanyIds = depthByCompanyId.Where(item => item.Value >= 2).Select(item => item.Key).ToHashSet();
        var activeUsersOnUnavailableCompany = userCompanies
            .Join(users.Where(user => user.IsActive && !user.IsDeleted), assignment => assignment.UserId, user => user.Id, (assignment, user) => new { assignment, user })
            .Any(item => companyById.TryGetValue(item.assignment.CompanyId, out var company) && (!company.IsActive || company.IsDeleted));
        var invalidAssignments = users
            .Where(user =>
            {
                if (!assignmentsByUserId.TryGetValue(user.Id, out var assignments) || assignments.Length != 1)
                {
                    return true;
                }

                return user.DefaultCompanyId != assignments[0].CompanyId || !assignments[0].IsDefault;
            })
            .Count();
        var orphanAssignments = userCompanies.Count(assignment => !companyById.ContainsKey(assignment.CompanyId));
        var missingProfileParents = companies.Count(company => company.ParentCompanyId is not null && !companyById.ContainsKey(company.ParentCompanyId.Value));
        var lifecycleCounts = new
        {
            Active = users.Count(user => user.IsActive && !user.IsDeleted),
            Disabled = users.Count(user => !user.IsActive && !user.IsDeleted),
            Locked = users.Count(user => IsLocked(user, now)),
            Deleted = users.Count(user => user.IsDeleted),
            Unconfirmed = users.Count(user => !user.EmailConfirmed),
            TwoFactor = users.Count(user => user.TwoFactorEnabled)
        };

        AddInvariant(results, "company-count", context.CompanyCount, companies.Count);
        AddInvariant(results, "user-count", context.UserCount, users.Count);
        AddInvariant(results, "three-level-branch", "at least one grandchild company", grandchildCompanyIds.Count);
        AddInvariant(
            results,
            "grandchild-has-user",
            "at least one assigned user on a grandchild company",
            userCompanies.Any(assignment => grandchildCompanyIds.Contains(assignment.CompanyId)));
        AddInvariant(results, "one-default-company-per-user", 0, invalidAssignments);
        AddInvariant(results, "active-users-not-on-unavailable-companies", false, activeUsersOnUnavailableCompany);
        AddInvariant(results, "profile-user-company-orphans", 0, orphanAssignments);
        AddInvariant(results, "profile-company-tree-parent-consistency", 0, missingProfileParents);
        AddInvariant(results, "scenario-account-count", ScenarioDefinitions.Length, scenarioAccounts.Count);
        AddInvariant(results, "lifecycle-active-count", "non-zero", lifecycleCounts.Active);
        AddInvariant(results, "lifecycle-disabled-count", "non-zero", lifecycleCounts.Disabled);
        AddInvariant(results, "lifecycle-locked-count", "non-zero", lifecycleCounts.Locked);
        AddInvariant(results, "lifecycle-deleted-count", "non-zero", lifecycleCounts.Deleted);
        AddInvariant(results, "lifecycle-unconfirmed-count", "non-zero", lifecycleCounts.Unconfirmed);
        AddInvariant(results, "lifecycle-two-factor-count", "non-zero", lifecycleCounts.TwoFactor);
        results.Add(new FoundationIdentityScaleSeedInvariantResult(
            "report-contains-no-credential-fields",
            true,
            "no credential material",
            "credential fields omitted"));

        return results;
    }

    private static IReadOnlyList<FoundationIdentityScaleSeedInvariantResult> BuildStatusInvariants(
        int configuredCompanyCount,
        int configuredUserCount,
        IReadOnlyList<FoundationCompany> companies,
        IReadOnlyList<FoundationUser> users,
        IReadOnlyList<FoundationUserCompany> userCompanies,
        IReadOnlyDictionary<Guid, int> depthByCompanyId,
        IReadOnlyDictionary<Guid, FoundationCompany> companyById,
        IReadOnlyList<FoundationIdentityScaleSeedScenarioAccountReport> scenarioAccounts)
    {
        var results = new List<FoundationIdentityScaleSeedInvariantResult>();
        var assignmentsByUserId = userCompanies
            .GroupBy(assignment => assignment.UserId)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var grandchildCompanyIds = depthByCompanyId.Where(item => item.Value >= 2).Select(item => item.Key).ToHashSet();
        var activeUsersOnUnavailableCompany = userCompanies
            .Join(
                users.Where(user => user.IsActive && !user.IsDeleted),
                assignment => assignment.UserId,
                user => user.Id,
                (assignment, user) => new { assignment, user })
            .Any(item => companyById.TryGetValue(item.assignment.CompanyId, out var company) && (!company.IsActive || company.IsDeleted));
        var invalidAssignments = users
            .Where(user =>
            {
                if (!assignmentsByUserId.TryGetValue(user.Id, out var assignments) || assignments.Length != 1)
                {
                    return true;
                }

                return user.DefaultCompanyId != assignments[0].CompanyId || !assignments[0].IsDefault;
            })
            .Count();
        var orphanAssignments = userCompanies.Count(assignment => !companyById.ContainsKey(assignment.CompanyId));
        var missingProfileParents = companies.Count(company => company.ParentCompanyId is not null && !companyById.ContainsKey(company.ParentCompanyId.Value));

        AddInvariant(results, "profile-data-present", "company and user profile records present", companies.Count > 0 && users.Count > 0);
        AddInvariant(results, "configured-company-count", configuredCompanyCount, companies.Count);
        AddInvariant(results, "configured-user-count", configuredUserCount, users.Count);
        AddInvariant(results, "minimum-company-count", $"at least {MinimumCompanyCount}", configuredCompanyCount >= MinimumCompanyCount);
        AddInvariant(results, "minimum-user-count", $"at least {ScenarioDefinitions.Length}", configuredUserCount >= ScenarioDefinitions.Length);
        AddInvariant(results, "three-level-branch", "at least one grandchild company", grandchildCompanyIds.Count);
        AddInvariant(
            results,
            "grandchild-has-user",
            "at least one assigned user on a grandchild company",
            userCompanies.Any(assignment => grandchildCompanyIds.Contains(assignment.CompanyId)));
        AddInvariant(results, "one-default-company-per-user", 0, invalidAssignments);
        AddInvariant(results, "active-users-not-on-unavailable-companies", false, activeUsersOnUnavailableCompany);
        AddInvariant(results, "profile-user-company-orphans", 0, orphanAssignments);
        AddInvariant(results, "profile-company-tree-parent-consistency", 0, missingProfileParents);
        AddInvariant(results, "scenario-account-count", ScenarioDefinitions.Length, scenarioAccounts.Count);
        results.Add(new FoundationIdentityScaleSeedInvariantResult(
            "status-contains-no-credential-fields",
            true,
            "no credential material",
            "credential fields omitted"));

        return results;
    }

    private static void AddInvariant<T>(
        ICollection<FoundationIdentityScaleSeedInvariantResult> results,
        string name,
        T expected,
        T actual)
    {
        results.Add(new FoundationIdentityScaleSeedInvariantResult(
            name,
            EqualityComparer<T>.Default.Equals(expected, actual),
            expected?.ToString() ?? string.Empty,
            actual?.ToString() ?? string.Empty));
    }

    private static void AddInvariant(
        ICollection<FoundationIdentityScaleSeedInvariantResult> results,
        string name,
        string expected,
        int actual)
    {
        results.Add(new FoundationIdentityScaleSeedInvariantResult(
            name,
            actual > 0,
            expected,
            actual.ToString()));
    }

    private static void AddInvariant(
        ICollection<FoundationIdentityScaleSeedInvariantResult> results,
        string name,
        string expected,
        bool actual)
    {
        results.Add(new FoundationIdentityScaleSeedInvariantResult(
            name,
            actual,
            expected,
            actual.ToString()));
    }

    private static IReadOnlyDictionary<Guid, int> ComputeDepths(IReadOnlyList<FoundationCompany> companies)
    {
        var byId = companies.ToDictionary(company => company.Id);
        var depthById = new Dictionary<Guid, int>();

        foreach (var company in companies)
        {
            depthById[company.Id] = ComputeDepth(company, byId, depthById, []);
        }

        return depthById;
    }

    private static int ComputeDepth(
        FoundationCompany company,
        IReadOnlyDictionary<Guid, FoundationCompany> byId,
        IDictionary<Guid, int> depthById,
        HashSet<Guid> visited)
    {
        if (depthById.TryGetValue(company.Id, out var depth))
        {
            return depth;
        }

        if (company.ParentCompanyId is null || !byId.TryGetValue(company.ParentCompanyId.Value, out var parent))
        {
            return 0;
        }

        if (!visited.Add(company.Id))
        {
            return 0;
        }

        return 1 + ComputeDepth(parent, byId, depthById, visited);
    }

    private static IReadOnlyList<CompanyDefinition> BuildCompanyDefinitions(int companyCount, int seed)
    {
        var definitions = new List<CompanyDefinition>(companyCount)
        {
            CreateCompanyDefinition(1, null, seed),
            CreateCompanyDefinition(2, 1, seed),
            CreateCompanyDefinition(3, 2, seed)
        };
        var rootTarget = Math.Min(Math.Max(4, companyCount / 20), companyCount - 2);
        var next = 4;
        while (definitions.Count(item => item.ParentIndex is null) < rootTarget && next <= companyCount)
        {
            definitions.Add(CreateCompanyDefinition(next, null, seed));
            next++;
        }

        while (next <= companyCount)
        {
            var roots = definitions.Where(item => item.ParentIndex is null).Select(item => item.Index).ToArray();
            var children = definitions
                .Where(item => item.ParentIndex is not null && roots.Contains(item.ParentIndex.Value))
                .Select(item => item.Index)
                .ToArray();
            var parentIndex = next % 5 == 0 && children.Length > 0
                ? children[Math.Abs(seed + next) % children.Length]
                : roots[Math.Abs(seed + (next * 3)) % roots.Length];

            definitions.Add(CreateCompanyDefinition(next, parentIndex, seed));
            next++;
        }

        ApplyLeafLifecycle(definitions);
        return definitions;
    }

    private static CompanyDefinition CreateCompanyDefinition(int index, int? parentIndex, int seed)
    {
        var label = CompanyDisplayLabels[Math.Abs(seed + index) % CompanyDisplayLabels.Length];
        var level = parentIndex is null
            ? "Root"
            : parentIndex == 2
                ? "Grandchild"
                : "Branch";
        return new CompanyDefinition(
            index,
            parentIndex,
            $"{CompanyNamePrefix}{index:0000}",
            $"Admin Scale V1 {label} {level} {index:000}",
            $"{CompanyExternalCodePrefix}{index:0000}",
            IsActive: true,
            IsDeleted: false);
    }

    private static void ApplyLeafLifecycle(List<CompanyDefinition> definitions)
    {
        var parentIndexes = definitions
            .Where(definition => definition.ParentIndex is not null)
            .Select(definition => definition.ParentIndex!.Value)
            .ToHashSet();
        var leaves = definitions
            .Where(definition => !parentIndexes.Contains(definition.Index) && definition.Index > 3)
            .OrderBy(definition => definition.Index)
            .ToArray();

        foreach (var leaf in leaves)
        {
            if (leaf.Index % 29 == 0)
            {
                leaf.IsActive = false;
                leaf.IsDeleted = true;
            }
            else if (leaf.Index % 13 == 0)
            {
                leaf.IsActive = false;
            }
        }

        if (leaves.Length == 0)
        {
            return;
        }

        if (!definitions.Any(definition => !definition.IsActive && !definition.IsDeleted))
        {
            leaves[^1].IsActive = false;
        }

        if (!definitions.Any(definition => definition.IsDeleted) && leaves.Length > 1)
        {
            leaves[^2].IsActive = false;
            leaves[^2].IsDeleted = true;
        }
    }

    private static IReadOnlyList<UserDefinition> BuildUserDefinitions(
        int userCount,
        int seed,
        IReadOnlyDictionary<int, FoundationCompany> companies,
        IReadOnlyList<FoundationCompany> assignableCompanies)
    {
        var definitions = new List<UserDefinition>(userCount);
        foreach (var scenario in ScenarioDefinitions)
        {
            var company = companies.TryGetValue(scenario.CompanyIndex, out var requestedCompany) &&
                          requestedCompany.IsActive &&
                          !requestedCompany.IsDeleted
                ? requestedCompany
                : assignableCompanies[0];
            definitions.Add(CreateScenarioUserDefinition(scenario, definitions.Count + 1, company));
        }

        for (var index = definitions.Count + 1; index <= userCount; index++)
        {
            var weightedIndex = Math.Abs((seed * 31) + (index * index) + (index * 17)) % (assignableCompanies.Count * 3);
            var companyIndex = weightedIndex < assignableCompanies.Count
                ? weightedIndex
                : weightedIndex % Math.Max(1, assignableCompanies.Count / 3);
            var company = assignableCompanies[companyIndex];
            definitions.Add(CreateBulkUserDefinition(index, seed, company));
        }

        return definitions;
    }

    private static UserDefinition CreateScenarioUserDefinition(
        ScenarioDefinition scenario,
        int ordinal,
        FoundationCompany company)
    {
        var definition = new UserDefinition(
            ordinal,
            scenario.UserName,
            $"{scenario.UserName}@{EmailDomain}",
            scenario.DisplayName,
            "Scale",
            scenario.DisplayName.Replace("Scale ", string.Empty, StringComparison.Ordinal),
            [scenario.Role],
            company,
            IsScenario: true,
            IsActive: true,
            IsDeleted: false,
            EmailConfirmed: true,
            TwoFactorEnabled: false,
            LockoutEnd: null,
            AccessFailedCount: 0);

        ApplyLifecycle(definition, scenario.Lifecycle);
        return definition;
    }

    private static UserDefinition CreateBulkUserDefinition(
        int ordinal,
        int seed,
        FoundationCompany company)
    {
        var role = ordinal % 17 == 0
            ? "Manager"
            : ordinal % 13 == 0
                ? "DataManager"
                : ordinal % 11 == 0
                    ? "Reporting"
                    : ordinal % 7 == 0
                        ? "Auditor"
                        : ordinal % 5 == 0
                            ? "Underwriter"
                            : "User";
        var userName = $"{UserNamePrefix}user{ordinal:000000}";
        var definition = new UserDefinition(
            ordinal,
            userName,
            $"{userName}@{EmailDomain}",
            $"Scale User {ordinal:000000}",
            BulkFirstNames[Math.Abs(seed + ordinal) % BulkFirstNames.Length],
            BulkLastNames[Math.Abs(seed + (ordinal * 7)) % BulkLastNames.Length],
            [role],
            company,
            IsScenario: false,
            IsActive: true,
            IsDeleted: false,
            EmailConfirmed: ordinal % 23 != 0,
            TwoFactorEnabled: ordinal % 19 == 0,
            LockoutEnd: null,
            AccessFailedCount: 0);

        if (ordinal % 47 == 0)
        {
            ApplyLifecycle(definition, ScenarioLifecycle.Deleted);
        }
        else if (ordinal % 37 == 0)
        {
            ApplyLifecycle(definition, ScenarioLifecycle.Locked);
        }
        else if (ordinal % 31 == 0)
        {
            ApplyLifecycle(definition, ScenarioLifecycle.Disabled);
        }

        return definition;
    }

    private static void ApplyLifecycle(UserDefinition definition, ScenarioLifecycle lifecycle)
    {
        switch (lifecycle)
        {
            case ScenarioLifecycle.Disabled:
                definition.IsActive = false;
                break;
            case ScenarioLifecycle.Locked:
                definition.LockoutEnd = DateTimeOffset.UtcNow.AddDays(30);
                definition.AccessFailedCount = 5;
                break;
            case ScenarioLifecycle.Deleted:
                definition.IsActive = false;
                definition.IsDeleted = true;
                break;
            case ScenarioLifecycle.EmailUnconfirmed:
                definition.EmailConfirmed = false;
                break;
            case ScenarioLifecycle.TwoFactorEnabled:
                definition.TwoFactorEnabled = true;
                break;
        }
    }

    private static string[] GetPermissionNamesForRole(
        string roleName,
        IEnumerable<string> allPermissionNames) =>
        roleName switch
        {
            "Admin" => allPermissionNames.ToArray(),
            "Manager" =>
            [
                FoundationPermissionNames.IdentityView,
                FoundationPermissionNames.UsersView,
                FoundationPermissionNames.RolesView,
                FoundationPermissionNames.CompaniesView,
                FoundationPermissionNames.CompaniesManage
            ],
            "DataManager" =>
            [
                FoundationPermissionNames.TablesQuery,
                FoundationPermissionNames.TablesImport,
                FoundationPermissionNames.ArtifactsView,
                FoundationPermissionNames.ArtifactsDownload,
                FoundationPermissionNames.CompaniesView
            ],
            "Reporting" =>
            [
                FoundationPermissionNames.TablesQuery,
                FoundationPermissionNames.ArtifactsView,
                FoundationPermissionNames.ArtifactsDownload,
                FoundationPermissionNames.CompaniesView
            ],
            "Auditor" =>
            [
                FoundationPermissionNames.AuditView,
                FoundationPermissionNames.IdentityAuditView,
                FoundationPermissionNames.IdentityView,
                FoundationPermissionNames.UsersView,
                FoundationPermissionNames.RolesView,
                FoundationPermissionNames.CompaniesView
            ],
            "Underwriter" =>
            [
                FoundationPermissionNames.TablesQuery,
                FoundationPermissionNames.CompaniesView,
                FoundationPermissionNames.SettingsReadOwn
            ],
            _ => []
        };

    private static string CreateRoleDescription(string roleName) =>
        IsSystemRole(roleName)
            ? $"Foundation {roleName.ToLowerInvariant()} role."
            : $"[admin-scale-v1] Synthetic {roleName} role for local identity scale testing.";

    private static bool IsSystemRole(string roleName) =>
        roleName.Equals("Admin", StringComparison.OrdinalIgnoreCase) ||
        roleName.Equals("User", StringComparison.OrdinalIgnoreCase);

    private static string CreateBulkPassword(int seed, int ordinal) =>
        $"ScaleBulk{seed:00000}!{ordinal:000000}Aa";

    private static bool IsProfileUser(FoundationUser user) =>
        (user.UserName?.StartsWith(UserNamePrefix, StringComparison.OrdinalIgnoreCase) == true) ||
        (user.Email?.EndsWith("@" + EmailDomain, StringComparison.OrdinalIgnoreCase) == true);

    private static int? TryParseCompanyIndex(string? externalCode)
    {
        if (string.IsNullOrWhiteSpace(externalCode) ||
            !externalCode.StartsWith(CompanyExternalCodePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return int.TryParse(externalCode[CompanyExternalCodePrefix.Length..], out var index) ? index : null;
    }

    private static string ResolveLifecycleStatus(FoundationUser user, DateTimeOffset now)
    {
        if (user.IsDeleted)
        {
            return "deleted";
        }

        if (!user.IsActive)
        {
            return "disabled";
        }

        if (IsLocked(user, now))
        {
            return "locked";
        }

        if (!user.EmailConfirmed)
        {
            return "email-unconfirmed";
        }

        return user.TwoFactorEnabled ? "two-factor-enabled" : "active";
    }

    private static bool IsLocked(FoundationUser user, DateTimeOffset now) =>
        user.LockoutEnd is not null && user.LockoutEnd > now;

    private static FoundationProblemException ValidationProblem(string detail) =>
        new(
            StatusCodes.Status400BadRequest,
            "Validation failed",
            detail,
            "https://foundation.dotnet/problems/validation-error");

    private static void ThrowIfFailed(IdentityResult result, string action)
    {
        if (result.Succeeded)
        {
            return;
        }

        throw new InvalidOperationException(
            $"Could not {action}: {string.Join("; ", result.Errors.Select(error => error.Description))}");
    }

    private static readonly string[] CompanyDisplayLabels =
    [
        "Atlas",
        "Beacon",
        "Cedar",
        "Delta",
        "Elm",
        "Harbor",
        "Juniper",
        "Keystone",
        "Lumen",
        "Meridian",
        "Northstar",
        "Summit"
    ];

    private static readonly string[] BulkFirstNames =
    [
        "Alex",
        "Blair",
        "Casey",
        "Devon",
        "Emery",
        "Finley",
        "Gray",
        "Harper",
        "Jordan",
        "Morgan",
        "Parker",
        "Riley"
    ];

    private static readonly string[] BulkLastNames =
    [
        "Adler",
        "Bennett",
        "Cole",
        "Diaz",
        "Ellis",
        "Foster",
        "Grant",
        "Hayes",
        "Ivers",
        "Jensen",
        "Keller",
        "Lewis"
    ];

    private sealed record SeedContext(string Profile, int Seed, int CompanyCount, int UserCount);

    private sealed record ResetCounts(int UsersDeleted, int CompaniesDeleted);

    private sealed record RoleMutation(int Created, int Updated, int Skipped, int PermissionAssignmentsCreated);

    private sealed record CompanyMutation(int Created, int Updated, int Skipped);

    private sealed record UserMutation(int Created, int Updated, int Skipped, int RoleAssignmentsCreated);

    private sealed record ProfileSnapshot(
        IReadOnlyList<FoundationCompany> Companies,
        IReadOnlyList<FoundationUser> Users,
        IReadOnlyList<FoundationUserCompany> UserCompanies,
        int RoleCount,
        int UserRoleAssignments);

    private sealed record ScenarioDefinition(
        string UserName,
        string DisplayName,
        string Role,
        string Description,
        int CompanyIndex,
        ScenarioLifecycle Lifecycle);

    private sealed class CompanyDefinition(
        int index,
        int? parentIndex,
        string name,
        string displayName,
        string externalCode,
        bool IsActive,
        bool IsDeleted)
    {
        public int Index { get; } = index;

        public int? ParentIndex { get; } = parentIndex;

        public string Name { get; } = name;

        public string DisplayName { get; } = displayName;

        public string ExternalCode { get; } = externalCode;

        public bool IsActive { get; set; } = IsActive;

        public bool IsDeleted { get; set; } = IsDeleted;
    }

    private sealed class UserDefinition(
        int ordinal,
        string userName,
        string email,
        string displayName,
        string firstName,
        string lastName,
        IReadOnlyList<string> roles,
        FoundationCompany company,
        bool IsScenario,
        bool IsActive,
        bool IsDeleted,
        bool EmailConfirmed,
        bool TwoFactorEnabled,
        DateTimeOffset? LockoutEnd,
        int AccessFailedCount)
    {
        public int Ordinal { get; } = ordinal;

        public string UserName { get; } = userName;

        public string Email { get; } = email;

        public string DisplayName { get; } = displayName;

        public string FirstName { get; } = firstName;

        public string LastName { get; } = lastName;

        public IReadOnlyList<string> Roles { get; } = roles;

        public FoundationCompany Company { get; } = company;

        public bool IsScenario { get; } = IsScenario;

        public bool IsActive { get; set; } = IsActive;

        public bool IsDeleted { get; set; } = IsDeleted;

        public bool EmailConfirmed { get; set; } = EmailConfirmed;

        public bool TwoFactorEnabled { get; set; } = TwoFactorEnabled;

        public DateTimeOffset? LockoutEnd { get; set; } = LockoutEnd;

        public int AccessFailedCount { get; set; } = AccessFailedCount;
    }

    private enum ScenarioLifecycle
    {
        Active,
        Disabled,
        Locked,
        Deleted,
        EmailUnconfirmed,
        TwoFactorEnabled
    }
}
