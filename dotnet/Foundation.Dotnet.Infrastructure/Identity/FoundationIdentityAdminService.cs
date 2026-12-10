using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.Exceptions;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.TableQueries;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Hosting;
using System.Data;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed partial class FoundationIdentityAdminService(
    FoundationDbContext db,
    UserManager<FoundationUser> userManager,
    RoleManager<FoundationRole> roleManager,
    Microsoft.Extensions.Options.IOptions<FoundationIdentityOptions> options,
    IFoundationDeliveryService deliveryService,
    ICurrentUserContext currentUser,
    IFoundationIdentityAuditEventWriter auditWriter,
    IPermissionChecker permissionChecker,
    IHttpContextAccessor httpContextAccessor,
    IHostEnvironment environment,
    FoundationJwtTokenService tokenService) : IFoundationIdentityAdminService
{
    private const int MaxTake = 250;
    private const string StandardUserRoleName = "User";
    private const string AdminRoleName = "Admin";
    private const string ActivationTokenPurpose = "FoundationAccountActivation";
    private const string AccountActivationMessageType = "foundation.identity.accountActivation";
    private const string AccountActivationSubject = "Activate your account";
    private const string SqlServerRoleAssignmentLockResource = "Foundation.Identity.UserRoleAssignment";
    private const string SqlServerCompanyAssignmentLockResource = "Foundation.Identity.UserCompanyAssignment";
    private const string SqlServerCompanyHierarchyLockResource = "Foundation.Identity.CompanyHierarchy";
    private const int BranchLifecyclePreviewNodeLimit = 50;
    private const int BranchLifecycleAuditNodePreviewLimit = 100;
    private static readonly SemaphoreSlim RoleAssignmentProcessLock = new(1, 1);
    private static readonly SemaphoreSlim CompanyAssignmentProcessLock = new(1, 1);
    private static readonly SemaphoreSlim CompanyHierarchyProcessLock = new(1, 1);
    private static readonly SemaphoreSlim UserLifecycleProcessLock = new(1, 1);
    private static readonly SemaphoreSlim EmailChangeProcessLock = new(1, 1);
    private static readonly JsonSerializerOptions AuditMetadataJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<PagedResult<FoundationUserDto>> ListUsersAsync(
        UserListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = db.Users.AsNoTracking();
        var now = DateTimeOffset.UtcNow;

        if (filter.IncludeDeleted != true)
        {
            query = query.Where(user => !user.IsDeleted);
        }

        if (filter.IsActive is not null)
        {
            query = query.Where(user => user.IsActive == filter.IsActive.Value);
        }

        if (filter.TwoFactorEnabled is not null)
        {
            query = query.Where(user => user.TwoFactorEnabled == filter.TwoFactorEnabled.Value);
        }

        if (filter.TwoFactorRequired is not null)
        {
            query = query.Where(user => user.TwoFactorRequired == filter.TwoFactorRequired.Value);
        }

        if (filter.EmailConfirmed is not null)
        {
            query = query.Where(user => user.EmailConfirmed == filter.EmailConfirmed.Value);
        }

        if (filter.Locked is not null)
        {
            query = filter.Locked.Value
                ? query.Where(user => user.LockoutEnd != null && user.LockoutEnd > now)
                : query.Where(user => user.LockoutEnd == null || user.LockoutEnd <= now);
        }

        var lifecycleStatus = ResolveLifecycleFilter(filter);
        if (lifecycleStatus is not null)
        {
            query = ApplyLifecycleFilter(query, lifecycleStatus.Value, now);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(user =>
                (user.UserName != null && user.UserName.Contains(search)) ||
                (user.Email != null && user.Email.Contains(search)) ||
                (user.DisplayName != null && user.DisplayName.Contains(search)));
        }

        if (filter.CompanyId is not null)
        {
            query = query.Where(user => db.UserCompanies.Any(item =>
                item.UserId == user.Id && item.CompanyId == filter.CompanyId.Value));
        }

        if (!string.IsNullOrWhiteSpace(filter.Role))
        {
            var normalizedRole = filter.Role.Trim().ToUpperInvariant();
            query = query.Where(user => db.UserRoles
                .Join(
                    db.Roles.Where(role => role.NormalizedName == normalizedRole),
                    userRole => userRole.RoleId,
                    role => role.Id,
                    (userRole, role) => userRole)
                .Any(userRole => userRole.UserId == user.Id));
        }

        var permissionNames = NormalizeEffectivePermissionNames(filter.PermissionNames);
        if (permissionNames.Count > 0)
        {
            var context = await ResolveEffectivePermissionRequestContextAsync(
                new FoundationEffectivePermissionQueryRequest
                {
                    PermissionNames = permissionNames,
                    MatchMode = filter.PermissionMatchMode ?? FoundationPermissionMatchMode.All
                },
                cancellationToken);
            var matchingUserIds = await ResolveMatchingEffectiveUserIdsAsync(context, cancellationToken);
            query = query.Where(user => matchingUserIds.Contains(user.Id));
        }

        var skip = Math.Max(0, filter.Skip ?? 0);
        var take = ClampTake(filter.Take ?? 50);
        var total = await query.CountAsync(cancellationToken);
        var users = await query
            .OrderBy(user => user.UserName)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        var items = new List<FoundationUserDto>(users.Count);
        foreach (var user in users)
        {
            items.Add(await MapUserAsync(user, cancellationToken));
        }

        return new PagedResult<FoundationUserDto>(items, total, skip, take);
    }

    public async Task<FoundationUserDto?> GetUserAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        return user is null ? null : await MapUserAsync(user, cancellationToken);
    }

    public async Task<FoundationUserDto> CreateUserAsync(
        CreateFoundationUserRequest request,
        CancellationToken cancellationToken = default)
    {
        var roleNames = NormalizeCreateRoleNames(request.Roles);
        RequireExclusiveRoles(roleNames);
        var companyIds = NormalizeCompanyIds(request.CompanyIds);
        var defaultCompanyId = NormalizeDefaultCompanyId(request.DefaultCompanyId);
        await RequireCreateAssignmentPermissionsAsync(roleNames, companyIds, defaultCompanyId, cancellationToken);
        var companyAssignment = await ResolveCompanyAssignmentAsync(companyIds, defaultCompanyId, cancellationToken);

        FoundationPasswordPolicy.ThrowIfInvalid(
            request.Password,
            FoundationPasswordPolicy.RequiresStrongerPolicy(roleNames, options.Value.Password),
            options.Value.Password);

        var now = DateTime.UtcNow;
        var twoFactorRequired = ResolveRequestedTwoFactorRequired(request.TwoFactorRequired);
        var user = new FoundationUser
        {
            Id = Guid.NewGuid(),
            UserName = request.UserName,
            Email = request.Email,
            EmailConfirmed = true,
            DisplayName = request.DisplayName,
            FirstName = request.FirstName,
            LastName = request.LastName,
            IsActive = request.IsActive,
            DefaultCompanyId = companyAssignment.DefaultCompanyId,
            TwoFactorRequired = twoFactorRequired,
            TwoFactorRequiredAtUtc = twoFactorRequired ? now : null,
            PasswordChangeRequired = true,
            CreatedAtUtc = now
        };

        IdentityResult result;
        await EmailChangeProcessLock.WaitAsync(cancellationToken);
        try
        {
            await using var claimTransaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
                : null;
            await EnsureUserIdentityIsUniqueAsync(request.UserName, request.Email, cancellationToken);
            result = await userManager.CreateAsync(user, request.Password);
            ThrowIfFailed(result);
            if (claimTransaction is not null) await claimTransaction.CommitAsync(cancellationToken);
        }
        finally
        {
            EmailChangeProcessLock.Release();
        }

        if (roleNames.Count > 0)
        {
            result = await userManager.AddToRolesAsync(user, roleNames);
            ThrowIfFailed(result);
        }

        await ReplaceUserCompaniesAsync(user, companyAssignment, touchUser: false, cancellationToken);
        await WriteAuditAsync(
            "foundation.identity.user.created",
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                user.UserName,
                user.Email,
                request.IsActive,
                user.TwoFactorRequired,
                ChangeRequired = true,
                ChangeReason = "directCreation",
                RoleNames = roleNames,
                CompanyIds = companyAssignment.Companies.Select(company => company.Id).ToArray(),
                CompanyNames = companyAssignment.Companies.Select(GetCompanyDisplayName).ToArray(),
                DefaultCompanyId = companyAssignment.DefaultCompanyId,
                DefaultCompanyName = GetDefaultCompanyName(companyAssignment)
            },
            cancellationToken);

        return await MapUserAsync(user, cancellationToken);
    }

    public async Task<InviteFoundationUserResultDto> InviteUserAsync(
        InviteFoundationUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureActivationEnabled();

        var roleNames = NormalizeCreateRoleNames(request.Roles);
        RequireExclusiveRoles(roleNames);
        var companyIds = NormalizeCompanyIds(request.CompanyIds);
        var defaultCompanyId = NormalizeDefaultCompanyId(request.DefaultCompanyId);
        await RequireCreateAssignmentPermissionsAsync(roleNames, companyIds, defaultCompanyId, cancellationToken);
        var companyAssignment = await ResolveCompanyAssignmentAsync(companyIds, defaultCompanyId, cancellationToken);
        var now = DateTime.UtcNow;
        var twoFactorRequired = ResolveRequestedTwoFactorRequired(request.TwoFactorRequired);

        var user = new FoundationUser
        {
            Id = Guid.NewGuid(),
            UserName = request.UserName,
            Email = request.Email,
            EmailConfirmed = false,
            DisplayName = request.DisplayName,
            FirstName = request.FirstName,
            LastName = request.LastName,
            IsActive = false,
            DefaultCompanyId = companyAssignment.DefaultCompanyId,
            TwoFactorRequired = twoFactorRequired,
            TwoFactorRequiredAtUtc = twoFactorRequired ? now : null,
            InvitationSentAtUtc = now,
            ActivationExpiresAtUtc = ResolveActivationExpiry(now),
            CreatedAtUtc = now
        };

        IdentityResult result;
        await EmailChangeProcessLock.WaitAsync(cancellationToken);
        try
        {
            await using var claimTransaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
                : null;
            await EnsureUserIdentityIsUniqueAsync(request.UserName, request.Email, cancellationToken);
            result = await userManager.CreateAsync(user);
            ThrowIfFailed(result);
            if (claimTransaction is not null) await claimTransaction.CommitAsync(cancellationToken);
        }
        finally
        {
            EmailChangeProcessLock.Release();
        }

        if (roleNames.Count > 0)
        {
            result = await userManager.AddToRolesAsync(user, roleNames);
            ThrowIfFailed(result);
        }

        await ReplaceUserCompaniesAsync(user, companyAssignment, touchUser: false, cancellationToken);
        var delivery = await SendActivationDeliveryAsync(user, request.PublicBaseUrl, request.ReturnPath, cancellationToken);
        user.InvitationDeliveryMessageId = delivery.MessageId;
        user.UpdatedAtUtc = DateTime.UtcNow;
        user.ConcurrencyStamp = NewConcurrencyStamp();
        ThrowIfFailed(await userManager.UpdateAsync(user));

        await WriteAuditAsync(
            "foundation.identity.user.invited",
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                user.UserName,
                user.Email,
                user.TwoFactorRequired,
                RoleNames = roleNames,
                CompanyIds = companyAssignment.Companies.Select(company => company.Id).ToArray(),
                CompanyNames = companyAssignment.Companies.Select(GetCompanyDisplayName).ToArray(),
                DefaultCompanyId = companyAssignment.DefaultCompanyId,
                DefaultCompanyName = GetDefaultCompanyName(companyAssignment),
                delivery.Delivered,
                delivery.DeliveryKind,
                delivery.MessageId,
                delivery.ExpiresAtUtc
            },
            cancellationToken);

        return new InviteFoundationUserResultDto(
            await MapUserAsync(user, cancellationToken),
            delivery);
    }

    public async Task<ResendActivationResultDto?> ResendActivationAsync(
        Guid id,
        ResendActivationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureActivationEnabled();

        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return null;
        }

        if (!IsPendingInvitation(user))
        {
            throw ValidationProblem("Activation can only be resent for pending invited users.");
        }

        ThrowIfFailed(await userManager.UpdateSecurityStampAsync(user));
        var now = DateTime.UtcNow;
        user.InvitationSentAtUtc = now;
        user.ActivationExpiresAtUtc = ResolveActivationExpiry(now);
        user.InvitationDeliveryMessageId = null;
        user.UpdatedAtUtc = now;
        user.ConcurrencyStamp = NewConcurrencyStamp();
        ThrowIfFailed(await userManager.UpdateAsync(user));

        var delivery = await SendActivationDeliveryAsync(user, request.PublicBaseUrl, request.ReturnPath, cancellationToken);
        user.InvitationDeliveryMessageId = delivery.MessageId;
        user.UpdatedAtUtc = DateTime.UtcNow;
        user.ConcurrencyStamp = NewConcurrencyStamp();
        ThrowIfFailed(await userManager.UpdateAsync(user));

        await WriteAuditAsync(
            "foundation.identity.user.activationResent",
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                delivery.Delivered,
                delivery.DeliveryKind,
                delivery.MessageId,
                delivery.ExpiresAtUtc
            },
            cancellationToken);

        return new ResendActivationResultDto(
            await MapUserAsync(user, cancellationToken),
            delivery);
    }

    public async Task<CancelInvitationResultDto?> CancelInvitationAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return null;
        }

        if (!IsPendingInvitation(user))
        {
            throw ValidationProblem("Only pending invited users can have activation cancelled.");
        }

        ThrowIfFailed(await userManager.UpdateSecurityStampAsync(user));
        user.ActivationRevokedAtUtc = DateTime.UtcNow;
        user.IsActive = false;
        user.ClearPendingCredentialProof();
        user.UpdatedAtUtc = DateTime.UtcNow;
        user.ConcurrencyStamp = NewConcurrencyStamp();
        ThrowIfFailed(await userManager.UpdateAsync(user));

        await WriteAuditAsync(
            "foundation.identity.user.activationCancelled",
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                user.ActivationRevokedAtUtc
            },
            cancellationToken);

        return new CancelInvitationResultDto(await MapUserAsync(user, cancellationToken));
    }

    public async Task<FoundationUserDto?> UpdateUserAsync(
        Guid id,
        UpdateFoundationUserRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return null;
        }

        var pendingImportedProfileEdit =
            string.IsNullOrWhiteSpace(user.ConcurrencyStamp) &&
            string.IsNullOrWhiteSpace(request.ConcurrencyStamp) &&
            await IsFirstActivationEligibleAsync(user, cancellationToken);
        if (!pendingImportedProfileEdit)
        {
            RequireMatchingConcurrencyStamp(request.ConcurrencyStamp, user.ConcurrencyStamp, "user");
        }
        var previousIsActive = user.IsActive;
        var previousEmail = user.Email;
        var wasPendingInvitation = IsPendingInvitation(user);
        var emailChanged = request.Email is not null &&
            !string.Equals(previousEmail?.Trim(), request.Email.Trim(), StringComparison.OrdinalIgnoreCase);

        if (request.DefaultCompanyId is not null)
        {
            throw ValidationProblem("Company assignment and default company changes must use the company assignment endpoint.");
        }

        if (user.IsDeleted && request.IsActive is not null)
        {
            throw ValidationProblem("Deleted users must be restored before their active state can be changed.");
        }

        if (pendingImportedProfileEdit && request.IsActive == true)
        {
            throw ValidationProblem("An imported account must complete first activation before it can be enabled.");
        }
        if (wasPendingInvitation && request.IsActive == true)
        {
            throw ValidationProblem("A pending invitation must be accepted before this account can be enabled.");
        }
        if (emailChanged && !pendingImportedProfileEdit && !IsPendingInvitation(user))
        {
            // Reject unsafe or missing delivery routing before saving the account.
            _ = ResolveActivationPublicBaseUri(null);
        }

        var lifecycleLockTaken = false;
        var emailLockTaken = false;
        try
        {
            if (emailChanged)
            {
                await EmailChangeProcessLock.WaitAsync(cancellationToken);
                emailLockTaken = true;
            }
            if (request.IsActive == false && previousIsActive)
            {
                await UserLifecycleProcessLock.WaitAsync(cancellationToken);
                lifecycleLockTaken = true;
                RejectCurrentUserAction(
                    id,
                    "User disable rejected",
                    "Disabling your own account is disabled in this Foundation user-management workflow.");
                await EnsureCanDeactivateAdminUserAsync(user, "disabling this user", cancellationToken);
            }

            await using var emailTransaction = emailChanged && db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
                : null;
            if (emailChanged)
            {
                await EnsureReplacementEmailIsAvailableAsync(id, request.Email!, cancellationToken);
            }

            user.Email = request.Email?.Trim() ?? user.Email;
            if (string.IsNullOrWhiteSpace(user.UserName) ||
                string.Equals(user.UserName, previousEmail, StringComparison.OrdinalIgnoreCase))
            {
                user.UserName = user.Email;
            }
            user.DisplayName = request.DisplayName ?? user.DisplayName;
            user.FirstName = request.FirstName ?? user.FirstName;
            user.LastName = request.LastName ?? user.LastName;
            user.IsActive = request.IsActive ?? user.IsActive;
            // An administrator's edit must never leave a copied-source proof
            // path available for an account whose target state has changed.
            user.ClearPendingCredentialProof();
            if (emailChanged)
            {
                var now = DateTime.UtcNow;
                if (wasPendingInvitation)
                {
                    // A new address needs a new invitation; old proof is invalidated.
                    user.SecurityStamp = NewConcurrencyStamp();
                    user.ActivationExpiresAtUtc = now;
                    user.InvitationDeliveryMessageId = null;
                }
                else if (!pendingImportedProfileEdit)
                {
                    user.EmailChangePendingAtUtc = now;
                    user.SecurityStamp = NewConcurrencyStamp();
                    user.NormalAccessTokenVersion = NewConcurrencyStamp();
                }
                user.EmailConfirmed = false;
            }

            if (pendingImportedProfileEdit)
            {
                user.PendingImportProfileEditedAtUtc = DateTime.UtcNow;
                user.SecurityStamp = NewConcurrencyStamp();
            }

            user.UpdatedAtUtc = DateTime.UtcNow;

            if (emailChanged && !pendingImportedProfileEdit)
            {
                await tokenService.RevokeActiveRefreshTokensInCurrentUnitOfWorkAsync(
                    user.Id, "EmailChanged", cancellationToken);
            }
            var result = await userManager.UpdateAsync(user);
            if (!result.Succeeded && result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
            {
                throw new FoundationProblemException(StatusCodes.Status409Conflict,
                    "Concurrency conflict", "This account changed. Refresh the profile before saving again.",
                    "https://foundation.dotnet/problems/concurrency-conflict");
            }
            ThrowIfFailed(result);
            await WriteAuditAsync(
                previousIsActive == user.IsActive
                    ? "foundation.identity.user.profileUpdated"
                    : user.IsActive
                        ? "foundation.identity.user.enabled"
                        : "foundation.identity.user.disabled",
                "User",
                user.Id.ToString(),
                user.UserName ?? user.Email,
                new
                {
                    request.Email,
                    request.DisplayName,
                    request.FirstName,
                    request.LastName,
                    request.IsActive
                },
                cancellationToken);

            if (emailTransaction is not null)
            {
                await emailTransaction.CommitAsync(cancellationToken);
            }

            if (emailChanged && user.EmailChangePendingAtUtc is not null)
            {
                // The account and session revocations are committed. A delivery
                // failure must leave the admin with a successful, recoverable save.
                await SendEmailChangeConfirmationAsync(user, CancellationToken.None);
            }

            return await MapUserAsync(user, cancellationToken);
        }
        finally
        {
            if (emailLockTaken)
            {
                EmailChangeProcessLock.Release();
            }
            if (lifecycleLockTaken)
            {
                UserLifecycleProcessLock.Release();
            }
        }
    }

    public Task<bool> SoftDeleteUserAsync(Guid id, CancellationToken cancellationToken = default) =>
        SetUserDeletedAsync(id, true, cancellationToken);

    public Task<bool> RestoreUserAsync(Guid id, CancellationToken cancellationToken = default) =>
        SetUserDeletedAsync(id, false, cancellationToken);

    public async Task<FoundationUserDto?> UnlockUserAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return null;
        }

        if (user.IsDeleted)
        {
            throw ValidationProblem("Deleted users must be restored before they can be unlocked.");
        }

        var previousLockoutEnd = user.LockoutEnd;
        var previousAccessFailedCount = user.AccessFailedCount;
        var wasLocked = IsLocked(user, DateTimeOffset.UtcNow);
        ThrowIfFailed(await userManager.SetLockoutEndDateAsync(user, null));
        ThrowIfFailed(await userManager.ResetAccessFailedCountAsync(user));

        user.ClearPendingCredentialProof();
        user.UpdatedAtUtc = DateTime.UtcNow;
        user.ConcurrencyStamp = NewConcurrencyStamp();
        ThrowIfFailed(await userManager.UpdateAsync(user));

        await WriteAuditAsync(
            "foundation.identity.user.unlocked",
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                WasLocked = wasLocked,
                PreviousLockoutEnd = previousLockoutEnd,
                PreviousAccessFailedCount = previousAccessFailedCount
            },
            cancellationToken);

        return await MapUserAsync(user, cancellationToken);
    }

    public async Task<FoundationUserDto?> SetUserRolesAsync(
        Guid id,
        SetUserRolesRequest request,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId == id)
        {
            throw new FoundationProblemException(
                StatusCodes.Status403Forbidden,
                "Role assignment rejected",
                "Changing your own roles is disabled in this Foundation user-management workflow.",
                "https://foundation.dotnet/problems/forbidden");
        }

        await RoleAssignmentProcessLock.WaitAsync(cancellationToken);
        try
        {
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                if (!db.Database.IsRelational())
                {
                    return await ReplaceUserRolesLockedAsync(id, request, cancellationToken);
                }

                await using var transaction = await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

                await AcquireRoleAssignmentDatabaseLockAsync(transaction, cancellationToken);
                var result = await ReplaceUserRolesLockedAsync(id, request, cancellationToken);

                await transaction.CommitAsync(cancellationToken);
                return result;
            });
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new FoundationProblemException(
                StatusCodes.Status409Conflict,
                "Role assignment conflict",
                "Role assignments changed while this request was processing. Refresh and try again.",
                "https://foundation.dotnet/problems/role-assignment-conflict",
                new Dictionary<string, object?> { ["error"] = exception.GetType().Name });
        }
        finally
        {
            RoleAssignmentProcessLock.Release();
        }
    }

    public async Task<FoundationUserDto?> SetUserCompaniesAsync(
        Guid id,
        SetUserCompaniesRequest request,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId == id && !options.Value.UserCompanyAssignment.AllowSelfCompanyAssignment)
        {
            throw new FoundationProblemException(
                StatusCodes.Status403Forbidden,
                "Company assignment rejected",
                "Changing your own company assignment is disabled in this Foundation user-management workflow.",
                "https://foundation.dotnet/problems/forbidden");
        }

        await CompanyAssignmentProcessLock.WaitAsync(cancellationToken);
        try
        {
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                if (!db.Database.IsRelational())
                {
                    return await ReplaceUserCompaniesLockedAsync(id, request, cancellationToken);
                }

                await using var transaction = await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

                await AcquireAssignmentDatabaseLockAsync(
                    transaction,
                    SqlServerCompanyAssignmentLockResource,
                    "Company assignment conflict",
                    "Another company assignment is in progress. Refresh and try again.",
                    "https://foundation.dotnet/problems/company-assignment-conflict",
                    cancellationToken);
                var result = await ReplaceUserCompaniesLockedAsync(id, request, cancellationToken);

                await transaction.CommitAsync(cancellationToken);
                return result;
            });
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new FoundationProblemException(
                StatusCodes.Status409Conflict,
                "Company assignment conflict",
                "Company assignments changed while this request was processing. Refresh and try again.",
                "https://foundation.dotnet/problems/company-assignment-conflict",
                new Dictionary<string, object?> { ["error"] = exception.GetType().Name });
        }
        finally
        {
            CompanyAssignmentProcessLock.Release();
        }
    }

    public async Task<FoundationUserPermissionDetailDto?> GetUserPermissionDetailsAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var permissions = await db.Permissions.AsNoTracking()
            .Where(permission => permission.IsActive && !permission.IsDeleted)
            .OrderBy(permission => permission.Group)
            .ThenBy(permission => permission.DisplayName)
            .ThenBy(permission => permission.Name)
            .ToListAsync(cancellationToken);
        var activePermissionsByName = permissions.ToDictionary(permission => permission.Name, StringComparer.OrdinalIgnoreCase);
        var evaluations = permissions
            .Select(permission =>
            {
                var compatibilityPermissionName = FoundationPermissionNames.GetCompatibilityPermission(permission.Name);
                var compatibilityPermission = compatibilityPermissionName is not null &&
                                              activePermissionsByName.TryGetValue(compatibilityPermissionName, out var compatible)
                    ? compatible
                    : null;
                return new EffectivePermissionEvaluation(permission, compatibilityPermissionName, compatibilityPermission);
            })
            .ToArray();
        var permissionIds = GetEffectivePermissionIds(evaluations);
        var overrides = await db.UserPermissions.AsNoTracking()
            .Where(item => item.UserId == id && permissionIds.Contains(item.PermissionId))
            .Select(item => new EffectivePermissionUserOverrideSource(
                item.UserId,
                item.PermissionId,
                item.State))
            .ToListAsync(cancellationToken);
        var roleGrants = await db.UserRoles.AsNoTracking()
            .Where(userRole => userRole.UserId == id)
            .Join(
                db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsDeleted),
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => new
                {
                    userRole.UserId,
                    RoleId = role.Id,
                    RoleName = role.Name ?? string.Empty
                })
            .Join(
                db.RolePermissions.AsNoTracking().Where(rolePermission => permissionIds.Contains(rolePermission.PermissionId)),
                userRole => userRole.RoleId,
                rolePermission => rolePermission.RoleId,
                (userRole, rolePermission) => new
                {
                    userRole.UserId,
                    userRole.RoleId,
                    userRole.RoleName,
                    rolePermission.PermissionId
                })
            .Join(
                db.Permissions.AsNoTracking(),
                roleGrant => roleGrant.PermissionId,
                permission => permission.Id,
                (roleGrant, permission) => new EffectivePermissionUserRoleGrantSource(
                    roleGrant.UserId,
                    roleGrant.RoleId,
                    roleGrant.RoleName,
                    roleGrant.PermissionId,
                    permission.Name))
            .ToListAsync(cancellationToken);
        var overridesByUserPermission = overrides.ToDictionary(
            item => (item.UserId, item.PermissionId),
            item => item.State);
        var roleGrantsByUserPermission = roleGrants
            .GroupBy(item => (item.UserId, item.PermissionId))
            .ToDictionary(
                group => group.Key,
                group => group
                    .Select(item => new FoundationEffectivePermissionRoleGrantDto(
                        item.RoleId,
                        item.RoleName,
                        item.PermissionName))
                    .OrderBy(item => item.RoleName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(item => item.PermissionName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(item => item.RoleId)
                    .ToArray());

        var isSelf = currentUser.UserId == id;
        var canAssign = await permissionChecker.IsGrantedAsync(FoundationPermissionNames.UsersAssignPermissions, cancellationToken);
        var editDisabledReason = isSelf
            ? "Editing your own direct permission overrides is blocked by Foundation self-protection."
            : canAssign
                ? null
                : $"Requires {FoundationPermissionNames.UsersAssignPermissions}.";
        var canEdit = editDisabledReason is null;
        var permissionDetails = evaluations
            .Select(evaluation =>
            {
                var explanation = BuildUserEffectivePermissionExplanation(
                    id,
                    evaluation,
                    overridesByUserPermission,
                    roleGrantsByUserPermission);
                var directOverrideState = overridesByUserPermission.GetValueOrDefault((id, evaluation.RequestedPermission.Id));
                var inheritedReadOnlyReason = explanation.GrantingRoles.Count > 0 ||
                                              explanation.SourceKind == FoundationEffectivePermissionSourceKind.CompatibilitySuperPermission
                    ? "Inherited role and compatibility sources are read-only here. Change role permissions or assignments to update inherited access."
                    : null;
                return new FoundationUserEffectivePermissionDto(
                    new FoundationPermissionDto(
                        evaluation.RequestedPermission.Id,
                        evaluation.RequestedPermission.Name,
                        evaluation.RequestedPermission.DisplayName,
                        evaluation.RequestedPermission.Description,
                        evaluation.RequestedPermission.Group,
                        evaluation.RequestedPermission.IsSystemPermission,
                        evaluation.RequestedPermission.IsActive,
                        evaluation.RequestedPermission.IsDeleted),
                    explanation,
                    directOverrideState,
                    explanation.Effective,
                    explanation.SourceKind,
                    explanation.SourcePermissionName,
                    explanation.GrantingRoles,
                    explanation.DirectGrantPresent,
                    explanation.DirectDenialPresent,
                    explanation.CompatibilitySuperPermissionName,
                    explanation.CompatibilityDirectGrantPresent,
                    explanation.CompatibilityDirectDenialPresent,
                    canEdit,
                    editDisabledReason,
                    inheritedReadOnlyReason,
                    explanation.FalseReason);
            })
            .ToArray();

        return new FoundationUserPermissionDetailDto(
            await MapUserAsync(user, cancellationToken),
            canEdit,
            editDisabledReason,
            permissionDetails);
    }

    public async Task<FoundationUserDto?> SetUserPermissionsAsync(
        Guid id,
        SetUserPermissionsRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return null;
        }

        RejectCurrentUserAction(
            id,
            "Permission override change rejected",
            "Changing your own direct permission overrides is disabled in this Foundation user-management workflow.");

        var requestedOverrides = NormalizeUserPermissionOverrides(request.Permissions);
        var requestedNames = requestedOverrides.Keys.ToArray();
        var availablePermissions = await db.Permissions
            .Where(permission => permission.IsActive && !permission.IsDeleted)
            .ToListAsync(cancellationToken);
        var permissionsByName = availablePermissions.ToDictionary(permission => permission.Name, StringComparer.OrdinalIgnoreCase);
        var unknownPermissionNames = requestedNames
            .Where(permissionName => !permissionsByName.ContainsKey(permissionName))
            .ToArray();
        if (unknownPermissionNames.Length > 0)
        {
            throw ValidationProblem($"Unknown, inactive, or deleted permission names: {string.Join(", ", unknownPermissionNames)}.");
        }

        var requestedPermissionIds = requestedNames
            .Select(permissionName => permissionsByName[permissionName].Id)
            .ToHashSet();
        var existing = await db.UserPermissions
            .Where(item => item.UserId == id)
            .ToListAsync(cancellationToken);
        var roleGrantedPermissionIds = await db.UserRoles.AsNoTracking()
            .Where(item => item.UserId == id)
            .Join(
                db.RolePermissions.AsNoTracking(),
                userRole => userRole.RoleId,
                rolePermission => rolePermission.RoleId,
                (_, rolePermission) => rolePermission.PermissionId)
            .ToListAsync(cancellationToken);
        var previousPermissionIds = existing.Select(item => item.PermissionId).ToArray();
        var previousPermissionNames = previousPermissionIds.Length == 0
            ? []
            : await db.Permissions.AsNoTracking()
                .Where(permission => previousPermissionIds.Contains(permission.Id))
                .OrderBy(permission => permission.Name)
                .Select(permission => permission.Name)
                .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;

        // Snapshot the effective permissions before changing the tracked direct
        // overrides. A denied-to-granted transition must be treated as an elevation.
        var effectiveBefore = roleGrantedPermissionIds
            .Concat(existing.Where(item => item.State == FoundationPermissionState.Granted).Select(item => item.PermissionId))
            .Except(existing.Where(item => item.State == FoundationPermissionState.Denied).Select(item => item.PermissionId))
            .ToHashSet();

        db.UserPermissions.RemoveRange(existing.Where(item => !requestedPermissionIds.Contains(item.PermissionId)));
        foreach (var permissionName in requestedNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
        {
            var permission = permissionsByName[permissionName];
            var state = requestedOverrides[permissionName];
            var item = existing.FirstOrDefault(existingItem => existingItem.PermissionId == permission.Id);
            if (item is null)
            {
                db.UserPermissions.Add(new FoundationUserPermission
                {
                    UserId = id,
                    PermissionId = permission.Id,
                    State = state,
                    CreatedAtUtc = now
                });
            }
            else
            {
                item.State = state;
                item.UpdatedAtUtc = now;
            }
        }

        var directGrantNames = requestedOverrides
            .Where(item => item.Value == FoundationPermissionState.Granted)
            .Select(item => item.Key)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var directDenialNames = requestedOverrides
            .Where(item => item.Value == FoundationPermissionState.Denied)
            .Select(item => item.Key)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var effectiveAfter = roleGrantedPermissionIds
            .Concat(requestedOverrides
                .Where(item => item.Value == FoundationPermissionState.Granted)
                .Select(item => permissionsByName[item.Key].Id))
            .Except(requestedOverrides
                .Where(item => item.Value == FoundationPermissionState.Denied)
                .Select(item => permissionsByName[item.Key].Id))
            .ToHashSet();
        var permissionElevation = effectiveAfter.Except(effectiveBefore).Any();
        user.ClearPendingCredentialProof();
        if (permissionElevation)
        {
            user.PasswordChangeRequired = true;
            user.NormalAccessTokenVersion = Guid.NewGuid().ToString("N");
            user.UpdatedAtUtc = now;
            user.ConcurrencyStamp = NewConcurrencyStamp();
            await tokenService.RevokeActiveRefreshTokensInCurrentUnitOfWorkAsync(
                user.Id,
                FoundationJwtTokenService.PasswordChangeRequiredReason,
                cancellationToken);
        }
        await WriteAuditAsync(
            "foundation.identity.user.permissionsChanged",
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                PreviousPermissionNames = previousPermissionNames,
                NewPermissionNames = requestedNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray(),
                DirectGrantPermissionNames = directGrantNames,
                DirectDenialPermissionNames = directDenialNames,
                ChangeRequired = permissionElevation,
                ChangeReason = permissionElevation ? "permissionElevation" : null
            },
            cancellationToken);

        return await MapUserAsync(user, cancellationToken);
    }

    public async Task<ResetUserPermissionsResultDto?> ResetUserPermissionsAsync(
        Guid id,
        ResetUserPermissionsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.Confirm)
        {
            throw ValidationProblem("Reset confirmation is required.");
        }

        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return null;
        }

        RejectCurrentUserAction(
            id,
            "Permission override reset rejected",
            "Resetting your own direct permission overrides is disabled in this Foundation user-management workflow.");

        var existing = await db.UserPermissions
            .Where(item => item.UserId == id)
            .ToListAsync(cancellationToken);
        var existingPermissionIds = existing.Select(item => item.PermissionId).ToArray();
        var permissionNamesById = existingPermissionIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Permissions.AsNoTracking()
                .Where(permission => existingPermissionIds.Contains(permission.Id))
                .ToDictionaryAsync(permission => permission.Id, permission => permission.Name, cancellationToken);
        var removedOverrides = existing
            .Select(item => new
            {
                PermissionName = permissionNamesById.GetValueOrDefault(item.PermissionId) ?? item.PermissionId.ToString(),
                item.State
            })
            .OrderBy(item => item.PermissionName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var removedPermissionNames = removedOverrides
            .Select(item => item.PermissionName)
            .ToArray();
        var removedDirectGrantPermissionNames = removedOverrides
            .Where(item => item.State == FoundationPermissionState.Granted)
            .Select(item => item.PermissionName)
            .ToArray();
        var removedDirectDenialPermissionNames = removedOverrides
            .Where(item => item.State == FoundationPermissionState.Denied)
            .Select(item => item.PermissionName)
            .ToArray();
        var completedAtUtc = DateTime.UtcNow;
        user.ClearPendingCredentialProof();

        if (existing.Count > 0)
        {
            db.UserPermissions.RemoveRange(existing);
        }

        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "foundation.identity.user.permissionsReset",
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                TargetUserId = user.Id,
                TargetUserName = user.UserName ?? user.Email,
                RemovedOverrideCount = removedOverrides.Length,
                RemovedDirectGrantCount = removedDirectGrantPermissionNames.Length,
                RemovedDirectDenialCount = removedDirectDenialPermissionNames.Length,
                RemovedPermissionNames = removedPermissionNames,
                RemovedDirectGrantPermissionNames = removedDirectGrantPermissionNames,
                RemovedDirectDenialPermissionNames = removedDirectDenialPermissionNames,
                Outcome = "Success"
            },
            cancellationToken);

        return new ResetUserPermissionsResultDto(
            await MapUserAsync(user, cancellationToken),
            removedOverrides.Length,
            removedDirectGrantPermissionNames.Length,
            removedDirectDenialPermissionNames.Length,
            removedPermissionNames,
            removedDirectGrantPermissionNames,
            removedDirectDenialPermissionNames,
            completedAtUtc);
    }

    public async Task<bool> ResetUserTwoFactorAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return false;
        }

        RejectCurrentUserAction(
            id,
            "Two-factor reset rejected",
            "Resetting your own two-factor setup is disabled in this Foundation user-management workflow.");

        user.ClearPendingCredentialProof();
        var disableResult = await userManager.SetTwoFactorEnabledAsync(user, false);
        ThrowIfFailed(disableResult);
        var resetResult = await userManager.ResetAuthenticatorKeyAsync(user);
        ThrowIfFailed(resetResult);
        user.TwoFactorEnrollmentCompletedAtUtc = null;
        user.UpdatedAtUtc = DateTime.UtcNow;
        ThrowIfFailed(await userManager.UpdateAsync(user));
        await WriteAuditAsync(
            "foundation.identity.user.twoFactorReset",
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                user.TwoFactorRequired
            },
            cancellationToken);

        return true;
    }

    public async Task<FoundationUserDto?> RequireUserTwoFactorAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null || user.IsDeleted)
        {
            return null;
        }

        if (!user.TwoFactorRequired)
        {
            var now = DateTime.UtcNow;
            user.ClearPendingCredentialProof();
            user.TwoFactorRequired = true;
            user.TwoFactorRequiredAtUtc = now;
            user.UpdatedAtUtc = now;
            ThrowIfFailed(await userManager.UpdateAsync(user));

            await WriteAuditAsync(
                "foundation.identity.user.twoFactorRequiredChanged",
                "User",
                user.Id.ToString(),
                user.UserName ?? user.Email,
                new
                {
                    user.TwoFactorRequired,
                    user.TwoFactorRequiredAtUtc
                },
                cancellationToken);
        }

        return await MapUserAsync(user, cancellationToken);
    }

    public async Task<RequireTwoFactorForUsersResultDto> RequireTwoFactorForAllUsersAsync(
        CancellationToken cancellationToken = default)
    {
        var users = await db.Users
            .Where(user => !user.IsDeleted && user.IsActive)
            .ToListAsync(cancellationToken);
        var skippedDeleted = await db.Users.CountAsync(user => user.IsDeleted, cancellationToken);
        var skippedInactive = await db.Users.CountAsync(user => !user.IsDeleted && !user.IsActive, cancellationToken);
        var alreadyRequired = users.Count(user => user.TwoFactorRequired);
        var now = DateTime.UtcNow;
        var updated = 0;

        foreach (var user in users.Where(user => !user.TwoFactorRequired))
        {
            user.TwoFactorRequired = true;
            user.TwoFactorRequiredAtUtc = now;
            user.UpdatedAtUtc = now;
            updated++;
        }

        if (updated > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        var result = new RequireTwoFactorForUsersResultDto(
            users.Count,
            updated,
            alreadyRequired,
            skippedInactive,
            skippedDeleted);

        await WriteAuditAsync(
            "foundation.identity.users.twoFactorRequireAll",
            "User",
            targetId: null,
            targetDisplayName: "eligible users",
            result,
            cancellationToken);

        return result;
    }

    public async Task<PagedResult<FoundationRoleDto>> ListRolesAsync(
        RoleListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var skip = Math.Max(0, filter.Skip ?? 0);
        var take = ClampTake(filter.Take ?? 50);
        var filteredRoles = ApplyRoleFilters(db.Roles.AsNoTracking(), filter);
        var total = await filteredRoles.CountAsync(cancellationToken);
        var query = ProjectRoleSummaries(filteredRoles);
        var roles = await ApplyRoleSort(query, filter.SortBy, filter.SortDirection)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
        var roleIds = roles.Select(role => role.Id).ToArray();
        var permissionsByRole = await LoadPermissionNamesByRoleAsync(roleIds, cancellationToken);
        var items = roles
            .Select(role => MapRoleSummary(role, permissionsByRole.GetValueOrDefault(role.Id) ?? []))
            .ToList();

        return new PagedResult<FoundationRoleDto>(items, total, skip, take);
    }

    public async Task<FoundationRoleDto?> GetRoleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var role = await db.Roles.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        return role is null ? null : await MapRoleAsync(role, cancellationToken);
    }

    public async Task<FoundationRoleDto> CreateRoleAsync(
        CreateFoundationRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        var name = NormalizeRequiredRoleName(request.Name);
        var description = NormalizeOptionalRoleText(request.Description, "Description", 512);
        await RequireUniqueRoleNameAsync(name, excludedRoleId: null, cancellationToken);

        var role = new FoundationRole
        {
            Id = Guid.NewGuid(),
            Name = name,
            Description = description,
            IsActive = request.IsActive,
            CreatedAtUtc = DateTime.UtcNow
        };
        var result = await roleManager.CreateAsync(role);
        ThrowIfFailed(result);
        await WriteAuditAsync(
            "foundation.identity.role.created",
            "Role",
            role.Id.ToString(),
            role.Name,
            new
            {
                Name = name,
                Description = description,
                request.IsActive
            },
            cancellationToken);

        return await MapRoleAsync(role, cancellationToken);
    }

    public async Task<FoundationRoleDto?> UpdateRoleAsync(
        Guid id,
        UpdateFoundationRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        var role = await roleManager.FindByIdAsync(id.ToString());
        if (role is null)
        {
            return null;
        }

        RequireMatchingConcurrencyStamp(request.ConcurrencyStamp, role.ConcurrencyStamp, "role");

        var name = request.Name is null ? NormalizeRequiredRoleName(role.Name) : NormalizeRequiredRoleName(request.Name);
        var descriptionUpdate = ResolveOptionalFieldUpdate(
            request.DescriptionIntent,
            request.Description,
            role.Description,
            value => NormalizeRequiredRoleDescription(value, 512),
            value => !string.IsNullOrWhiteSpace(value),
            "Description");
        var description = descriptionUpdate.NewValue;

        if (role.IsSystemRole && !string.Equals(name, role.Name, StringComparison.Ordinal))
        {
            throw ValidationProblem("System roles cannot be renamed.");
        }

        if (IsAdminRole(role) && request.IsActive == false)
        {
            throw ValidationProblem("The Admin role cannot be disabled in this workflow.");
        }

        await RequireUniqueRoleNameAsync(name, id, cancellationToken);

        role.Name = name;
        role.Description = description;
        role.IsActive = request.IsActive ?? role.IsActive;
        role.UpdatedAtUtc = DateTime.UtcNow;
        var result = await roleManager.UpdateAsync(role);
        ThrowIfFailed(result);
        await WriteAuditAsync(
            "foundation.identity.role.updated",
            "Role",
            role.Id.ToString(),
            role.Name,
            new
            {
                Name = name,
                Description = description,
                request.IsActive,
                DescriptionIntent = descriptionUpdate.Intent,
                PreviousDescription = descriptionUpdate.PreviousValue,
                NewDescription = descriptionUpdate.NewValue
            },
            cancellationToken);

        return await MapRoleAsync(role, cancellationToken);
    }

    public Task<bool> SoftDeleteRoleAsync(Guid id, CancellationToken cancellationToken = default) =>
        SetRoleDeletedAsync(id, true, cancellationToken);

    public Task<bool> RestoreRoleAsync(Guid id, CancellationToken cancellationToken = default) =>
        SetRoleDeletedAsync(id, false, cancellationToken);

    public async Task<FoundationRoleDto?> SetRolePermissionsAsync(
        Guid id,
        SetRolePermissionsRequest request,
        CancellationToken cancellationToken = default)
    {
        var role = await db.Roles.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (role is null)
        {
            return null;
        }

        if (!role.IsActive || role.IsDeleted)
        {
            throw ValidationProblem($"Role '{role.Name ?? id.ToString()}' is not active and cannot be assigned permissions.");
        }

        var permissionNames = NormalizePermissionNames(request.PermissionNames);
        if (IsAdminRole(role) && !RetainsRolePermissionManagement(permissionNames))
        {
            throw ValidationProblem("The Admin role must retain foundation.identity.manage or foundation.roles.manage.");
        }

        var existing = await db.RolePermissions
            .Where(item => item.RoleId == id)
            .ToListAsync(cancellationToken);
        var existingPermissionIds = existing
            .Select(item => item.PermissionId)
            .ToHashSet();
        var allowedPermissions = await db.Permissions
            .Where(permission =>
                (permission.IsActive && !permission.IsDeleted) ||
                existingPermissionIds.Contains(permission.Id))
            .ToListAsync(cancellationToken);
        var permissionsByName = allowedPermissions.ToDictionary(permission => permission.Name, StringComparer.OrdinalIgnoreCase);
        var unknownPermissionNames = permissionNames
            .Where(permissionName => !permissionsByName.ContainsKey(permissionName))
            .ToArray();
        if (unknownPermissionNames.Length > 0)
        {
            throw ValidationProblem($"Unknown permission names: {string.Join(", ", unknownPermissionNames)}.");
        }

        var permissions = permissionNames
            .Select(permissionName => permissionsByName[permissionName])
            .OrderBy(permission => permission.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(permission => permission.Name, StringComparer.Ordinal)
            .ToArray();
        IReadOnlyList<string> previousPermissionNames = existingPermissionIds.Count == 0
            ? []
            : await db.Permissions.AsNoTracking()
                .Where(permission => existingPermissionIds.Contains(permission.Id))
                .OrderBy(permission => permission.Name)
                .Select(permission => permission.Name)
                .ToListAsync(cancellationToken);
        db.RolePermissions.RemoveRange(existing);
        foreach (var permission in permissions)
        {
            db.RolePermissions.Add(new FoundationRolePermission
            {
                RoleId = id,
                PermissionId = permission.Id,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "foundation.identity.role.permissionsChanged",
            "Role",
            role.Id.ToString(),
            role.Name,
            new
            {
                PreviousPermissionNames = previousPermissionNames,
                NewPermissionNames = permissions.Select(permission => permission.Name).ToArray()
            },
            cancellationToken);

        return await MapRoleAsync(role, cancellationToken);
    }

    public async Task<PagedResult<FoundationCompanyDto>> ListCompaniesAsync(
        CompanyListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = db.Companies.AsNoTracking();
        if (filter.IncludeDeleted != true)
        {
            query = query.Where(company => !company.IsDeleted);
        }

        if (filter.IsActive is not null)
        {
            query = query.Where(company => company.IsActive == filter.IsActive.Value);
        }

        if (filter.AssignableOnly == true)
        {
            query = query.Where(company =>
                company.Kind == FoundationCompanyNodeKind.Company &&
                company.IsActive &&
                !company.IsDeleted);
        }
        else if (filter.Kind is not null)
        {
            var kind = NormalizeCompanyKindFilter(filter.Kind.Value);
            query = query.Where(company => company.Kind == kind);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(company =>
                company.Name.Contains(search) ||
                (company.DisplayName != null && company.DisplayName.Contains(search)) ||
                (company.ExternalCode != null && company.ExternalCode.Contains(search)));
        }

        var skip = Math.Max(0, filter.Skip ?? 0);
        var take = ClampTake(filter.Take ?? 50);
        var total = await query.CountAsync(cancellationToken);
        var companies = await query
            .OrderBy(company => company.Name)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
        var items = await MapCompaniesAsync(
            companies,
            includeDeletedChildren: filter.IncludeDeleted == true,
            childIsActiveFilter: filter.IsActive,
            cancellationToken);

        return new PagedResult<FoundationCompanyDto>(items, total, skip, take);
    }

    public async Task<FoundationCompanyDto?> GetCompanyAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var company = await db.Companies.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        return company is null ? null : await MapCompanyAsync(company, cancellationToken);
    }

    public async Task<FoundationCompanyDto> CreateCompanyAsync(
        CreateFoundationCompanyRequest request,
        CancellationToken cancellationToken = default)
    {
        var name = NormalizeRequiredCompanyName(request.Name);
        var kind = NormalizeCompanyKind(request.Kind);
        var displayName = NormalizeOptionalCompanyText(request.DisplayName, "Display name", 256);
        var externalCode = NormalizeOptionalCompanyText(request.ExternalCode, "External code", 128);
        var parentCompanyId = NormalizeCompanyParentId(request.ParentCompanyId);
        await RequireUniqueCompanyNameAsync(name, excludedCompanyId: null, cancellationToken);
        var parentCompany = await ResolveAssignableParentCompanyAsync(parentCompanyId, cancellationToken);

        var company = new FoundationCompany
        {
            Id = Guid.NewGuid(),
            Name = name,
            Kind = kind,
            ParentCompanyId = parentCompanyId,
            DisplayName = displayName,
            ExternalCode = externalCode,
            IsActive = request.IsActive,
            ConcurrencyStamp = NewConcurrencyStamp(),
            CreatedAtUtc = DateTime.UtcNow
        };
        db.Companies.Add(company);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "foundation.identity.company.created",
            GetCompanyAuditTargetType(company),
            company.Id.ToString(),
            company.DisplayName ?? company.Name,
            new
            {
                Name = name,
                Kind = kind.ToString(),
                DisplayName = displayName,
                ExternalCode = externalCode,
                ParentCompanyId = parentCompany?.Id,
                ParentCompanyName = parentCompany is null ? null : GetCompanyDisplayName(parentCompany),
                request.IsActive
            },
            cancellationToken);

        return await MapCompanyAsync(company, cancellationToken);
    }

    public async Task<FoundationCompanyDto?> UpdateCompanyAsync(
        Guid id,
        UpdateFoundationCompanyRequest request,
        CancellationToken cancellationToken = default)
    {
        var company = await db.Companies.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (company is null)
        {
            return null;
        }

        company.ConcurrencyStamp ??= NewConcurrencyStamp();
        RequireMatchingConcurrencyStamp(request.ConcurrencyStamp, company.ConcurrencyStamp, "company");

        var name = request.Name is null ? company.Name : NormalizeRequiredCompanyName(request.Name);
        var displayName = request.DisplayName is null
            ? company.DisplayName
            : NormalizeOptionalCompanyText(request.DisplayName, "Display name", 256);
        var externalCode = request.ExternalCode is null
            ? company.ExternalCode
            : NormalizeOptionalCompanyText(request.ExternalCode, "External code", 128);
        await RequireUniqueCompanyNameAsync(name, id, cancellationToken);
        var parentCompany = await GetParentCompanyAsync(company.ParentCompanyId, cancellationToken);

        company.Name = name;
        company.DisplayName = displayName;
        company.ExternalCode = externalCode;
        company.IsActive = request.IsActive ?? company.IsActive;
        company.ConcurrencyStamp = NewConcurrencyStamp();
        company.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "foundation.identity.company.updated",
            GetCompanyAuditTargetType(company),
            company.Id.ToString(),
            company.DisplayName ?? company.Name,
            new
            {
                Name = name,
                Kind = company.Kind.ToString(),
                DisplayName = displayName,
                ExternalCode = externalCode,
                ParentCompanyId = parentCompany?.Id,
                ParentCompanyName = parentCompany is null ? null : GetCompanyDisplayName(parentCompany),
                request.IsActive
            },
            cancellationToken);

        return await MapCompanyAsync(company, cancellationToken);
    }

    public Task<bool> SoftDeleteCompanyAsync(Guid id, CancellationToken cancellationToken = default) =>
        SetCompanyDeletedAsync(id, true, cancellationToken);

    public Task<bool> RestoreCompanyAsync(Guid id, CancellationToken cancellationToken = default) =>
        SetCompanyDeletedAsync(id, false, cancellationToken);

    public async Task<FoundationCompanyBranchLifecyclePreviewDto?> PreviewCompanyBranchLifecycleAsync(
        Guid id,
        FoundationCompanyBranchLifecycleOperation operation,
        CancellationToken cancellationToken = default)
    {
        RequireDefinedBranchLifecycleOperation(operation);
        var impact = await BuildCompanyBranchLifecycleImpactAsync(id, operation, trackChanges: false, cancellationToken);
        return impact?.Preview;
    }

    public Task<FoundationCompanyBranchLifecycleResultDto?> ArchiveCompanyBranchAsync(
        Guid id,
        FoundationCompanyBranchLifecycleRequest request,
        CancellationToken cancellationToken = default) =>
        MutateCompanyBranchLifecycleAsync(id, FoundationCompanyBranchLifecycleOperation.Archive, request, cancellationToken);

    public Task<FoundationCompanyBranchLifecycleResultDto?> RestoreCompanyBranchAsync(
        Guid id,
        FoundationCompanyBranchLifecycleRequest request,
        CancellationToken cancellationToken = default) =>
        MutateCompanyBranchLifecycleAsync(id, FoundationCompanyBranchLifecycleOperation.Restore, request, cancellationToken);

    public async Task<IReadOnlyList<FoundationCompanyTreeNodeDto>> ListCompanyTreeAsync(
        CompanyTreeFilter filter,
        CancellationToken cancellationToken = default)
    {
        var includeDeleted = filter.IncludeDeleted == true;
        var includeInactive = filter.IncludeInactive != false;
        var includeCounts = filter.IncludeCounts != false;
        var search = NormalizeCompanyTreeSearch(filter.Search);

        var query = db.Companies.AsNoTracking();
        if (!includeDeleted)
        {
            query = query.Where(company => !company.IsDeleted);
        }

        if (!includeInactive)
        {
            query = query.Where(company => company.IsActive);
        }

        var companies = await query
            .OrderBy(company => company.ParentCompanyId)
            .ThenBy(company => company.Name)
            .ThenBy(company => company.Id)
            .ToListAsync(cancellationToken);

        if (companies.Count == 0)
        {
            return [];
        }

        var companyIds = companies.Select(company => company.Id).ToHashSet();
        var assignedUserCounts = includeCounts
            ? await GetAssignedUserCountsAsync(companyIds, cancellationToken)
            : new Dictionary<Guid, int>();
        var parentNames = await GetParentCompanyNamesAsync(companies, cancellationToken);
        var sources = companies
            .Select(company => new CompanyTreeSource(
                company,
                includeCounts ? assignedUserCounts.GetValueOrDefault(company.Id) : 0,
                parentNames.GetValueOrDefault(company.ParentCompanyId ?? Guid.Empty)))
            .ToDictionary(source => source.Company.Id);
        var childrenByParent = companies
            .Where(company => company.ParentCompanyId is not null && sources.ContainsKey(company.ParentCompanyId.Value))
            .GroupBy(company => company.ParentCompanyId!.Value)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<CompanyTreeSource>)group
                    .OrderBy(company => company.Name)
                    .ThenBy(company => company.Id)
                    .Select(company => sources[company.Id])
                    .ToArray());

        var roots = companies
            .Where(company => company.ParentCompanyId is null || !sources.ContainsKey(company.ParentCompanyId.Value))
            .OrderBy(company => company.Name)
            .ThenBy(company => company.Id)
            .Select(company => sources[company.Id])
            .ToArray();

        var tree = roots
            .Select(root => BuildCompanyTreeNode(root, childrenByParent, depth: 0, includeCounts))
            .ToArray();

        if (string.IsNullOrWhiteSpace(search))
        {
            return tree;
        }

        return tree
            .Select(node => PruneCompanyTreeForSearch(node, search))
            .Where(node => node is not null)
            .Cast<FoundationCompanyTreeNodeDto>()
            .ToArray();
    }

    public async Task<FoundationCompanyDto?> SetCompanyParentAsync(
        Guid id,
        SetFoundationCompanyParentRequest request,
        CancellationToken cancellationToken = default)
    {
        await CompanyHierarchyProcessLock.WaitAsync(cancellationToken);
        try
        {
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                if (!db.Database.IsRelational())
                {
                    return await SetCompanyParentLockedAsync(id, request, cancellationToken);
                }

                await using var transaction = await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

                await AcquireAssignmentDatabaseLockAsync(
                    transaction,
                    SqlServerCompanyHierarchyLockResource,
                    "Company hierarchy conflict",
                    "Another company hierarchy change is in progress. Refresh and try again.",
                    "https://foundation.dotnet/problems/company-hierarchy-conflict",
                    cancellationToken);
                var result = await SetCompanyParentLockedAsync(id, request, cancellationToken);

                await transaction.CommitAsync(cancellationToken);
                return result;
            });
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new FoundationProblemException(
                StatusCodes.Status409Conflict,
                "Company hierarchy conflict",
                "Company hierarchy changed while this request was processing. Refresh and try again.",
                "https://foundation.dotnet/problems/company-hierarchy-conflict",
                new Dictionary<string, object?> { ["error"] = exception.GetType().Name });
        }
        finally
        {
            CompanyHierarchyProcessLock.Release();
        }
    }

    public async Task<FoundationCompanyDto?> SetCompanyKindAsync(
        Guid id,
        SetFoundationCompanyKindRequest request,
        CancellationToken cancellationToken = default)
    {
        await CompanyHierarchyProcessLock.WaitAsync(cancellationToken);
        try
        {
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                if (!db.Database.IsRelational())
                {
                    return await SetCompanyKindLockedAsync(id, request, cancellationToken);
                }

                await using var transaction = await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

                await AcquireAssignmentDatabaseLockAsync(
                    transaction,
                    SqlServerCompanyHierarchyLockResource,
                    "Company hierarchy conflict",
                    "Another company hierarchy change is in progress. Refresh and try again.",
                    "https://foundation.dotnet/problems/company-hierarchy-conflict",
                    cancellationToken);
                var result = await SetCompanyKindLockedAsync(id, request, cancellationToken);

                await transaction.CommitAsync(cancellationToken);
                return result;
            });
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new FoundationProblemException(
                StatusCodes.Status409Conflict,
                "Company hierarchy conflict",
                "Company hierarchy changed while this request was processing. Refresh and try again.",
                "https://foundation.dotnet/problems/company-hierarchy-conflict",
                new Dictionary<string, object?> { ["error"] = exception.GetType().Name });
        }
        finally
        {
            CompanyHierarchyProcessLock.Release();
        }
    }

    private async Task<FoundationCompanyBranchLifecycleResultDto?> MutateCompanyBranchLifecycleAsync(
        Guid id,
        FoundationCompanyBranchLifecycleOperation operation,
        FoundationCompanyBranchLifecycleRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireDefinedBranchLifecycleOperation(operation);

        await CompanyHierarchyProcessLock.WaitAsync(cancellationToken);
        try
        {
            var strategy = db.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                if (!db.Database.IsRelational())
                {
                    return await MutateCompanyBranchLifecycleLockedAsync(id, operation, request, cancellationToken);
                }

                await using var transaction = await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

                await AcquireAssignmentDatabaseLockAsync(
                    transaction,
                    SqlServerCompanyHierarchyLockResource,
                    "Company hierarchy conflict",
                    "Another company hierarchy change is in progress. Refresh and try again.",
                    "https://foundation.dotnet/problems/company-hierarchy-conflict",
                    cancellationToken);
                var result = await MutateCompanyBranchLifecycleLockedAsync(id, operation, request, cancellationToken);

                await transaction.CommitAsync(cancellationToken);
                return result;
            });
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new FoundationProblemException(
                StatusCodes.Status409Conflict,
                "Company hierarchy conflict",
                "Company hierarchy changed while this request was processing. Refresh and try again.",
                "https://foundation.dotnet/problems/company-hierarchy-conflict",
                new Dictionary<string, object?> { ["error"] = exception.GetType().Name });
        }
        finally
        {
            CompanyHierarchyProcessLock.Release();
        }
    }

    private async Task<FoundationCompanyBranchLifecycleResultDto?> MutateCompanyBranchLifecycleLockedAsync(
        Guid id,
        FoundationCompanyBranchLifecycleOperation operation,
        FoundationCompanyBranchLifecycleRequest request,
        CancellationToken cancellationToken)
    {
        var impact = await BuildCompanyBranchLifecycleImpactAsync(id, operation, trackChanges: true, cancellationToken);
        if (impact is null)
        {
            return null;
        }

        ValidateCompanyBranchLifecycleRequest(request, impact.Preview);

        var blockReason = operation == FoundationCompanyBranchLifecycleOperation.Archive
            ? impact.Preview.ArchiveBlockReason
            : impact.Preview.RestoreBlockReason;
        if (!string.IsNullOrWhiteSpace(blockReason))
        {
            throw ValidationProblem(blockReason);
        }

        var now = DateTime.UtcNow;
        var isArchive = operation == FoundationCompanyBranchLifecycleOperation.Archive;
        foreach (var company in impact.AffectedCompanies)
        {
            company.IsDeleted = isArchive;
            if (isArchive)
            {
                company.IsActive = false;
            }

            company.DeletedAtUtc = isArchive ? now : null;
            company.ConcurrencyStamp = NewConcurrencyStamp();
            company.UpdatedAtUtc = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        await WriteBranchLifecycleAuditAsync(impact, operation, cancellationToken);

        return new FoundationCompanyBranchLifecycleResultDto(operation, impact.Preview, now);
    }

    public async Task<IReadOnlyList<FoundationPermissionDto>> ListPermissionsAsync(CancellationToken cancellationToken = default) =>
        await db.Permissions.AsNoTracking()
            .Where(permission => permission.IsActive && !permission.IsDeleted)
            .OrderBy(permission => permission.Group)
            .ThenBy(permission => permission.Name)
            .Select(permission => new FoundationPermissionDto(
                permission.Id,
                permission.Name,
                permission.DisplayName,
                permission.Description,
                permission.Group,
                permission.IsSystemPermission,
                permission.IsActive,
                permission.IsDeleted))
            .ToListAsync(cancellationToken);

    public async Task<FoundationEffectivePermissionQueryResultDto> QueryEffectivePermissionsAsync(
        FoundationEffectivePermissionQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var context = await ResolveEffectivePermissionRequestContextAsync(request, cancellationToken);
        var matchingUserIds = await ResolveMatchingEffectiveUserIdsAsync(context, cancellationToken);
        var userQuery = ApplyEffectivePermissionUserSearch(
                db.Users.AsNoTracking().Where(user => user.IsActive && !user.IsDeleted),
                context.Search)
            .Where(user => matchingUserIds.Contains(user.Id));
        var userTotal = await userQuery.CountAsync(cancellationToken);
        var users = await ApplyEffectivePermissionUserSort(
                userQuery,
                context.UserSortBy,
                context.UserSortDirection)
            .Skip(context.UserSkip)
            .Take(context.UserTake)
            .ToListAsync(cancellationToken);
        var userItems = await MapEffectivePermissionUsersAsync(users, context.Evaluations, cancellationToken);

        var matchingRoleIds = await ResolveMatchingEffectiveRoleIdsAsync(context, cancellationToken);
        var roleQuery = ApplyEffectivePermissionRoleSearch(
                db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsDeleted),
                context.Search)
            .Where(role => matchingRoleIds.Contains(role.Id));
        var roleTotal = await roleQuery.CountAsync(cancellationToken);
        var roles = await ApplyEffectivePermissionRoleSort(
                roleQuery,
                context.RoleSortBy,
                context.RoleSortDirection)
            .Skip(context.RoleSkip)
            .Take(context.RoleTake)
            .ToListAsync(cancellationToken);
        var roleItems = await MapEffectivePermissionRolesAsync(roles, context.Evaluations, cancellationToken);

        return new FoundationEffectivePermissionQueryResultDto(
            context.RequestedPermissions,
            context.MatchMode,
            new PagedResult<FoundationEffectivePermissionUserDto>(
                userItems,
                userTotal,
                context.UserSkip,
                context.UserTake),
            new PagedResult<FoundationEffectivePermissionRoleDto>(
                roleItems,
                roleTotal,
                context.RoleSkip,
                context.RoleTake),
            new FoundationEffectivePermissionSummaryDto(
                context.RequestedPermissions.Count,
                userTotal,
                roleTotal));
    }

    private async Task<EffectivePermissionRequestContext> ResolveEffectivePermissionRequestContextAsync(
        FoundationEffectivePermissionQueryRequest request,
        CancellationToken cancellationToken)
    {
        var permissionNames = NormalizeEffectivePermissionNames(request.PermissionNames);
        if (permissionNames.Count == 0)
        {
            throw ValidationProblem("At least one permission name is required.");
        }

        if (request.MatchMode is not FoundationPermissionMatchMode.All and not FoundationPermissionMatchMode.Any)
        {
            throw ValidationProblem("Permission match mode must be All or Any.");
        }

        var userSortBy = request.UserSortBy ?? FoundationEffectivePermissionUserSortField.UserName;
        if (userSortBy is not FoundationEffectivePermissionUserSortField.UserName and
            not FoundationEffectivePermissionUserSortField.DisplayName and
            not FoundationEffectivePermissionUserSortField.Email and
            not FoundationEffectivePermissionUserSortField.CreatedAtUtc)
        {
            throw ValidationProblem("User sort field is not supported.");
        }

        var roleSortBy = request.RoleSortBy ?? FoundationEffectivePermissionRoleSortField.Name;
        if (roleSortBy is not FoundationEffectivePermissionRoleSortField.Name and
            not FoundationEffectivePermissionRoleSortField.CreatedAtUtc and
            not FoundationEffectivePermissionRoleSortField.IsSystemRole)
        {
            throw ValidationProblem("Role sort field is not supported.");
        }

        var userSortDirection = ResolveSortDirection(request.UserSortDirection);
        var roleSortDirection = ResolveSortDirection(request.RoleSortDirection);
        var userSkip = Math.Max(0, request.UserSkip ?? 0);
        var userTake = ClampTake(request.UserTake ?? 50);
        var roleSkip = Math.Max(0, request.RoleSkip ?? 0);
        var roleTake = ClampTake(request.RoleTake ?? 50);
        var search = NormalizeEffectivePermissionSearch(request.Search);

        var permissionCatalog = await db.Permissions.AsNoTracking().ToListAsync(cancellationToken);
        var permissionsByName = permissionCatalog.ToDictionary(permission => permission.Name, StringComparer.OrdinalIgnoreCase);
        var missingPermissionNames = permissionNames
            .Where(permissionName =>
                !permissionsByName.TryGetValue(permissionName, out var permission) ||
                !permission.IsActive ||
                permission.IsDeleted)
            .ToArray();
        if (missingPermissionNames.Length > 0)
        {
            throw ValidationProblem(
                $"Unknown, inactive, or deleted permission names: {string.Join(", ", missingPermissionNames)}.");
        }

        var activePermissionsByName = permissionCatalog
            .Where(permission => permission.IsActive && !permission.IsDeleted)
            .ToDictionary(permission => permission.Name, StringComparer.OrdinalIgnoreCase);
        var evaluations = new List<EffectivePermissionEvaluation>(permissionNames.Count);
        var requestedPermissions = new List<FoundationEffectiveRequestedPermissionDto>(permissionNames.Count);
        foreach (var permissionName in permissionNames)
        {
            var permission = activePermissionsByName[permissionName];
            var compatibilityPermissionName = FoundationPermissionNames.GetCompatibilityPermission(permission.Name);
            var compatibilityPermission = compatibilityPermissionName is not null &&
                                          activePermissionsByName.TryGetValue(compatibilityPermissionName, out var compatible)
                ? compatible
                : null;

            evaluations.Add(new EffectivePermissionEvaluation(
                permission,
                compatibilityPermissionName,
                compatibilityPermission));
            requestedPermissions.Add(new FoundationEffectiveRequestedPermissionDto(
                permission.Id,
                permission.Name,
                permission.DisplayName,
                permission.Group,
                permission.Description,
                permission.IsSystemPermission,
                compatibilityPermissionName));
        }

        return new EffectivePermissionRequestContext(
            evaluations,
            requestedPermissions,
            request.MatchMode,
            search,
            userSkip,
            userTake,
            userSortBy,
            userSortDirection,
            roleSkip,
            roleTake,
            roleSortBy,
            roleSortDirection);
    }

    private async Task<Guid[]> ResolveMatchingEffectiveUserIdsAsync(
        EffectivePermissionRequestContext context,
        CancellationToken cancellationToken)
    {
        var permissionIds = GetEffectivePermissionIds(context.Evaluations);
        var overrides = await db.UserPermissions.AsNoTracking()
            .Where(item => permissionIds.Contains(item.PermissionId))
            .Select(item => new EffectivePermissionUserOverrideSource(
                item.UserId,
                item.PermissionId,
                item.State))
            .ToListAsync(cancellationToken);
        var roleGrants = await db.UserRoles.AsNoTracking()
            .Join(
                db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsDeleted),
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => userRole)
            .Join(
                db.RolePermissions.AsNoTracking().Where(rolePermission => permissionIds.Contains(rolePermission.PermissionId)),
                userRole => userRole.RoleId,
                rolePermission => rolePermission.RoleId,
                (userRole, rolePermission) => new EffectivePermissionUserGrantSource(
                    userRole.UserId,
                    rolePermission.PermissionId))
            .ToListAsync(cancellationToken);
        var grantsByPermission = CreatePermissionUserSetMap(permissionIds);
        var denialsByPermission = CreatePermissionUserSetMap(permissionIds);

        foreach (var item in overrides)
        {
            if (item.State == FoundationPermissionState.Granted)
            {
                grantsByPermission[item.PermissionId].Add(item.UserId);
            }
            else if (item.State == FoundationPermissionState.Denied)
            {
                denialsByPermission[item.PermissionId].Add(item.UserId);
            }
        }

        foreach (var item in roleGrants)
        {
            grantsByPermission[item.PermissionId].Add(item.UserId);
        }

        return ResolveMatchingEffectiveIds(
            context.Evaluations,
            context.MatchMode,
            grantsByPermission,
            denialsByPermission);
    }

    private async Task<Guid[]> ResolveMatchingEffectiveRoleIdsAsync(
        EffectivePermissionRequestContext context,
        CancellationToken cancellationToken)
    {
        var permissionIds = GetEffectivePermissionIds(context.Evaluations);
        var roleGrants = await db.RolePermissions.AsNoTracking()
            .Where(rolePermission => permissionIds.Contains(rolePermission.PermissionId))
            .Join(
                db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsDeleted),
                rolePermission => rolePermission.RoleId,
                role => role.Id,
                (rolePermission, role) => new EffectivePermissionRolePermissionSource(
                    rolePermission.RoleId,
                    rolePermission.PermissionId))
            .ToListAsync(cancellationToken);
        var grantsByPermission = CreatePermissionUserSetMap(permissionIds);
        var emptyDenialsByPermission = CreatePermissionUserSetMap(permissionIds);

        foreach (var item in roleGrants)
        {
            grantsByPermission[item.PermissionId].Add(item.RoleId);
        }

        return ResolveMatchingEffectiveIds(
            context.Evaluations,
            context.MatchMode,
            grantsByPermission,
            emptyDenialsByPermission);
    }

    private static Guid[] ResolveMatchingEffectiveIds(
        IReadOnlyList<EffectivePermissionEvaluation> evaluations,
        FoundationPermissionMatchMode matchMode,
        IReadOnlyDictionary<Guid, HashSet<Guid>> grantsByPermission,
        IReadOnlyDictionary<Guid, HashSet<Guid>> denialsByPermission)
    {
        HashSet<Guid>? matchingIds = null;
        foreach (var evaluation in evaluations)
        {
            var effectiveIds = BuildEffectiveIdSet(evaluation, grantsByPermission, denialsByPermission);
            if (matchingIds is null)
            {
                matchingIds = effectiveIds;
                continue;
            }

            if (matchMode == FoundationPermissionMatchMode.Any)
            {
                matchingIds.UnionWith(effectiveIds);
            }
            else
            {
                matchingIds.IntersectWith(effectiveIds);
            }
        }

        return matchingIds?.ToArray() ?? [];
    }

    private static HashSet<Guid> BuildEffectiveIdSet(
        EffectivePermissionEvaluation evaluation,
        IReadOnlyDictionary<Guid, HashSet<Guid>> grantsByPermission,
        IReadOnlyDictionary<Guid, HashSet<Guid>> denialsByPermission)
    {
        var effectiveIds = new HashSet<Guid>(grantsByPermission[evaluation.RequestedPermission.Id]);
        if (evaluation.CompatibilityPermission is not null)
        {
            var compatibilityIds = new HashSet<Guid>(grantsByPermission[evaluation.CompatibilityPermission.Id]);
            compatibilityIds.ExceptWith(denialsByPermission[evaluation.CompatibilityPermission.Id]);
            effectiveIds.UnionWith(compatibilityIds);
        }

        effectiveIds.ExceptWith(denialsByPermission[evaluation.RequestedPermission.Id]);
        return effectiveIds;
    }

    private static Dictionary<Guid, HashSet<Guid>> CreatePermissionUserSetMap(IEnumerable<Guid> permissionIds) =>
        permissionIds.ToDictionary(permissionId => permissionId, _ => new HashSet<Guid>());

    private static IQueryable<FoundationUser> ApplyEffectivePermissionUserSearch(
        IQueryable<FoundationUser> query,
        string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return query;
        }

        var normalizedSearch = search.Trim().ToUpperInvariant();
        return query.Where(user =>
            (user.NormalizedUserName != null && user.NormalizedUserName.Contains(normalizedSearch)) ||
            (user.NormalizedEmail != null && user.NormalizedEmail.Contains(normalizedSearch)) ||
            (user.DisplayName != null && user.DisplayName.ToUpper().Contains(normalizedSearch)) ||
            (user.FirstName != null && user.FirstName.ToUpper().Contains(normalizedSearch)) ||
            (user.LastName != null && user.LastName.ToUpper().Contains(normalizedSearch)));
    }

    private static IQueryable<FoundationRole> ApplyEffectivePermissionRoleSearch(
        IQueryable<FoundationRole> query,
        string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return query;
        }

        var normalizedSearch = search.Trim().ToUpperInvariant();
        return query.Where(role =>
            (role.NormalizedName != null && role.NormalizedName.Contains(normalizedSearch)) ||
            (role.Name != null && role.Name.ToUpper().Contains(normalizedSearch)) ||
            (role.Description != null && role.Description.ToUpper().Contains(normalizedSearch)));
    }

    private static IOrderedQueryable<FoundationUser> ApplyEffectivePermissionUserSort(
        IQueryable<FoundationUser> query,
        FoundationEffectivePermissionUserSortField sortBy,
        TableSortDirection sortDirection)
    {
        var descending = sortDirection == TableSortDirection.Desc;
        IOrderedQueryable<FoundationUser> ordered = sortBy switch
        {
            FoundationEffectivePermissionUserSortField.DisplayName => descending
                ? query.OrderByDescending(user => user.DisplayName ?? user.UserName ?? string.Empty)
                : query.OrderBy(user => user.DisplayName ?? user.UserName ?? string.Empty),
            FoundationEffectivePermissionUserSortField.Email => descending
                ? query.OrderByDescending(user => user.Email ?? string.Empty)
                : query.OrderBy(user => user.Email ?? string.Empty),
            FoundationEffectivePermissionUserSortField.CreatedAtUtc => descending
                ? query.OrderByDescending(user => user.CreatedAtUtc)
                : query.OrderBy(user => user.CreatedAtUtc),
            _ => descending
                ? query.OrderByDescending(user => user.UserName ?? string.Empty)
                : query.OrderBy(user => user.UserName ?? string.Empty)
        };

        if (sortBy != FoundationEffectivePermissionUserSortField.UserName)
        {
            ordered = ordered.ThenBy(user => user.UserName ?? string.Empty);
        }

        return ordered.ThenBy(user => user.Id);
    }

    private static IOrderedQueryable<FoundationRole> ApplyEffectivePermissionRoleSort(
        IQueryable<FoundationRole> query,
        FoundationEffectivePermissionRoleSortField sortBy,
        TableSortDirection sortDirection)
    {
        var descending = sortDirection == TableSortDirection.Desc;
        IOrderedQueryable<FoundationRole> ordered = sortBy switch
        {
            FoundationEffectivePermissionRoleSortField.CreatedAtUtc => descending
                ? query.OrderByDescending(role => role.CreatedAtUtc)
                : query.OrderBy(role => role.CreatedAtUtc),
            FoundationEffectivePermissionRoleSortField.IsSystemRole => descending
                ? query.OrderByDescending(role => role.IsSystemRole)
                : query.OrderBy(role => role.IsSystemRole),
            _ => descending
                ? query.OrderByDescending(role => role.Name ?? string.Empty)
                : query.OrderBy(role => role.Name ?? string.Empty)
        };

        if (sortBy != FoundationEffectivePermissionRoleSortField.Name)
        {
            ordered = ordered.ThenBy(role => role.Name ?? string.Empty);
        }

        return ordered.ThenBy(role => role.Id);
    }

    private async Task<IReadOnlyList<FoundationEffectivePermissionUserDto>> MapEffectivePermissionUsersAsync(
        IReadOnlyList<FoundationUser> users,
        IReadOnlyList<EffectivePermissionEvaluation> evaluations,
        CancellationToken cancellationToken)
    {
        if (users.Count == 0)
        {
            return [];
        }

        var userIds = users.Select(user => user.Id).ToArray();
        var permissionIds = GetEffectivePermissionIds(evaluations);
        var overrides = await db.UserPermissions.AsNoTracking()
            .Where(item => userIds.Contains(item.UserId) && permissionIds.Contains(item.PermissionId))
            .Select(item => new EffectivePermissionUserOverrideSource(
                item.UserId,
                item.PermissionId,
                item.State))
            .ToListAsync(cancellationToken);
        var roleGrants = await db.UserRoles.AsNoTracking()
            .Where(userRole => userIds.Contains(userRole.UserId))
            .Join(
                db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsDeleted),
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => new
                {
                    userRole.UserId,
                    RoleId = role.Id,
                    RoleName = role.Name ?? string.Empty
                })
            .Join(
                db.RolePermissions.AsNoTracking().Where(rolePermission => permissionIds.Contains(rolePermission.PermissionId)),
                userRole => userRole.RoleId,
                rolePermission => rolePermission.RoleId,
                (userRole, rolePermission) => new
                {
                    userRole.UserId,
                    userRole.RoleId,
                    userRole.RoleName,
                    rolePermission.PermissionId
                })
            .Join(
                db.Permissions.AsNoTracking(),
                roleGrant => roleGrant.PermissionId,
                permission => permission.Id,
                (roleGrant, permission) => new EffectivePermissionUserRoleGrantSource(
                    roleGrant.UserId,
                    roleGrant.RoleId,
                    roleGrant.RoleName,
                    roleGrant.PermissionId,
                    permission.Name))
            .ToListAsync(cancellationToken);
        var overridesByUserPermission = overrides.ToDictionary(
            item => (item.UserId, item.PermissionId),
            item => item.State);
        var roleGrantsByUserPermission = roleGrants
            .GroupBy(item => (item.UserId, item.PermissionId))
            .ToDictionary(
                group => group.Key,
                group => group
                    .Select(item => new FoundationEffectivePermissionRoleGrantDto(
                        item.RoleId,
                        item.RoleName,
                        item.PermissionName))
                    .OrderBy(item => item.RoleName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(item => item.RoleId)
                    .ToArray());

        return users
            .Select(user =>
            {
                var explanations = evaluations
                    .Select(evaluation => BuildUserEffectivePermissionExplanation(
                        user.Id,
                        evaluation,
                        overridesByUserPermission,
                        roleGrantsByUserPermission))
                    .ToArray();
                return new FoundationEffectivePermissionUserDto(
                    user.Id,
                    user.UserName ?? string.Empty,
                    user.Email ?? string.Empty,
                    user.DisplayName,
                    user.CreatedAtUtc,
                    user.UpdatedAtUtc,
                    explanations.Count(explanation => explanation.Effective),
                    explanations);
            })
            .ToArray();
    }

    private async Task<IReadOnlyList<FoundationEffectivePermissionRoleDto>> MapEffectivePermissionRolesAsync(
        IReadOnlyList<FoundationRole> roles,
        IReadOnlyList<EffectivePermissionEvaluation> evaluations,
        CancellationToken cancellationToken)
    {
        if (roles.Count == 0)
        {
            return [];
        }

        var roleIds = roles.Select(role => role.Id).ToArray();
        var permissionIds = GetEffectivePermissionIds(evaluations);
        var rolePermissions = await db.RolePermissions.AsNoTracking()
            .Where(item => roleIds.Contains(item.RoleId) && permissionIds.Contains(item.PermissionId))
            .Select(item => new EffectivePermissionRolePermissionSource(item.RoleId, item.PermissionId))
            .ToListAsync(cancellationToken);
        var rolePermissionIds = rolePermissions
            .Select(item => (item.RoleId, item.PermissionId))
            .ToHashSet();

        return roles
            .Select(role =>
            {
                var explanations = evaluations
                    .Select(evaluation => BuildRoleEffectivePermissionExplanation(role, evaluation, rolePermissionIds))
                    .ToArray();
                return new FoundationEffectivePermissionRoleDto(
                    role.Id,
                    role.Name ?? string.Empty,
                    role.Description,
                    role.IsSystemRole,
                    role.CreatedAtUtc,
                    role.UpdatedAtUtc,
                    explanations.Count(explanation => explanation.Effective),
                    explanations);
            })
            .ToArray();
    }

    private static FoundationEffectivePermissionExplanationDto BuildUserEffectivePermissionExplanation(
        Guid userId,
        EffectivePermissionEvaluation evaluation,
        IReadOnlyDictionary<(Guid UserId, Guid PermissionId), FoundationPermissionState> overrides,
        IReadOnlyDictionary<(Guid UserId, Guid PermissionId), FoundationEffectivePermissionRoleGrantDto[]> roleGrants)
    {
        var requestedPermission = evaluation.RequestedPermission;
        var requestedOverride = overrides.GetValueOrDefault((userId, requestedPermission.Id));
        var directGrantPresent = requestedOverride == FoundationPermissionState.Granted;
        var directDenialPresent = requestedOverride == FoundationPermissionState.Denied;
        var requestedRoleGrants = roleGrants.GetValueOrDefault((userId, requestedPermission.Id)) ?? [];
        var compatibilityPermission = evaluation.CompatibilityPermission;
        FoundationPermissionState? compatibilityOverride = compatibilityPermission is null
            ? null
            : overrides.GetValueOrDefault((userId, compatibilityPermission.Id));
        var compatibilityDirectGrantPresent = compatibilityOverride == FoundationPermissionState.Granted;
        var compatibilityDirectDenialPresent = compatibilityOverride == FoundationPermissionState.Denied;
        var compatibilityRoleGrants = compatibilityPermission is null
            ? Array.Empty<FoundationEffectivePermissionRoleGrantDto>()
            : roleGrants.GetValueOrDefault((userId, compatibilityPermission.Id)) ?? [];

        if (directDenialPresent)
        {
            return CreateEffectivePermissionExplanation(
                requestedPermission,
                effective: false,
                FoundationEffectivePermissionSourceKind.DirectDenial,
                requestedPermission.Name,
                MergeRoleGrants(requestedRoleGrants, compatibilityRoleGrants),
                directGrantPresent,
                directDenialPresent,
                evaluation.CompatibilityPermissionName,
                compatibilityDirectGrantPresent,
                compatibilityDirectDenialPresent,
                "Direct user denial overrides direct, role, and compatibility grants.");
        }

        if (directGrantPresent)
        {
            return CreateEffectivePermissionExplanation(
                requestedPermission,
                effective: true,
                FoundationEffectivePermissionSourceKind.DirectGrant,
                requestedPermission.Name,
                requestedRoleGrants,
                directGrantPresent,
                directDenialPresent,
                evaluation.CompatibilityPermissionName,
                compatibilityDirectGrantPresent,
                compatibilityDirectDenialPresent,
                falseReason: null);
        }

        if (requestedRoleGrants.Length > 0)
        {
            return CreateEffectivePermissionExplanation(
                requestedPermission,
                effective: true,
                FoundationEffectivePermissionSourceKind.RoleGrant,
                requestedPermission.Name,
                requestedRoleGrants,
                directGrantPresent,
                directDenialPresent,
                evaluation.CompatibilityPermissionName,
                compatibilityDirectGrantPresent,
                compatibilityDirectDenialPresent,
                falseReason: null);
        }

        if (compatibilityPermission is not null &&
            !compatibilityDirectDenialPresent &&
            (compatibilityDirectGrantPresent || compatibilityRoleGrants.Length > 0))
        {
            return CreateEffectivePermissionExplanation(
                requestedPermission,
                effective: true,
                FoundationEffectivePermissionSourceKind.CompatibilitySuperPermission,
                compatibilityPermission.Name,
                compatibilityRoleGrants,
                directGrantPresent,
                directDenialPresent,
                evaluation.CompatibilityPermissionName,
                compatibilityDirectGrantPresent,
                compatibilityDirectDenialPresent,
                falseReason: null);
        }

        var falseReason = compatibilityDirectDenialPresent
            ? "Compatibility super-permission is directly denied."
            : "No direct grant, active role grant, or active compatibility super-permission grants this permission.";
        return CreateEffectivePermissionExplanation(
            requestedPermission,
            effective: false,
            FoundationEffectivePermissionSourceKind.None,
            sourcePermissionName: null,
            grantingRoles: [],
            directGrantPresent,
            directDenialPresent,
            evaluation.CompatibilityPermissionName,
            compatibilityDirectGrantPresent,
            compatibilityDirectDenialPresent,
            falseReason);
    }

    private static FoundationEffectivePermissionExplanationDto BuildRoleEffectivePermissionExplanation(
        FoundationRole role,
        EffectivePermissionEvaluation evaluation,
        IReadOnlySet<(Guid RoleId, Guid PermissionId)> rolePermissionIds)
    {
        var requestedPermission = evaluation.RequestedPermission;
        var directRoleGrant = rolePermissionIds.Contains((role.Id, requestedPermission.Id));
        var compatibilityPermission = evaluation.CompatibilityPermission;
        var compatibilityRoleGrant = compatibilityPermission is not null &&
                                     rolePermissionIds.Contains((role.Id, compatibilityPermission.Id));

        if (directRoleGrant)
        {
            return CreateEffectivePermissionExplanation(
                requestedPermission,
                effective: true,
                FoundationEffectivePermissionSourceKind.RoleGrant,
                requestedPermission.Name,
                [new FoundationEffectivePermissionRoleGrantDto(role.Id, role.Name ?? string.Empty, requestedPermission.Name)],
                directGrantPresent: false,
                directDenialPresent: false,
                evaluation.CompatibilityPermissionName,
                compatibilityDirectGrantPresent: false,
                compatibilityDirectDenialPresent: false,
                falseReason: null);
        }

        if (compatibilityRoleGrant)
        {
            return CreateEffectivePermissionExplanation(
                requestedPermission,
                effective: true,
                FoundationEffectivePermissionSourceKind.CompatibilitySuperPermission,
                compatibilityPermission!.Name,
                [new FoundationEffectivePermissionRoleGrantDto(role.Id, role.Name ?? string.Empty, compatibilityPermission.Name)],
                directGrantPresent: false,
                directDenialPresent: false,
                evaluation.CompatibilityPermissionName,
                compatibilityDirectGrantPresent: false,
                compatibilityDirectDenialPresent: false,
                falseReason: null);
        }

        return CreateEffectivePermissionExplanation(
            requestedPermission,
            effective: false,
            FoundationEffectivePermissionSourceKind.None,
            sourcePermissionName: null,
            grantingRoles: [],
            directGrantPresent: false,
            directDenialPresent: false,
            evaluation.CompatibilityPermissionName,
            compatibilityDirectGrantPresent: false,
            compatibilityDirectDenialPresent: false,
            "No direct role grant or compatibility super-permission grant is present.");
    }

    private static FoundationEffectivePermissionExplanationDto CreateEffectivePermissionExplanation(
        FoundationPermission requestedPermission,
        bool effective,
        FoundationEffectivePermissionSourceKind sourceKind,
        string? sourcePermissionName,
        IReadOnlyList<FoundationEffectivePermissionRoleGrantDto> grantingRoles,
        bool directGrantPresent,
        bool directDenialPresent,
        string? compatibilityPermissionName,
        bool compatibilityDirectGrantPresent,
        bool compatibilityDirectDenialPresent,
        string? falseReason) =>
        new(
            requestedPermission.Name,
            requestedPermission.DisplayName,
            requestedPermission.Group,
            effective,
            sourceKind,
            sourcePermissionName,
            grantingRoles,
            directGrantPresent,
            directDenialPresent,
            compatibilityPermissionName,
            compatibilityDirectGrantPresent,
            compatibilityDirectDenialPresent,
            falseReason);

    private static FoundationEffectivePermissionRoleGrantDto[] MergeRoleGrants(
        IReadOnlyList<FoundationEffectivePermissionRoleGrantDto> first,
        IReadOnlyList<FoundationEffectivePermissionRoleGrantDto> second) =>
        first.Concat(second)
            .GroupBy(item => (item.RoleId, item.PermissionName), item => item)
            .Select(group => group.First())
            .OrderBy(item => item.RoleName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.PermissionName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.RoleId)
            .ToArray();

    private static Guid[] GetEffectivePermissionIds(IReadOnlyList<EffectivePermissionEvaluation> evaluations) =>
        evaluations
            .SelectMany(evaluation => evaluation.CompatibilityPermission is null
                ? new[] { evaluation.RequestedPermission.Id }
                : new[] { evaluation.RequestedPermission.Id, evaluation.CompatibilityPermission.Id })
            .Distinct()
            .ToArray();

    private static IReadOnlyList<string> NormalizeEffectivePermissionNames(IReadOnlyList<string>? permissionNames)
    {
        if (permissionNames is null || permissionNames.Count == 0)
        {
            return [];
        }

        var normalizedNames = new List<string>(permissionNames.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var permissionName in permissionNames)
        {
            var normalized = permissionName?.Trim();
            if (string.IsNullOrWhiteSpace(normalized) || !seen.Add(normalized))
            {
                continue;
            }

            normalizedNames.Add(normalized);
        }

        return normalizedNames;
    }

    private static string? NormalizeEffectivePermissionSearch(string? search)
    {
        var normalized = search?.Trim();
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    private static TableSortDirection ResolveSortDirection(TableSortDirection? sortDirection)
    {
        if (sortDirection is null)
        {
            return TableSortDirection.Asc;
        }

        if (sortDirection.Value is not TableSortDirection.Asc and not TableSortDirection.Desc)
        {
            throw ValidationProblem("Sort direction must be Asc or Desc.");
        }

        return sortDirection.Value;
    }

    private async Task<bool> SetUserDeletedAsync(Guid id, bool isDeleted, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(id.ToString());
        if (user is null)
        {
            return false;
        }

        var lifecycleLockTaken = false;
        try
        {
            if (isDeleted)
            {
                await UserLifecycleProcessLock.WaitAsync(cancellationToken);
                lifecycleLockTaken = true;
                RejectCurrentUserAction(
                    id,
                    "User delete rejected",
                    "Deleting your own account is disabled in this Foundation user-management workflow.");
                await EnsureCanDeactivateAdminUserAsync(user, "deleting this user", cancellationToken);
            }

            var now = DateTime.UtcNow;
            if (isDeleted && IsPendingInvitation(user))
            {
                user.ActivationRevokedAtUtc = now;
                user.SecurityStamp = NewConcurrencyStamp();
            }

            user.IsDeleted = isDeleted;
            user.IsActive = !isDeleted && user.IsActive;
            user.ClearPendingCredentialProof();
            user.DeletedAtUtc = isDeleted ? now : null;
            user.ConcurrencyStamp = NewConcurrencyStamp();
            user.UpdatedAtUtc = now;
            var result = await userManager.UpdateAsync(user);
            ThrowIfFailed(result);
            await WriteAuditAsync(
                isDeleted
                    ? "foundation.identity.user.softDeleted"
                    : "foundation.identity.user.restored",
                "User",
                user.Id.ToString(),
                user.UserName ?? user.Email,
                metadata: null,
                cancellationToken);

            return true;
        }
        finally
        {
            if (lifecycleLockTaken)
            {
                UserLifecycleProcessLock.Release();
            }
        }
    }

    private async Task<bool> SetRoleDeletedAsync(Guid id, bool isDeleted, CancellationToken cancellationToken)
    {
        var role = await roleManager.FindByIdAsync(id.ToString());
        if (role is null)
        {
            return false;
        }

        if (isDeleted && role.IsSystemRole)
        {
            throw ValidationProblem("System roles cannot be deleted.");
        }

        role.IsDeleted = isDeleted;
        role.IsActive = !isDeleted && role.IsActive;
        role.DeletedAtUtc = isDeleted ? DateTime.UtcNow : null;
        role.UpdatedAtUtc = DateTime.UtcNow;
        var result = await roleManager.UpdateAsync(role);
        ThrowIfFailed(result);
        await WriteAuditAsync(
            isDeleted
                ? "foundation.identity.role.softDeleted"
                : "foundation.identity.role.restored",
            "Role",
            role.Id.ToString(),
            role.Name,
            metadata: null,
            cancellationToken);

        return true;
    }

    private async Task<bool> SetCompanyDeletedAsync(Guid id, bool isDeleted, CancellationToken cancellationToken)
    {
        var company = await db.Companies.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (company is null)
        {
            return false;
        }

        if (isDeleted)
        {
            var hasNonDeletedChildren = await db.Companies.AsNoTracking()
                .AnyAsync(
                    child => child.ParentCompanyId == company.Id && !child.IsDeleted,
                    cancellationToken);

            if (hasNonDeletedChildren)
            {
                throw ValidationProblem(
                    $"Company '{GetCompanyDisplayName(company)}' has child companies and cannot be soft-deleted until children are moved or deleted.");
            }
        }
        else
        {
            await RequireActiveAncestorChainForRestoreAsync(company, cancellationToken);
        }

        var parentCompany = await GetParentCompanyAsync(company.ParentCompanyId, cancellationToken);
        company.IsDeleted = isDeleted;
        company.IsActive = !isDeleted && company.IsActive;
        company.DeletedAtUtc = isDeleted ? DateTime.UtcNow : null;
        company.ConcurrencyStamp = NewConcurrencyStamp();
        company.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            isDeleted
                ? "foundation.identity.company.softDeleted"
                : "foundation.identity.company.restored",
            GetCompanyAuditTargetType(company),
            company.Id.ToString(),
            company.DisplayName ?? company.Name,
            new
            {
                ParentCompanyId = parentCompany?.Id,
                ParentCompanyName = parentCompany is null ? null : GetCompanyDisplayName(parentCompany)
            },
            cancellationToken);

        return true;
    }

    private async Task<CompanyBranchLifecycleImpact?> BuildCompanyBranchLifecycleImpactAsync(
        Guid id,
        FoundationCompanyBranchLifecycleOperation operation,
        bool trackChanges,
        CancellationToken cancellationToken)
    {
        var companyQuery = trackChanges
            ? db.Companies
            : db.Companies.AsNoTracking();
        var companies = await companyQuery
            .OrderBy(company => company.ParentCompanyId)
            .ThenBy(company => company.Name)
            .ThenBy(company => company.Id)
            .ToListAsync(cancellationToken);
        var root = companies.FirstOrDefault(company => company.Id == id);
        if (root is null)
        {
            return null;
        }

        var companiesById = companies.ToDictionary(company => company.Id);
        var childrenByParent = companies
            .Where(company => company.ParentCompanyId is not null)
            .GroupBy(company => company.ParentCompanyId!.Value)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<FoundationCompany>)group
                    .OrderBy(company => company.Name)
                    .ThenBy(company => company.Id)
                    .ToArray());

        var affectedCompanies = new List<FoundationCompany>();
        CollectCompanyBranch(root, childrenByParent, affectedCompanies, new HashSet<Guid>(), cancellationToken);
        var affectedCompanyIds = affectedCompanies.Select(company => company.Id).ToArray();
        var assignedUserCounts = await GetAssignedUserCountsAsync(affectedCompanyIds, cancellationToken);
        var directAssignedUserCount = assignedUserCounts.GetValueOrDefault(root.Id);
        var branchAssignedUserCount = affectedCompanies.Sum(company => assignedUserCounts.GetValueOrDefault(company.Id));
        var descendantCompanyCount = affectedCompanies
            .Skip(1)
            .Count(company => company.Kind == FoundationCompanyNodeKind.Company);
        var descendantGroupCount = affectedCompanies
            .Skip(1)
            .Count(company => company.Kind == FoundationCompanyNodeKind.Group);
        var parentCompany = root.ParentCompanyId is Guid parentCompanyId && companiesById.TryGetValue(parentCompanyId, out var parent)
            ? parent
            : null;
        var archiveBlockReason = GetCompanyBranchArchiveBlockReason(root, branchAssignedUserCount);
        var restoreBlockReason = GetCompanyBranchRestoreBlockReason(root, companiesById);
        var operationToken = CreateCompanyBranchLifecycleOperationToken(operation, affectedCompanies, assignedUserCounts);
        var affectedNodePreview = affectedCompanies
            .Take(BranchLifecyclePreviewNodeLimit)
            .Select(MapBranchLifecycleAffectedNode)
            .ToArray();

        var preview = new FoundationCompanyBranchLifecyclePreviewDto(
            root.Id,
            root.Name,
            root.DisplayName,
            root.Kind,
            root.IsActive,
            root.IsDeleted,
            root.ParentCompanyId,
            parentCompany is null ? null : GetCompanyDisplayName(parentCompany),
            directAssignedUserCount,
            branchAssignedUserCount,
            descendantCompanyCount,
            descendantGroupCount,
            affectedCompanies.Count,
            affectedNodePreview,
            affectedCompanies.Count > BranchLifecyclePreviewNodeLimit,
            archiveBlockReason is null,
            archiveBlockReason,
            restoreBlockReason is null,
            restoreBlockReason,
            root.ConcurrencyStamp,
            operationToken);

        return new CompanyBranchLifecycleImpact(root, affectedCompanies, preview);
    }

    private static void CollectCompanyBranch(
        FoundationCompany company,
        IReadOnlyDictionary<Guid, IReadOnlyList<FoundationCompany>> childrenByParent,
        ICollection<FoundationCompany> affectedCompanies,
        ISet<Guid> visitedCompanyIds,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!visitedCompanyIds.Add(company.Id))
        {
            throw ValidationProblem("The company hierarchy contains a cycle.");
        }

        affectedCompanies.Add(company);
        if (!childrenByParent.TryGetValue(company.Id, out var children))
        {
            return;
        }

        foreach (var child in children)
        {
            CollectCompanyBranch(child, childrenByParent, affectedCompanies, visitedCompanyIds, cancellationToken);
        }
    }

    private static string? GetCompanyBranchArchiveBlockReason(
        FoundationCompany root,
        int branchAssignedUserCount)
    {
        if (root.IsDeleted)
        {
            return $"Branch '{GetCompanyDisplayName(root)}' is already archived.";
        }

        if (branchAssignedUserCount > 0)
        {
            return $"Branch '{GetCompanyDisplayName(root)}' has {FormatUserAssignmentCount(branchAssignedUserCount)}. Reassign users before archiving the branch.";
        }

        return null;
    }

    private static string? GetCompanyBranchRestoreBlockReason(
        FoundationCompany root,
        IReadOnlyDictionary<Guid, FoundationCompany> companiesById)
    {
        if (!root.IsDeleted)
        {
            return $"Branch '{GetCompanyDisplayName(root)}' is not archived.";
        }

        var ancestorId = root.ParentCompanyId;
        var visitedCompanyIds = new HashSet<Guid> { root.Id };
        while (ancestorId is not null)
        {
            if (!visitedCompanyIds.Add(ancestorId.Value))
            {
                return "The company hierarchy contains a cycle.";
            }

            if (!companiesById.TryGetValue(ancestorId.Value, out var ancestor))
            {
                return $"Branch '{GetCompanyDisplayName(root)}' cannot be restored because an ancestor company no longer exists.";
            }

            if (ancestor.IsDeleted || !ancestor.IsActive)
            {
                return $"Branch '{GetCompanyDisplayName(root)}' cannot be restored because ancestor company '{GetCompanyDisplayName(ancestor)}' is not active.";
            }

            ancestorId = ancestor.ParentCompanyId;
        }

        return null;
    }

    private static FoundationCompanyBranchLifecycleAffectedNodeDto MapBranchLifecycleAffectedNode(FoundationCompany company) =>
        new(
            company.Id,
            company.Name,
            company.DisplayName,
            company.Kind,
            company.IsActive,
            company.IsDeleted,
            company.ParentCompanyId);

    private static void ValidateCompanyBranchLifecycleRequest(
        FoundationCompanyBranchLifecycleRequest request,
        FoundationCompanyBranchLifecyclePreviewDto preview)
    {
        if (!string.IsNullOrWhiteSpace(preview.ConcurrencyStamp) || !string.IsNullOrWhiteSpace(request.ConcurrencyStamp))
        {
            RequireMatchingConcurrencyStamp(request.ConcurrencyStamp, preview.ConcurrencyStamp, "company branch root");
        }

        if (string.IsNullOrWhiteSpace(request.OperationToken))
        {
            throw new FoundationProblemException(
                StatusCodes.Status400BadRequest,
                "Operation token required",
                "A current branch lifecycle preview token is required.",
                "https://foundation.dotnet/problems/operation-token-required");
        }

        if (!string.Equals(request.OperationToken, preview.OperationToken, StringComparison.Ordinal))
        {
            throw new FoundationProblemException(
                StatusCodes.Status409Conflict,
                "Company branch preview expired",
                "The company branch changed since the preview was loaded. Refresh the preview and try again.",
                "https://foundation.dotnet/problems/company-branch-preview-expired");
        }
    }

    private async Task WriteBranchLifecycleAuditAsync(
        CompanyBranchLifecycleImpact impact,
        FoundationCompanyBranchLifecycleOperation operation,
        CancellationToken cancellationToken)
    {
        var affectedNodePreview = impact.AffectedCompanies
            .Take(BranchLifecycleAuditNodePreviewLimit)
            .Select(company => new
            {
                company.Id,
                Name = GetCompanyDisplayName(company),
                Kind = company.Kind.ToString(),
                company.ParentCompanyId
            })
            .ToArray();

        await WriteAuditAsync(
            operation == FoundationCompanyBranchLifecycleOperation.Archive
                ? "foundation.identity.companyBranch.archived"
                : "foundation.identity.companyBranch.restored",
            "CompanyBranch",
            impact.Root.Id.ToString(),
            GetCompanyDisplayName(impact.Root),
            new
            {
                Operation = operation.ToString(),
                NodeId = impact.Root.Id,
                NodeName = GetCompanyDisplayName(impact.Root),
                Kind = impact.Root.Kind.ToString(),
                impact.Preview.DirectAssignedUserCount,
                impact.Preview.BranchAssignedUserCount,
                impact.Preview.DescendantCompanyCount,
                impact.Preview.DescendantGroupCount,
                impact.Preview.AffectedNodeCount,
                AffectedNodeIds = impact.AffectedCompanies.Select(company => company.Id).ToArray(),
                AffectedNodes = affectedNodePreview,
                AffectedNodesTruncated = impact.AffectedCompanies.Count > BranchLifecycleAuditNodePreviewLimit
            },
            cancellationToken);
    }

    private static string CreateCompanyBranchLifecycleOperationToken(
        FoundationCompanyBranchLifecycleOperation operation,
        IReadOnlyList<FoundationCompany> affectedCompanies,
        IReadOnlyDictionary<Guid, int> assignedUserCounts)
    {
        var builder = new StringBuilder();
        builder.Append(operation).Append('\n');

        foreach (var company in affectedCompanies.OrderBy(company => company.Id))
        {
            builder
                .Append(company.Id.ToString("D")).Append('|')
                .Append(company.ParentCompanyId?.ToString("D") ?? string.Empty).Append('|')
                .Append(company.Kind).Append('|')
                .Append(company.IsActive).Append('|')
                .Append(company.IsDeleted).Append('|')
                .Append(company.ConcurrencyStamp ?? string.Empty).Append('|')
                .Append(assignedUserCounts.GetValueOrDefault(company.Id)).Append('\n');
        }

        return Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())))
            .ToLowerInvariant();
    }

    private async Task<FoundationUserDto?> ReplaceUserCompaniesLockedAsync(
        Guid id,
        SetUserCompaniesRequest request,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var companyAssignment = await ResolveCompanyAssignmentAsync(request.CompanyIds, request.DefaultCompanyId, cancellationToken);
        var previousAssignments = await ReplaceUserCompaniesAsync(user, companyAssignment, touchUser: true, cancellationToken);

        await WriteAuditAsync(
            "foundation.identity.user.companiesChanged",
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                PreviousCompanyIds = previousAssignments.Select(company => company.Id).ToArray(),
                PreviousCompanyNames = previousAssignments.Select(company => company.DisplayName ?? company.Name).ToArray(),
                PreviousDefaultCompanyId = previousAssignments.FirstOrDefault(company => company.IsDefault)?.Id,
                PreviousDefaultCompanyName = previousAssignments.FirstOrDefault(company => company.IsDefault) is { } previousDefault
                    ? previousDefault.DisplayName ?? previousDefault.Name
                    : null,
                NewCompanyIds = companyAssignment.Companies.Select(company => company.Id).ToArray(),
                NewCompanyNames = companyAssignment.Companies.Select(GetCompanyDisplayName).ToArray(),
                NewDefaultCompanyId = companyAssignment.DefaultCompanyId,
                NewDefaultCompanyName = GetDefaultCompanyName(companyAssignment)
            },
            cancellationToken);

        return await MapUserAsync(user, cancellationToken);
    }

    private async Task<IReadOnlyList<CompanyAssignmentSnapshot>> ReplaceUserCompaniesAsync(
        FoundationUser user,
        ResolvedCompanyAssignment assignment,
        bool touchUser,
        CancellationToken cancellationToken)
    {
        var existing = await db.UserCompanies
            .Include(item => item.Company)
            .Where(item => item.UserId == user.Id)
            .ToListAsync(cancellationToken);
        var previous = existing
            .Where(item => item.Company is not null)
            .Select(item => new CompanyAssignmentSnapshot(
                item.CompanyId,
                item.Company!.Name,
                item.Company.DisplayName,
                item.IsDefault))
            .OrderBy(item => item.DisplayName ?? item.Name)
            .ThenBy(item => item.Id)
            .ToArray();

        db.UserCompanies.RemoveRange(existing);

        var now = DateTime.UtcNow;
        foreach (var company in assignment.Companies)
        {
            db.UserCompanies.Add(new FoundationUserCompany
            {
                UserId = user.Id,
                CompanyId = company.Id,
                IsDefault = company.Id == assignment.DefaultCompanyId,
                CreatedAtUtc = now
            });
        }

        user.DefaultCompanyId = assignment.DefaultCompanyId;
        if (touchUser)
        {
            user.ClearPendingCredentialProof();
            user.UpdatedAtUtc = now;
            user.ConcurrencyStamp = NewConcurrencyStamp();
        }

        return previous;
    }

    private async Task<ResolvedCompanyAssignment> ResolveCompanyAssignmentAsync(
        IReadOnlyList<Guid>? requestedCompanyIds,
        Guid? requestedDefaultCompanyId,
        CancellationToken cancellationToken)
    {
        var companyIds = NormalizeCompanyIds(requestedCompanyIds);
        var defaultCompanyId = NormalizeDefaultCompanyId(requestedDefaultCompanyId);
        EnforceCompanyAssignmentPolicy(companyIds, defaultCompanyId);

        IReadOnlyList<Guid> companyIdsToResolve = defaultCompanyId is not null && !companyIds.Contains(defaultCompanyId.Value)
            ? companyIds.Concat([defaultCompanyId.Value]).ToArray()
            : companyIds;
        var companiesById = companyIdsToResolve.Count == 0
            ? new Dictionary<Guid, FoundationCompany>()
            : await db.Companies
                .Where(company => companyIdsToResolve.Contains(company.Id))
                .ToDictionaryAsync(company => company.Id, cancellationToken);

        if (defaultCompanyId is not null)
        {
            RequireAssignableCompany(defaultCompanyId.Value, companiesById, "Default company");
        }

        var companies = new List<FoundationCompany>(companyIds.Count);
        foreach (var companyId in companyIds)
        {
            companies.Add(RequireAssignableCompany(companyId, companiesById, "Company"));
        }

        return new ResolvedCompanyAssignment(
            companies,
            ResolveEffectiveDefaultCompanyId(companyIds, defaultCompanyId));
    }

    private async Task<FoundationCompanyDto?> SetCompanyParentLockedAsync(
        Guid id,
        SetFoundationCompanyParentRequest request,
        CancellationToken cancellationToken)
    {
        var company = await db.Companies.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (company is null)
        {
            return null;
        }

        if (company.IsDeleted)
        {
            throw ValidationProblem("Deleted companies must be restored before they can be moved in the hierarchy.");
        }

        company.ConcurrencyStamp ??= NewConcurrencyStamp();
        RequireMatchingConcurrencyStamp(request.ConcurrencyStamp, company.ConcurrencyStamp, "company");

        var parentCompanyId = NormalizeCompanyParentId(request.ParentCompanyId);
        if (parentCompanyId == company.Id)
        {
            throw ValidationProblem("A company cannot be its own parent.");
        }

        var previousParentCompany = await GetParentCompanyAsync(company.ParentCompanyId, cancellationToken);
        var parentCompany = await ResolveAssignableParentCompanyAsync(parentCompanyId, cancellationToken);
        if (parentCompanyId is not null)
        {
            await RequireCompanyParentDoesNotCreateCycleAsync(company.Id, parentCompanyId.Value, cancellationToken);
        }

        if (company.ParentCompanyId == parentCompanyId)
        {
            return await MapCompanyAsync(company, cancellationToken);
        }

        company.ParentCompanyId = parentCompanyId;
        company.ConcurrencyStamp = NewConcurrencyStamp();
        company.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "foundation.identity.company.parentChanged",
            GetCompanyAuditTargetType(company),
            company.Id.ToString(),
            company.DisplayName ?? company.Name,
            new
            {
                PreviousParentCompanyId = previousParentCompany?.Id,
                PreviousParentCompanyName = previousParentCompany is null ? null : GetCompanyDisplayName(previousParentCompany),
                NewParentCompanyId = parentCompany?.Id,
                NewParentCompanyName = parentCompany is null ? null : GetCompanyDisplayName(parentCompany)
            },
            cancellationToken);

        return await MapCompanyAsync(company, cancellationToken);
    }

    private async Task<FoundationCompanyDto?> SetCompanyKindLockedAsync(
        Guid id,
        SetFoundationCompanyKindRequest request,
        CancellationToken cancellationToken)
    {
        var company = await db.Companies.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (company is null)
        {
            return null;
        }

        company.ConcurrencyStamp ??= NewConcurrencyStamp();
        RequireMatchingConcurrencyStamp(request.ConcurrencyStamp, company.ConcurrencyStamp, "company");
        var previousKind = company.Kind;
        var newKind = NormalizeCompanyKind(request.Kind);
        if (previousKind == newKind)
        {
            return await MapCompanyAsync(company, cancellationToken);
        }

        if (newKind == FoundationCompanyNodeKind.Group)
        {
            await RequireCompanyCanBecomeGroupAsync(company, cancellationToken);
        }

        company.Kind = newKind;
        company.ConcurrencyStamp = NewConcurrencyStamp();
        company.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "foundation.identity.company.kindChanged",
            GetCompanyAuditTargetType(company),
            company.Id.ToString(),
            company.DisplayName ?? company.Name,
            new
            {
                PreviousKind = previousKind.ToString(),
                NewKind = newKind.ToString()
            },
            cancellationToken);

        return await MapCompanyAsync(company, cancellationToken);
    }

    private async Task RequireCompanyCanBecomeGroupAsync(
        FoundationCompany company,
        CancellationToken cancellationToken)
    {
        var hasDirectUserAssignment = await db.UserCompanies.AsNoTracking()
            .AnyAsync(item => item.CompanyId == company.Id, cancellationToken);
        if (hasDirectUserAssignment)
        {
            throw ValidationProblem(
                $"Company '{GetCompanyDisplayName(company)}' has direct user assignments and cannot be classified as a Group.");
        }

        var hasDefaultCompanyAssignment = await db.Users.AsNoTracking()
            .AnyAsync(user => user.DefaultCompanyId == company.Id, cancellationToken);
        if (hasDefaultCompanyAssignment)
        {
            throw ValidationProblem(
                $"Company '{GetCompanyDisplayName(company)}' is a default company for one or more users and cannot be classified as a Group.");
        }
    }

    private async Task<FoundationCompany?> ResolveAssignableParentCompanyAsync(
        Guid? parentCompanyId,
        CancellationToken cancellationToken)
    {
        if (parentCompanyId is null)
        {
            return null;
        }

        var parentCompany = await db.Companies.AsNoTracking()
            .FirstOrDefaultAsync(company => company.Id == parentCompanyId.Value, cancellationToken);
        if (parentCompany is null)
        {
            throw ValidationProblem($"Parent company '{parentCompanyId}' does not exist.");
        }

        if (!parentCompany.IsActive || parentCompany.IsDeleted)
        {
            throw ValidationProblem($"Parent company '{GetCompanyDisplayName(parentCompany)}' is not active and cannot be assigned.");
        }

        return parentCompany;
    }

    private Task<FoundationCompany?> GetParentCompanyAsync(Guid? parentCompanyId, CancellationToken cancellationToken) =>
        parentCompanyId is null
            ? Task.FromResult<FoundationCompany?>(null)
            : db.Companies.AsNoTracking().FirstOrDefaultAsync(company => company.Id == parentCompanyId.Value, cancellationToken);

    private async Task RequireCompanyParentDoesNotCreateCycleAsync(
        Guid companyId,
        Guid parentCompanyId,
        CancellationToken cancellationToken)
    {
        var ancestorId = parentCompanyId;
        var visited = new HashSet<Guid>();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ancestorId == companyId)
            {
                throw ValidationProblem("A company cannot be moved under one of its descendants.");
            }

            if (!visited.Add(ancestorId))
            {
                throw ValidationProblem("The company hierarchy contains a cycle.");
            }

            var nextAncestorId = await db.Companies.AsNoTracking()
                .Where(company => company.Id == ancestorId)
                .Select(company => company.ParentCompanyId)
                .FirstOrDefaultAsync(cancellationToken);
            if (nextAncestorId is null)
            {
                return;
            }

            ancestorId = nextAncestorId.Value;
        }
    }

    private async Task RequireActiveAncestorChainForRestoreAsync(
        FoundationCompany company,
        CancellationToken cancellationToken)
    {
        var ancestorId = company.ParentCompanyId;
        var visited = new HashSet<Guid> { company.Id };
        while (ancestorId is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!visited.Add(ancestorId.Value))
            {
                throw ValidationProblem("The company hierarchy contains a cycle.");
            }

            var ancestor = await db.Companies.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == ancestorId.Value, cancellationToken);
            if (ancestor is null)
            {
                throw ValidationProblem($"Company '{GetCompanyDisplayName(company)}' cannot be restored because its parent company does not exist.");
            }

            if (ancestor.IsDeleted || !ancestor.IsActive)
            {
                throw ValidationProblem(
                    $"Company '{GetCompanyDisplayName(company)}' cannot be restored because ancestor company '{GetCompanyDisplayName(ancestor)}' is not active.");
            }

            ancestorId = ancestor.ParentCompanyId;
        }
    }

    private void EnforceCompanyAssignmentPolicy(
        IReadOnlyList<Guid> companyIds,
        Guid? defaultCompanyId)
    {
        var policy = options.Value.UserCompanyAssignment;
        var min = Math.Max(0, policy.MinAssignedCompanies);
        var max = policy.MaxAssignedCompanies is int configuredMax
            ? Math.Max(0, configuredMax)
            : (int?)null;

        if (companyIds.Count < min)
        {
            throw ValidationProblem(CompanyCountPolicyMessage(min, max));
        }

        if (max is not null && companyIds.Count > max.Value)
        {
            throw ValidationProblem(CompanyCountPolicyMessage(min, max));
        }

        if (policy.RequireDefaultCompany && defaultCompanyId is null)
        {
            throw ValidationProblem("A default company is required.");
        }

        if (defaultCompanyId is not null &&
            policy.DefaultCompanyMustBeAssigned &&
            !companyIds.Contains(defaultCompanyId.Value))
        {
            throw ValidationProblem("Default company must be one of the assigned companies.");
        }
    }

    private Guid? ResolveEffectiveDefaultCompanyId(
        IReadOnlyList<Guid> companyIds,
        Guid? defaultCompanyId)
    {
        if (defaultCompanyId is not null)
        {
            return defaultCompanyId;
        }

        return options.Value.UserCompanyAssignment.RequireDefaultCompany || companyIds.Count == 0
            ? null
            : companyIds[0];
    }

    private async Task<FoundationUserDto> MapUserAsync(FoundationUser user, CancellationToken cancellationToken)
    {
        var roles = await userManager.GetRolesAsync(user);
        var companies = await db.UserCompanies.AsNoTracking()
            .Include(item => item.Company)
            .Where(item => item.UserId == user.Id && item.Company != null)
            .Select(item => new FoundationCompanyAssignmentDto(
                item.CompanyId,
                item.Company!.Name,
                item.Company.DisplayName,
                item.IsDefault))
            .ToListAsync(cancellationToken);

        var defaultCompany = companies.FirstOrDefault(item => item.IsDefault);
        var now = DateTimeOffset.UtcNow;
        return new FoundationUserDto(
            user.Id,
            user.UserName ?? string.Empty,
            user.Email ?? string.Empty,
            user.DisplayName,
            user.FirstName,
            user.LastName,
            user.DefaultCompanyId,
            defaultCompany?.DisplayName ?? defaultCompany?.Name,
            user.IsActive,
            user.IsDeleted,
            user.TwoFactorEnabled,
            user.TwoFactorRequired,
            user.TwoFactorRequiredAtUtc,
            user.TwoFactorEnrollmentCompletedAtUtc,
            user.CreatedAtUtc,
            user.UpdatedAtUtc,
            roles.ToList(),
            companies,
            ComputeLifecycleStatus(user, now),
            user.EmailConfirmed,
            IsLocked(user, now),
            user.LockoutEnd,
            user.AccessFailedCount,
            user.ConcurrencyStamp,
            user.InvitationSentAtUtc,
            user.InvitationAcceptedAtUtc,
            user.ActivationExpiresAtUtc,
            user.ActivationRevokedAtUtc,
            user.InvitationDeliveryMessageId)
        {
            CanSendFirstActivation = await CanSendFirstActivationAsync(user, cancellationToken),
            EmailChangePending = user.EmailChangePendingAtUtc is not null
        };
    }

    private static IQueryable<FoundationRole> ApplyRoleFilters(
        IQueryable<FoundationRole> query,
        RoleListFilter filter)
    {
        var lifecycleStatus = ResolveRoleLifecycleFilter(filter);
        if (lifecycleStatus is null)
        {
            if (filter.IncludeDeleted != true)
            {
                query = query.Where(role => !role.IsDeleted);
            }

            if (filter.IsActive is not null)
            {
                query = query.Where(role => role.IsActive == filter.IsActive.Value);
            }
        }
        else
        {
            query = ApplyRoleLifecycleFilter(query, lifecycleStatus.Value);
            if (filter.IsActive is not null)
            {
                query = query.Where(role => role.IsActive == filter.IsActive.Value);
            }
        }

        if (filter.IsSystemRole is not null)
        {
            query = query.Where(role => role.IsSystemRole == filter.IsSystemRole.Value);
        }

        if (filter.RoleType is not null)
        {
            query = filter.RoleType.Value switch
            {
                FoundationRoleTypeFilter.System => query.Where(role => role.IsSystemRole),
                FoundationRoleTypeFilter.Custom => query.Where(role => !role.IsSystemRole),
                _ => query
            };
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim().ToUpperInvariant();
            query = query.Where(role =>
                (role.NormalizedName != null && role.NormalizedName.Contains(search)) ||
                (role.Name != null && role.Name.ToUpper().Contains(search)) ||
                (role.Description != null && role.Description.ToUpper().Contains(search)));
        }

        return query;
    }

    private IQueryable<RoleSummaryRow> ProjectRoleSummaries(IQueryable<FoundationRole> roles)
    {
        var userRoleAssignments = db.UserRoles.AsNoTracking()
            .Join(
                db.Users.AsNoTracking().Where(user => !user.IsDeleted),
                userRole => userRole.UserId,
                user => user.Id,
                (userRole, user) => new { userRole.RoleId, userRole.UserId });
        var rolePermissionAssignments = db.RolePermissions.AsNoTracking()
            .Join(
                db.Permissions.AsNoTracking(),
                rolePermission => rolePermission.PermissionId,
                permission => permission.Id,
                (rolePermission, permission) => new { rolePermission.RoleId, rolePermission.PermissionId });

        return
            from role in roles
            select new RoleSummaryRow
            {
                Id = role.Id,
                Name = role.Name ?? string.Empty,
                Description = role.Description,
                IsSystemRole = role.IsSystemRole,
                IsActive = role.IsActive,
                IsDeleted = role.IsDeleted,
                CreatedAtUtc = role.CreatedAtUtc,
                UpdatedAtUtc = role.UpdatedAtUtc,
                ConcurrencyStamp = role.ConcurrencyStamp,
                UserCount = userRoleAssignments
                    .Where(userRole => userRole.RoleId == role.Id)
                    .Select(userRole => userRole.UserId)
                    .Distinct()
                    .Count(),
                PermissionCount = rolePermissionAssignments.Count(rolePermission => rolePermission.RoleId == role.Id),
                StatusSortRank = role.IsDeleted ? 3 : role.IsActive ? 1 : 2
            };
    }

    private static IQueryable<RoleSummaryRow> ApplyRoleSort(
        IQueryable<RoleSummaryRow> query,
        FoundationRoleSortField? sortBy,
        TableSortDirection? sortDirection)
    {
        var primarySort = sortBy ?? FoundationRoleSortField.Name;
        var descending = sortDirection == TableSortDirection.Desc;
        var ordered = ApplyRoleSortCondition(null, query, primarySort, descending);

        if (primarySort != FoundationRoleSortField.Name)
        {
            ordered = ApplyRoleSortCondition(ordered, query, FoundationRoleSortField.Name, descending: false);
        }

        return ApplyRoleOrder(ordered, query, row => row.Id, descending: false, thenBy: true);
    }

    private static IOrderedQueryable<RoleSummaryRow> ApplyRoleSortCondition(
        IOrderedQueryable<RoleSummaryRow>? ordered,
        IQueryable<RoleSummaryRow> query,
        FoundationRoleSortField sortBy,
        bool descending)
    {
        var thenBy = ordered is not null;
        return sortBy switch
        {
            FoundationRoleSortField.CreatedAtUtc => ApplyRoleOrder(ordered, query, row => row.CreatedAtUtc, descending, thenBy),
            FoundationRoleSortField.UserCount => ApplyRoleOrder(ordered, query, row => row.UserCount, descending, thenBy),
            FoundationRoleSortField.PermissionCount => ApplyRoleOrder(ordered, query, row => row.PermissionCount, descending, thenBy),
            FoundationRoleSortField.IsSystemRole => ApplyRoleOrder(ordered, query, row => row.IsSystemRole, descending, thenBy),
            FoundationRoleSortField.Status => ApplyRoleOrder(ordered, query, row => row.StatusSortRank, descending, thenBy),
            _ => ApplyRoleOrder(ordered, query, row => row.Name, descending, thenBy)
        };
    }

    private static IOrderedQueryable<RoleSummaryRow> ApplyRoleOrder<TKey>(
        IOrderedQueryable<RoleSummaryRow>? ordered,
        IQueryable<RoleSummaryRow> query,
        System.Linq.Expressions.Expression<Func<RoleSummaryRow, TKey>> keySelector,
        bool descending,
        bool thenBy) =>
        thenBy
            ? descending
                ? ordered!.ThenByDescending(keySelector)
                : ordered!.ThenBy(keySelector)
            : descending
                ? query.OrderByDescending(keySelector)
                : query.OrderBy(keySelector);

    private static FoundationRoleLifecycleStatus? ResolveRoleLifecycleFilter(RoleListFilter filter)
    {
        if (filter.LifecycleStatus is not null)
        {
            return filter.LifecycleStatus;
        }

        if (string.IsNullOrWhiteSpace(filter.Status))
        {
            return null;
        }

        var status = filter.Status.Trim();
        if (string.Equals(status, "Disabled", StringComparison.OrdinalIgnoreCase))
        {
            status = nameof(FoundationRoleLifecycleStatus.Inactive);
        }

        return Enum.TryParse<FoundationRoleLifecycleStatus>(status, ignoreCase: true, out var parsed)
            ? parsed
            : null;
    }

    private static IQueryable<FoundationRole> ApplyRoleLifecycleFilter(
        IQueryable<FoundationRole> query,
        FoundationRoleLifecycleStatus status) =>
        status switch
        {
            FoundationRoleLifecycleStatus.Active => query.Where(role => !role.IsDeleted && role.IsActive),
            FoundationRoleLifecycleStatus.Inactive => query.Where(role => !role.IsDeleted && !role.IsActive),
            FoundationRoleLifecycleStatus.Deleted => query.Where(role => role.IsDeleted),
            _ => query.Where(_ => false)
        };

    private async Task<IReadOnlyDictionary<Guid, string[]>> LoadPermissionNamesByRoleAsync(
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken)
    {
        if (roleIds.Count == 0)
        {
            return new Dictionary<Guid, string[]>();
        }

        var permissions = await db.RolePermissions.AsNoTracking()
            .Where(rolePermission => roleIds.Contains(rolePermission.RoleId))
            .Join(
                db.Permissions.AsNoTracking(),
                rolePermission => rolePermission.PermissionId,
                permission => permission.Id,
                (rolePermission, permission) => new { rolePermission.RoleId, permission.Name })
            .ToListAsync(cancellationToken);

        return permissions
            .GroupBy(item => item.RoleId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(item => item.Name)
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .ToArray());
    }

    private static FoundationRoleDto MapRoleSummary(
        RoleSummaryRow role,
        IReadOnlyList<string> permissions) =>
        new(
            role.Id,
            role.Name,
            role.Description,
            role.IsSystemRole,
            role.IsActive,
            role.IsDeleted,
            role.CreatedAtUtc,
            role.UpdatedAtUtc,
            permissions,
            role.ConcurrencyStamp,
            role.UserCount,
            role.PermissionCount);

    private async Task<FoundationRoleDto> MapRoleAsync(FoundationRole role, CancellationToken cancellationToken)
    {
        var permissions = await db.RolePermissions.AsNoTracking()
            .Include(item => item.Permission)
            .Where(item => item.RoleId == role.Id && item.Permission != null)
            .Select(item => item.Permission!.Name)
            .OrderBy(name => name)
            .ToListAsync(cancellationToken);
        var userCount = await db.UserRoles.AsNoTracking()
            .Where(userRole => userRole.RoleId == role.Id)
            .Join(
                db.Users.AsNoTracking().Where(user => !user.IsDeleted),
                userRole => userRole.UserId,
                user => user.Id,
                (userRole, user) => userRole.UserId)
            .Distinct()
            .CountAsync(cancellationToken);

        return new FoundationRoleDto(
            role.Id,
            role.Name ?? string.Empty,
            role.Description,
            role.IsSystemRole,
            role.IsActive,
            role.IsDeleted,
            role.CreatedAtUtc,
            role.UpdatedAtUtc,
            permissions,
            role.ConcurrencyStamp,
            userCount,
            permissions.Count);
    }

    private async Task<FoundationCompanyDto> MapCompanyAsync(
        FoundationCompany company,
        CancellationToken cancellationToken)
    {
        var companies = await MapCompaniesAsync([company], includeDeletedChildren: false, childIsActiveFilter: null, cancellationToken);
        return companies[0];
    }

    private async Task<IReadOnlyList<FoundationCompanyDto>> MapCompaniesAsync(
        IReadOnlyList<FoundationCompany> companies,
        bool includeDeletedChildren,
        bool? childIsActiveFilter,
        CancellationToken cancellationToken)
    {
        if (companies.Count == 0)
        {
            return [];
        }

        var companyIds = companies.Select(company => company.Id).ToArray();
        var parentNames = await GetParentCompanyNamesAsync(companies, cancellationToken);
        var childCounts = await GetDirectChildCountsAsync(
            companyIds,
            includeDeletedChildren,
            childIsActiveFilter,
            cancellationToken);
        var assignedUserCounts = await GetAssignedUserCountsAsync(companyIds, cancellationToken);

        return companies
            .Select(company => MapCompany(
                company,
                parentNames.GetValueOrDefault(company.ParentCompanyId ?? Guid.Empty),
                childCounts.GetValueOrDefault(company.Id),
                assignedUserCounts.GetValueOrDefault(company.Id)))
            .ToArray();
    }

    private async Task<Dictionary<Guid, string>> GetParentCompanyNamesAsync(
        IReadOnlyList<FoundationCompany> companies,
        CancellationToken cancellationToken)
    {
        var parentCompanyIds = companies
            .Select(company => company.ParentCompanyId)
            .Where(parentCompanyId => parentCompanyId is not null)
            .Select(parentCompanyId => parentCompanyId!.Value)
            .Distinct()
            .ToArray();

        if (parentCompanyIds.Length == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await db.Companies.AsNoTracking()
            .Where(company => parentCompanyIds.Contains(company.Id))
            .Select(company => new
            {
                company.Id,
                DisplayName = company.DisplayName ?? company.Name
            })
            .ToDictionaryAsync(company => company.Id, company => company.DisplayName, cancellationToken);
    }

    private async Task<Dictionary<Guid, int>> GetDirectChildCountsAsync(
        IReadOnlyCollection<Guid> companyIds,
        bool includeDeletedChildren,
        bool? childIsActiveFilter,
        CancellationToken cancellationToken)
    {
        if (companyIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        var query = db.Companies.AsNoTracking()
            .Where(company => company.ParentCompanyId.HasValue && companyIds.Contains(company.ParentCompanyId.Value));
        if (!includeDeletedChildren)
        {
            query = query.Where(company => !company.IsDeleted);
        }

        if (childIsActiveFilter is not null)
        {
            query = query.Where(company => company.IsActive == childIsActiveFilter.Value);
        }

        return await query
            .GroupBy(company => company.ParentCompanyId!.Value)
            .Select(group => new { CompanyId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.CompanyId, item => item.Count, cancellationToken);
    }

    private async Task<Dictionary<Guid, int>> GetAssignedUserCountsAsync(
        IReadOnlyCollection<Guid> companyIds,
        CancellationToken cancellationToken)
    {
        if (companyIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        return await db.UserCompanies.AsNoTracking()
            .Join(
                db.Users.AsNoTracking().Where(user => !user.IsDeleted),
                userCompany => userCompany.UserId,
                user => user.Id,
                (userCompany, _) => userCompany)
            .Where(userCompany => companyIds.Contains(userCompany.CompanyId))
            .GroupBy(userCompany => userCompany.CompanyId)
            .Select(group => new { CompanyId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.CompanyId, item => item.Count, cancellationToken);
    }

    private static FoundationCompanyDto MapCompany(
        FoundationCompany company,
        string? parentCompanyName,
        int childCount,
        int assignedUserCount) =>
        new(
            company.Id,
            company.Name,
            company.DisplayName,
            company.ExternalCode,
            company.Kind,
            IsAssignableCompany(company),
            company.IsActive,
            company.IsDeleted,
            company.CreatedAtUtc,
            company.UpdatedAtUtc,
            company.ConcurrencyStamp,
            company.ParentCompanyId,
            parentCompanyName,
            childCount,
            assignedUserCount);

    private static FoundationCompanyTreeNodeDto BuildCompanyTreeNode(
        CompanyTreeSource source,
        IReadOnlyDictionary<Guid, IReadOnlyList<CompanyTreeSource>> childrenByParent,
        int depth,
        bool includeCounts)
    {
        var children = childrenByParent.TryGetValue(source.Company.Id, out var childSources)
            ? childSources
                .Select(child => BuildCompanyTreeNode(child, childrenByParent, depth + 1, includeCounts))
                .ToArray()
            : [];
        var assignedUserCount = includeCounts ? source.AssignedUserCount : 0;
        var branchAssignedUserCount = assignedUserCount + children.Sum(child => child.BranchAssignedUserCount);
        var branchCompanyCount = 1 + children.Sum(child => child.BranchCompanyCount);
        var descendantCompanyCount = children.Sum(child =>
            (child.Kind == FoundationCompanyNodeKind.Company ? 1 : 0) + child.DescendantCompanyCount);
        var descendantGroupCount = children.Sum(child =>
            (child.Kind == FoundationCompanyNodeKind.Group ? 1 : 0) + child.DescendantGroupCount);

        return new FoundationCompanyTreeNodeDto(
            source.Company.Id,
            source.Company.Name,
            source.Company.DisplayName,
            source.Company.ExternalCode,
            source.Company.Kind,
            IsAssignableCompany(source.Company),
            source.Company.IsActive,
            source.Company.IsDeleted,
            source.Company.ParentCompanyId,
            source.ParentCompanyName,
            children.Length,
            assignedUserCount,
            branchCompanyCount,
            branchAssignedUserCount,
            descendantCompanyCount,
            descendantGroupCount,
            false,
            false,
            depth,
            source.Company.CreatedAtUtc,
            source.Company.UpdatedAtUtc,
            source.Company.ConcurrencyStamp,
            children);
    }

    private static FoundationCompanyTreeNodeDto? PruneCompanyTreeForSearch(
        FoundationCompanyTreeNodeDto node,
        string search)
    {
        var children = node.Children
            .Select(child => PruneCompanyTreeForSearch(child, search))
            .Where(child => child is not null)
            .Cast<FoundationCompanyTreeNodeDto>()
            .ToArray();
        var isSearchMatch = CompanyTreeNodeMatches(node, search);
        var hasSearchMatch = isSearchMatch || children.Any(child => child.HasSearchMatch);

        return hasSearchMatch
            ? node with
            {
                Children = children,
                IsSearchMatch = isSearchMatch,
                HasSearchMatch = true
            }
            : null;
    }

    private static bool CompanyTreeNodeMatches(FoundationCompanyTreeNodeDto node, string search) =>
        ContainsCompanyTreeSearch(node.Name, search) ||
        ContainsCompanyTreeSearch(node.DisplayName, search) ||
        ContainsCompanyTreeSearch(node.ExternalCode, search);

    private static bool ContainsCompanyTreeSearch(string? value, string search) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Contains(search, StringComparison.OrdinalIgnoreCase);

    private static string? NormalizeCompanyTreeSearch(string? search)
    {
        var normalized = search?.Trim();
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    private static int ClampTake(int take) => Math.Clamp(take <= 0 ? 50 : take, 1, MaxTake);

    private async Task RequireCreateAssignmentPermissionsAsync(
        IReadOnlyCollection<string> roleNames,
        IReadOnlyCollection<Guid> companyIds,
        Guid? defaultCompanyId,
        CancellationToken cancellationToken)
    {
        if (RequiresRoleAssignmentPermission(roleNames) &&
            !await permissionChecker.IsGrantedAsync(FoundationPermissionNames.UsersAssignRoles, cancellationToken))
        {
            throw new FoundationProblemException(
                StatusCodes.Status403Forbidden,
                "Additional permission required",
                "Creating a user with roles other than the standard User role requires permission to assign user roles.",
                "https://foundation.dotnet/problems/permission-required");
        }

        if ((companyIds.Count > 0 || defaultCompanyId is not null) &&
            !await permissionChecker.IsGrantedAsync(FoundationPermissionNames.UsersAssignCompanies, cancellationToken))
        {
            throw new FoundationProblemException(
                StatusCodes.Status403Forbidden,
                "Additional permission required",
                "Creating a user with company assignments requires permission to assign user companies.",
                "https://foundation.dotnet/problems/permission-required");
        }
    }

    private static bool RequiresRoleAssignmentPermission(IReadOnlyCollection<string> roleNames) =>
        roleNames.Count != 1 ||
        !roleNames.Contains(StandardUserRoleName, StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<string> NormalizeCreateRoleNames(IReadOnlyList<string>? roleNames)
    {
        var normalized = roleNames?
            .Select(role => role?.Trim())
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? [];

        if (normalized.Length == 0 ||
            normalized.All(role => string.Equals(role, StandardUserRoleName, StringComparison.OrdinalIgnoreCase)))
        {
            return [StandardUserRoleName];
        }

        return normalized;
    }

    private void RequireExclusiveRoles(IReadOnlyCollection<string> roleNames)
    {
        if (roleNames.Count <= 1 ||
            !roleNames.Any(role => options.Value.RoleAssignment.ExclusiveRoleNames.Contains(role, StringComparer.OrdinalIgnoreCase)))
        {
            return;
        }

        throw new FoundationProblemException(
            StatusCodes.Status400BadRequest,
            "Role assignment rejected",
            "This role must be the user's only role. Remove all other roles before saving.",
            "https://foundation.dotnet/problems/validation-error");
    }

    private async Task<FoundationUserDto?> ReplaceUserRolesLockedAsync(
        Guid id,
        SetUserRolesRequest request,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var requestedRoles = await ResolveAssignableRolesAsync(request.RoleNames, cancellationToken);
        var requestedRoleNames = requestedRoles
            .Select(role => role.Name ?? string.Empty)
            .ToArray();
        RequireExclusiveRoles(requestedRoleNames);
        var requestedRoleIds = requestedRoles
            .Select(role => role.Id)
            .ToHashSet();

        var currentAssignments = await db.UserRoles
            .Where(userRole => userRole.UserId == user.Id)
            .ToListAsync(cancellationToken);
        var currentRoleIds = currentAssignments
            .Select(userRole => userRole.RoleId)
            .ToArray();
        IReadOnlyList<string> currentRoleNames = currentRoleIds.Length == 0
            ? []
            : await db.Roles.AsNoTracking()
                .Where(role => currentRoleIds.Contains(role.Id))
                .OrderBy(role => role.Name)
                .Select(role => role.Name ?? string.Empty)
                .ToListAsync(cancellationToken);

        if (user.IsActive &&
            !user.IsDeleted &&
            currentRoleNames.Contains(AdminRoleName, StringComparer.OrdinalIgnoreCase) &&
            !requestedRoleNames.Contains(AdminRoleName, StringComparer.OrdinalIgnoreCase) &&
            await CountActiveAdminsAsync(cancellationToken) <= 1)
        {
            throw new FoundationProblemException(
                StatusCodes.Status400BadRequest,
                "Validation failed",
                "At least one active admin account must remain. Assign another active admin before removing this role.",
                "https://foundation.dotnet/problems/validation-error");
        }

        db.UserRoles.RemoveRange(currentAssignments.Where(userRole => !requestedRoleIds.Contains(userRole.RoleId)));

        var currentRoleIdSet = currentRoleIds.ToHashSet();
        foreach (var role in requestedRoles.Where(role => !currentRoleIdSet.Contains(role.Id)))
        {
            db.UserRoles.Add(new FoundationUserRole
            {
                UserId = user.Id,
                RoleId = role.Id
            });
        }

        var rolePermissionRows = await db.RolePermissions.AsNoTracking()
            .Where(item => currentRoleIds.Contains(item.RoleId) || requestedRoleIds.Contains(item.RoleId))
            .ToListAsync(cancellationToken);
        var directOverrides = await db.UserPermissions.AsNoTracking()
            .Where(item => item.UserId == user.Id)
            .ToListAsync(cancellationToken);
        var directGrantedPermissionIds = directOverrides
            .Where(item => item.State == FoundationPermissionState.Granted)
            .Select(item => item.PermissionId);
        var directDeniedPermissionIds = directOverrides
            .Where(item => item.State == FoundationPermissionState.Denied)
            .Select(item => item.PermissionId);
        var effectiveBefore = rolePermissionRows
            .Where(item => currentRoleIds.Contains(item.RoleId))
            .Select(item => item.PermissionId)
            .Concat(directGrantedPermissionIds)
            .Except(directDeniedPermissionIds)
            .ToHashSet();
        var effectiveAfter = rolePermissionRows
            .Where(item => requestedRoleIds.Contains(item.RoleId))
            .Select(item => item.PermissionId)
            .Concat(directGrantedPermissionIds)
            .Except(directDeniedPermissionIds)
            .ToHashSet();
        var roleElevation = effectiveAfter.Except(effectiveBefore).Any();
        var entersStrongerPasswordRole =
            !FoundationPasswordPolicy.RequiresStrongerPolicy(currentRoleNames, options.Value.Password) &&
            FoundationPasswordPolicy.RequiresStrongerPolicy(requestedRoleNames, options.Value.Password);
        var requiresPasswordChange = roleElevation || entersStrongerPasswordRole;
        if (requiresPasswordChange)
        {
            user.PasswordChangeRequired = true;
            user.NormalAccessTokenVersion = Guid.NewGuid().ToString("N");
            if (entersStrongerPasswordRole)
            {
                user.PasswordPolicyConfirmedAtUtc = null;
            }
            await tokenService.RevokeActiveRefreshTokensInCurrentUnitOfWorkAsync(
                user.Id,
                FoundationJwtTokenService.PasswordChangeRequiredReason,
                cancellationToken);
        }

        user.ClearPendingCredentialProof();
        user.UpdatedAtUtc = DateTime.UtcNow;
        user.ConcurrencyStamp = NewConcurrencyStamp();

        await WriteAuditAsync(
            "foundation.identity.user.rolesChanged",
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                PreviousRoleNames = currentRoleNames,
                NewRoleNames = requestedRoleNames,
                ChangeRequired = requiresPasswordChange,
                ChangeReason = roleElevation
                    ? "roleElevation"
                    : entersStrongerPasswordRole
                        ? "strongerRoleTransition"
                        : null
            },
            cancellationToken);

        return await MapUserAsync(user, cancellationToken);
    }

    private async Task<IReadOnlyList<FoundationRole>> ResolveAssignableRolesAsync(
        IReadOnlyList<string>? roleNames,
        CancellationToken cancellationToken)
    {
        var normalized = roleNames?
            .Select(role => role?.Trim())
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? [];

        if (normalized.Length == 0)
        {
            throw new FoundationProblemException(
                StatusCodes.Status400BadRequest,
                "Validation failed",
                "At least one active role must be assigned to a user.",
                "https://foundation.dotnet/problems/validation-error");
        }

        var resolved = new List<FoundationRole>(normalized.Length);
        foreach (var roleName in normalized)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var role = await roleManager.FindByNameAsync(roleName);
            if (role is null)
            {
                throw new FoundationProblemException(
                    StatusCodes.Status400BadRequest,
                    "Validation failed",
                    $"Role '{roleName}' does not exist.",
                    "https://foundation.dotnet/problems/validation-error");
            }

            if (!role.IsActive || role.IsDeleted)
            {
                throw new FoundationProblemException(
                    StatusCodes.Status400BadRequest,
                    "Validation failed",
                    $"Role '{role.Name ?? roleName}' is not active and cannot be assigned.",
                    "https://foundation.dotnet/problems/validation-error");
            }

            resolved.Add(role);
        }

        return resolved;
    }

    private static IReadOnlyList<Guid> NormalizeCompanyIds(IReadOnlyList<Guid>? companyIds) =>
        companyIds?
            .Where(companyId => companyId != Guid.Empty)
            .Distinct()
            .ToArray() ?? [];

    private static Guid? NormalizeDefaultCompanyId(Guid? companyId) =>
        companyId is null || companyId == Guid.Empty
            ? null
            : companyId.Value;

    private static Guid? NormalizeCompanyParentId(Guid? companyId) =>
        companyId is null || companyId == Guid.Empty
            ? null
            : companyId.Value;

    private static FoundationCompanyNodeKind NormalizeCompanyKind(FoundationCompanyNodeKind? kind)
    {
        var normalized = kind ?? FoundationCompanyNodeKind.Company;
        if (!IsDefinedCompanyKind(normalized))
        {
            throw ValidationProblem("Company kind must be Company or Group.");
        }

        return normalized;
    }

    private static FoundationCompanyNodeKind NormalizeCompanyKindFilter(FoundationCompanyNodeKind kind)
    {
        if (!IsDefinedCompanyKind(kind))
        {
            throw ValidationProblem("Company kind filter must be Company or Group.");
        }

        return kind;
    }

    private static bool IsDefinedCompanyKind(FoundationCompanyNodeKind kind) =>
        kind is FoundationCompanyNodeKind.Company or FoundationCompanyNodeKind.Group;

    private static void RequireDefinedBranchLifecycleOperation(FoundationCompanyBranchLifecycleOperation operation)
    {
        if (operation is FoundationCompanyBranchLifecycleOperation.Archive or FoundationCompanyBranchLifecycleOperation.Restore)
        {
            return;
        }

        throw ValidationProblem("Company branch lifecycle operation must be Archive or Restore.");
    }

    private static FoundationCompany RequireAssignableCompany(
        Guid companyId,
        IReadOnlyDictionary<Guid, FoundationCompany> companiesById,
        string label)
    {
        if (!companiesById.TryGetValue(companyId, out var company))
        {
            throw ValidationProblem($"{label} '{companyId}' does not exist.");
        }

        if (!company.IsActive || company.IsDeleted)
        {
            throw ValidationProblem($"{label} '{GetCompanyDisplayName(company)}' is not active and cannot be assigned.");
        }

        if (company.Kind == FoundationCompanyNodeKind.Group)
        {
            throw ValidationProblem("Group nodes cannot be assigned to users.");
        }

        return company;
    }

    private static string CompanyCountPolicyMessage(int min, int? max)
    {
        if (max is not null && min == max.Value)
        {
            return min == 1
                ? "Exactly one company must be assigned."
                : $"Exactly {min} companies must be assigned.";
        }

        if (max is not null && min > 0)
        {
            return $"Between {min} and {max.Value} companies must be assigned.";
        }

        if (min > 0)
        {
            return min == 1
                ? "At least one company must be assigned."
                : $"At least {min} companies must be assigned.";
        }

        return max == 1
            ? "At most one company may be assigned."
            : $"At most {max} companies may be assigned.";
    }

    private static string GetCompanyDisplayName(FoundationCompany company) =>
        company.DisplayName ?? company.Name;

    private static string FormatUserAssignmentCount(int count) =>
        count == 1 ? "1 assigned user" : $"{count} assigned users";

    private static string GetCompanyAuditTargetType(FoundationCompany company) =>
        company.Kind.ToString();

    private static bool IsAssignableCompany(FoundationCompany company) =>
        company.Kind == FoundationCompanyNodeKind.Company &&
        company.IsActive &&
        !company.IsDeleted;

    private static string NormalizeRequiredCompanyName(string? name)
    {
        var normalized = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw ValidationProblem("Company name is required.");
        }

        if (normalized.Length > 256)
        {
            throw ValidationProblem("Company name must be 256 characters or fewer.");
        }

        return normalized;
    }

    private static string? NormalizeOptionalCompanyText(string? value, string label, int maxLength)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        if (normalized.Length > maxLength)
        {
            throw ValidationProblem($"{label} must be {maxLength} characters or fewer.");
        }

        return normalized;
    }

    private async Task RequireUniqueCompanyNameAsync(
        string name,
        Guid? excludedCompanyId,
        CancellationToken cancellationToken)
    {
        var normalizedName = name.ToUpperInvariant();
        var exists = await db.Companies.AsNoTracking()
            .AnyAsync(
                company =>
                    (!excludedCompanyId.HasValue || company.Id != excludedCompanyId.Value) &&
                    company.Name.ToUpper() == normalizedName,
                cancellationToken);

        if (exists)
        {
            throw ValidationProblem($"Company name '{name}' is already in use.");
        }
    }

    private static string NormalizeRequiredRoleName(string? name)
    {
        var normalized = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw ValidationProblem("Role name is required.");
        }

        if (normalized.Length > 256)
        {
            throw ValidationProblem("Role name must be 256 characters or fewer.");
        }

        return normalized;
    }

    private static IReadOnlyList<string> NormalizePermissionNames(IReadOnlyList<string>? permissionNames) =>
        permissionNames?
            .Select(permissionName => permissionName?.Trim())
            .Where(permissionName => !string.IsNullOrWhiteSpace(permissionName))
            .Select(permissionName => permissionName!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(permissionName => permissionName, StringComparer.OrdinalIgnoreCase)
            .ToArray() ?? [];

    private static Dictionary<string, FoundationPermissionState> NormalizeUserPermissionOverrides(
        IReadOnlyDictionary<string, FoundationPermissionState>? permissions)
    {
        var result = new Dictionary<string, FoundationPermissionState>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in permissions ?? new Dictionary<string, FoundationPermissionState>())
        {
            var permissionName = item.Key?.Trim();
            if (string.IsNullOrWhiteSpace(permissionName))
            {
                continue;
            }

            if (item.Value is not FoundationPermissionState.Granted and not FoundationPermissionState.Denied)
            {
                throw ValidationProblem("Permission override state must be Granted or Denied.");
            }

            result[permissionName] = item.Value;
        }

        return result;
    }

    private static bool RetainsRolePermissionManagement(IReadOnlyList<string> permissionNames) =>
        permissionNames.Contains(FoundationPermissionNames.IdentityManage, StringComparer.OrdinalIgnoreCase) ||
        permissionNames.Contains(FoundationPermissionNames.RolesManage, StringComparer.OrdinalIgnoreCase);

    private async Task<FoundationActivationDeliveryDto> SendActivationDeliveryAsync(
        FoundationUser user,
        string? publicBaseUrl,
        string? returnPath,
        CancellationToken cancellationToken)
    {
        var token = await userManager.GenerateUserTokenAsync(
            user,
            FoundationActivationTokenProvider.ProviderName,
            ActivationTokenPurpose);
        var expiresAtUtc = user.ActivationExpiresAtUtc ?? ResolveActivationExpiry(DateTime.UtcNow);
        var activationUrl = BuildActivationUrl(publicBaseUrl, returnPath, user, token);
        var deliveryResult = await deliveryService.DeliverAsync(
            new FoundationDeliveryMessage
            {
                Recipient = user.Email ?? user.UserName ?? user.Id.ToString(),
                Subject = AccountActivationSubject,
                MessageType = AccountActivationMessageType,
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = expiresAtUtc,
                ActionUrl = activationUrl,
                ActionLabel = "Activate account",
                Metadata =
                {
                    ["userId"] = user.Id.ToString(),
                    ["expiresAtUtc"] = expiresAtUtc.ToString("O"),
                    ["activationLifetimeDescription"] = FormatActivationLifetime(options.Value.Activation.ActivationTokenLifetimeMinutes)
                }
            },
            cancellationToken);

        return new FoundationActivationDeliveryDto(
            deliveryResult.Delivered,
            deliveryResult.DeliveryKind,
            deliveryResult.MessageId,
            expiresAtUtc);
    }

    private string BuildActivationUrl(
        string? publicBaseUrl,
        string? returnPath,
        FoundationUser user,
        string token)
    {
        var baseUri = ResolveActivationPublicBaseUri(publicBaseUrl);
        var path = ResolveActivationPath(returnPath);
        var activationUri = new Uri(baseUri, path);
        var querySeparator = string.IsNullOrEmpty(activationUri.Query) ? "?" : "&";
        var query =
            $"userId={Uri.EscapeDataString(user.Id.ToString())}" +
            $"&token={Uri.EscapeDataString(token)}";

        return activationUri + querySeparator + query;
    }

    private Uri ResolveActivationPublicBaseUri(string? publicBaseUrl)
    {
        var candidates = new List<string?> { options.Value.Activation.PublicBaseUrl };
        if (options.Value.Activation.AllowRequestPublicBaseUrl)
        {
            candidates.Add(publicBaseUrl);
        }

        if (options.Value.Activation.AllowRequestDerivedPublicBaseUrl)
        {
            var httpRequest = httpContextAccessor.HttpContext?.Request;
            if (httpRequest?.Host.HasValue == true)
            {
                candidates.Add($"{httpRequest.Scheme}://{httpRequest.Host.Value}");
            }
        }

        foreach (var candidate in candidates)
        {
            var uri = TryCreateSafePublicBaseUri(candidate);
            if (uri is not null)
            {
                return uri;
            }
        }

        throw new InvalidOperationException(
            "A safe public base URL is required for Foundation account activation delivery.");
    }

    private Uri? TryCreateSafePublicBaseUri(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            !string.IsNullOrWhiteSpace(uri.UserInfo) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return null;
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !IsDevelopmentOrTestEnvironment())
        {
            return null;
        }

        var builder = new UriBuilder(uri)
        {
            Path = "/",
            Query = string.Empty,
            Fragment = string.Empty
        };

        return builder.Uri;
    }

    private string ResolveActivationPath(string? requestedReturnPath)
    {
        if (options.Value.Activation.AllowRequestReturnPath &&
            IsSafeRelativePath(requestedReturnPath))
        {
            return requestedReturnPath!.Trim();
        }

        return IsSafeRelativePath(options.Value.Activation.PublicActivateAccountPath)
            ? options.Value.Activation.PublicActivateAccountPath.Trim()
            : "/activate-account";
    }

    private static bool IsSafeRelativePath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var path = value.Trim();
        return path.StartsWith("/", StringComparison.Ordinal) &&
               !path.StartsWith("//", StringComparison.Ordinal) &&
               !path.Contains('\\', StringComparison.Ordinal) &&
               !path.Contains("://", StringComparison.Ordinal) &&
               !path.Contains("?", StringComparison.Ordinal) &&
               !path.Contains("#", StringComparison.Ordinal) &&
               path.All(character => !char.IsControl(character));
    }

    private bool IsDevelopmentOrTestEnvironment() =>
        environment.IsDevelopment() ||
        environment.EnvironmentName.Equals("Test", StringComparison.OrdinalIgnoreCase);

    private bool ResolveRequestedTwoFactorRequired(bool? requested) =>
        options.Value.TwoFactor.RequireTwoFactorForUsers || requested == true;

    private async Task EnsureUserIdentityIsUniqueAsync(
        string? userName,
        string? email,
        CancellationToken cancellationToken)
    {
        var normalizedUserName = NormalizeIdentityKey(userManager.NormalizeName(userName));
        var normalizedEmail = NormalizeIdentityKey(userManager.NormalizeEmail(email));
        if (normalizedUserName is null && normalizedEmail is null)
        {
            return;
        }

        var conflicts = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(user =>
                (normalizedUserName != null &&
                    (user.NormalizedUserName == normalizedUserName || user.NormalizedEmail == normalizedUserName)) ||
                (normalizedEmail != null &&
                    (user.NormalizedEmail == normalizedEmail || user.NormalizedUserName == normalizedEmail)))
            .Select(user => new UserIdentityConflict(
                user.NormalizedUserName,
                user.NormalizedEmail,
                user.IsDeleted))
            .ToListAsync(cancellationToken);

        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        AddDuplicateIdentityError(
            errors,
            "userName",
            "user name",
            conflicts.Where(conflict => normalizedUserName != null &&
                (conflict.NormalizedUserName == normalizedUserName || conflict.NormalizedEmail == normalizedUserName)));
        AddDuplicateIdentityError(
            errors,
            "email",
            "email address",
            conflicts.Where(conflict => normalizedEmail != null &&
                (conflict.NormalizedEmail == normalizedEmail || conflict.NormalizedUserName == normalizedEmail)));

        if (errors.Count == 0)
        {
            return;
        }

        var hasDeletedConflict = conflicts.Any(conflict =>
            conflict.IsDeleted &&
            ((normalizedUserName != null &&
                (conflict.NormalizedUserName == normalizedUserName || conflict.NormalizedEmail == normalizedUserName)) ||
             (normalizedEmail != null &&
                (conflict.NormalizedEmail == normalizedEmail || conflict.NormalizedUserName == normalizedEmail))));
        var detail = hasDeletedConflict
            ? "A soft-deleted user already uses one or more identity fields. Restore that user or choose different values; this workflow does not reuse deleted identities."
            : "A user already exists with one or more identity fields.";

        throw ValidationProblem(detail, errors);
    }

    private async Task EnsureReplacementEmailIsAvailableAsync(
        Guid userId,
        string email,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) ||
            !new EmailAddressAttribute().IsValid(email.Trim()))
        {
            throw ValidationProblem("Enter a valid replacement email address.",
                new Dictionary<string, string[]> { ["email"] = ["Enter a valid email address."] });
        }

        var normalized = userManager.NormalizeEmail(email.Trim());
        var conflict = await db.Users.IgnoreQueryFilters().AsNoTracking().AnyAsync(
            candidate => candidate.Id != userId &&
                (candidate.NormalizedEmail == normalized || candidate.NormalizedUserName == normalized),
            cancellationToken);
        if (conflict)
        {
            throw ValidationProblem("Another account already uses this email address.",
                new Dictionary<string, string[]> { ["email"] = ["Choose a different email address."] });
        }
    }

    private static string? NormalizeIdentityKey(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    private static void AddDuplicateIdentityError(
        IDictionary<string, string[]> errors,
        string field,
        string label,
        IEnumerable<UserIdentityConflict> conflicts)
    {
        var conflictList = conflicts.ToArray();
        if (conflictList.Length == 0)
        {
            return;
        }

        errors[field] = conflictList.Any(conflict => conflict.IsDeleted)
            ? [$"A soft-deleted user already uses this {label}. Restore that user or choose a different {label}; this workflow will not reuse deleted identities."]
            : [$"A user with this {label} already exists."];
    }

    private void EnsureActivationEnabled()
    {
        if (options.Value.Activation.Enabled)
        {
            return;
        }

        throw new FoundationProblemException(
            StatusCodes.Status404NotFound,
            "Account activation disabled",
            "Account activation is not enabled.",
            "https://foundation.dotnet/problems/account-activation-disabled");
    }

    private DateTime ResolveActivationExpiry(DateTime now) =>
        now.AddMinutes(Math.Max(1, options.Value.Activation.ActivationTokenLifetimeMinutes));

    private static string FormatActivationLifetime(int lifetimeMinutes)
    {
        var minutes = Math.Max(1, lifetimeMinutes);
        const int minutesPerHour = 60;
        const int minutesPerDay = minutesPerHour * 24;
        const int minutesPerWeek = minutesPerDay * 7;

        if (minutes % minutesPerWeek == 0)
        {
            var weeks = minutes / minutesPerWeek;
            var days = minutes / minutesPerDay;
            var weekText = weeks switch
            {
                1 => "one week",
                4 => "four weeks",
                _ => $"{weeks} weeks"
            };
            var dayText = days == 1 ? "1 day" : $"{days} days";
            return $"{dayText} ({weekText})";
        }

        if (minutes % minutesPerDay == 0)
        {
            var days = minutes / minutesPerDay;
            return days == 1 ? "1 day" : $"{days} days";
        }

        if (minutes % minutesPerHour == 0)
        {
            var hours = minutes / minutesPerHour;
            return hours == 1 ? "1 hour" : $"{hours} hours";
        }

        return minutes == 1 ? "1 minute" : $"{minutes} minutes";
    }

    private static bool IsPendingInvitation(FoundationUser user) =>
        !user.IsDeleted &&
        !user.IsActive &&
        !user.EmailConfirmed &&
        user.InvitationAcceptedAtUtc is null &&
        user.ActivationRevokedAtUtc is null &&
        string.IsNullOrEmpty(user.PasswordHash) &&
        (user.InvitationSentAtUtc is not null || user.ActivationExpiresAtUtc is not null);

    private static string? NormalizeOptionalRoleText(string? value, string label, int maxLength)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        if (normalized.Length > maxLength)
        {
            throw ValidationProblem($"{label} must be {maxLength} characters or fewer.");
        }

        return normalized;
    }

    private static string NormalizeRequiredRoleDescription(string value, int maxLength)
    {
        var normalized = value.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw ValidationProblem("Description must contain a non-blank value when its intent is Set.");
        }

        if (normalized.Length > maxLength)
        {
            throw ValidationProblem($"Description must be {maxLength} characters or fewer.");
        }

        return normalized;
    }

    private static OptionalFieldUpdateResolution<TValue> ResolveOptionalFieldUpdate<TValue>(
        FoundationOptionalFieldUpdateIntent? requestedIntent,
        TValue? requestedValue,
        TValue? currentValue,
        Func<TValue, TValue> normalizeSetValue,
        Func<TValue, bool> hasSetValue,
        string fieldLabel)
        where TValue : class
    {
        FoundationOptionalFieldUpdateIntent intent;
        if (requestedIntent is null)
        {
            if (requestedValue is null)
            {
                intent = FoundationOptionalFieldUpdateIntent.Keep;
            }
            else if (hasSetValue(requestedValue))
            {
                intent = FoundationOptionalFieldUpdateIntent.Set;
            }
            else
            {
                throw ValidationProblem(
                    $"{fieldLabel} is ambiguous when its intent is omitted; omit the value to keep it or use Clear explicitly.");
            }
        }
        else
        {
            intent = requestedIntent.Value;
        }

        return intent switch
        {
            FoundationOptionalFieldUpdateIntent.Keep when requestedValue is null =>
                new(intent, currentValue, currentValue),
            FoundationOptionalFieldUpdateIntent.Clear when requestedValue is null =>
                new(intent, currentValue, null),
            FoundationOptionalFieldUpdateIntent.Set when requestedValue is not null && hasSetValue(requestedValue) =>
                new(intent, currentValue, normalizeSetValue(requestedValue)),
            FoundationOptionalFieldUpdateIntent.Keep or FoundationOptionalFieldUpdateIntent.Clear when requestedValue is not null =>
                throw ValidationProblem($"{fieldLabel} must be null when its intent is {intent}."),
            FoundationOptionalFieldUpdateIntent.Set =>
                throw ValidationProblem($"{fieldLabel} must contain a non-blank value when its intent is Set."),
            _ => throw ValidationProblem($"{fieldLabel} intent is not supported.")
        };
    }

    private sealed record OptionalFieldUpdateResolution<TValue>(
        FoundationOptionalFieldUpdateIntent Intent,
        TValue? PreviousValue,
        TValue? NewValue)
        where TValue : class;

    private async Task RequireUniqueRoleNameAsync(
        string name,
        Guid? excludedRoleId,
        CancellationToken cancellationToken)
    {
        var normalizedName = name.ToUpperInvariant();
        var exists = await db.Roles.AsNoTracking()
            .AnyAsync(
                role =>
                    (!excludedRoleId.HasValue || role.Id != excludedRoleId.Value) &&
                    role.NormalizedName == normalizedName,
                cancellationToken);

        if (exists)
        {
            throw ValidationProblem($"Role name '{name}' is already in use.");
        }
    }

    private static string? GetDefaultCompanyName(ResolvedCompanyAssignment assignment) =>
        assignment.DefaultCompanyId is null
            ? null
            : assignment.Companies
                .Where(company => company.Id == assignment.DefaultCompanyId.Value)
                .Select(GetCompanyDisplayName)
                .FirstOrDefault();

    private static FoundationProblemException ValidationProblem(string detail) =>
        new(
            StatusCodes.Status400BadRequest,
            "Validation failed",
            detail,
            "https://foundation.dotnet/problems/validation-error");

    private static FoundationProblemException ValidationProblem(
        string detail,
        IReadOnlyDictionary<string, string[]> errors) =>
        new(
            StatusCodes.Status400BadRequest,
            "Validation failed",
            detail,
            "https://foundation.dotnet/problems/validation-error",
            new Dictionary<string, object?>
            {
                ["errors"] = errors
            });

    private void RejectCurrentUserAction(Guid id, string title, string detail)
    {
        if (currentUser.UserId != id)
        {
            return;
        }

        throw new FoundationProblemException(
            StatusCodes.Status403Forbidden,
            title,
            detail,
            "https://foundation.dotnet/problems/forbidden");
    }

    private async Task EnsureCanDeactivateAdminUserAsync(
        FoundationUser user,
        string actionLabel,
        CancellationToken cancellationToken)
    {
        if (!user.IsActive ||
            user.IsDeleted ||
            !await HasActiveAdminRoleAsync(user.Id, cancellationToken) ||
            await CountActiveAdminsAsync(cancellationToken) > 1)
        {
            return;
        }

        throw new FoundationProblemException(
            StatusCodes.Status400BadRequest,
            "Validation failed",
            $"At least one active admin account must remain. Assign another active admin before {actionLabel}.",
            "https://foundation.dotnet/problems/validation-error");
    }

    private Task<bool> HasActiveAdminRoleAsync(Guid userId, CancellationToken cancellationToken) =>
        db.UserRoles.AsNoTracking()
            .Join(
                db.Roles.AsNoTracking(),
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => new { userRole, role })
            .AnyAsync(
                item =>
                    item.userRole.UserId == userId &&
                    item.role.IsActive &&
                    !item.role.IsDeleted &&
                    item.role.NormalizedName == "ADMIN",
                cancellationToken);

    private Task<int> CountActiveAdminsAsync(CancellationToken cancellationToken) =>
        db.UserRoles.AsNoTracking()
            .Join(
                db.Users.AsNoTracking(),
                userRole => userRole.UserId,
                user => user.Id,
                (userRole, user) => new { userRole, user })
            .Join(
                db.Roles.AsNoTracking(),
                userRoleAndUser => userRoleAndUser.userRole.RoleId,
                role => role.Id,
                (userRoleAndUser, role) => new { userRoleAndUser.user, role })
            .Where(
                item =>
                    item.user.IsActive &&
                    !item.user.IsDeleted &&
                    item.role.IsActive &&
                    !item.role.IsDeleted &&
                    item.role.NormalizedName == "ADMIN")
            .Select(item => item.user.Id)
            .Distinct()
            .CountAsync(cancellationToken);

    private async Task AcquireRoleAssignmentDatabaseLockAsync(
        IDbContextTransaction transaction,
        CancellationToken cancellationToken) =>
        await AcquireAssignmentDatabaseLockAsync(
            transaction,
            SqlServerRoleAssignmentLockResource,
            "Role assignment conflict",
            "Another role assignment is in progress. Refresh and try again.",
            "https://foundation.dotnet/problems/role-assignment-conflict",
            cancellationToken);

    private async Task AcquireAssignmentDatabaseLockAsync(
        IDbContextTransaction transaction,
        string resource,
        string title,
        string detail,
        string type,
        CancellationToken cancellationToken)
    {
        if (!UsesSqlServer())
        {
            return;
        }

        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        var resourceParameter = command.CreateParameter();
        resourceParameter.ParameterName = "@resource";
        resourceParameter.Value = resource;
        command.Parameters.Add(resourceParameter);

        command.CommandText = """
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = @resource,
                @LockMode = N'Exclusive',
                @LockOwner = N'Transaction',
                @LockTimeout = 10000;
            SELECT @result;
            """;

        var result = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
        if (result < 0)
        {
            throw new FoundationProblemException(
                StatusCodes.Status409Conflict,
                title,
                detail,
                type);
        }
    }

    private bool UsesSqlServer() =>
        db.Database.ProviderName?.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsAdminRoleRequest(IEnumerable<string> roles) =>
        roles.Any(role => string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase));

    private static bool IsAdminRole(FoundationRole role) =>
        string.Equals(role.NormalizedName, "ADMIN", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(role.Name, "Admin", StringComparison.OrdinalIgnoreCase);

    private static FoundationUserLifecycleStatus ComputeLifecycleStatus(
        FoundationUser user,
        DateTimeOffset now)
    {
        if (user.IsDeleted)
        {
            return FoundationUserLifecycleStatus.Deleted;
        }

        if (IsLocked(user, now))
        {
            return FoundationUserLifecycleStatus.Locked;
        }

        if (IsPendingInvitation(user))
        {
            return FoundationUserLifecycleStatus.Invited;
        }

        return user.IsActive
            ? FoundationUserLifecycleStatus.Active
            : FoundationUserLifecycleStatus.Disabled;
    }

    private static bool IsLocked(FoundationUser user, DateTimeOffset now) =>
        user.LockoutEnd is not null && user.LockoutEnd > now;

    private static FoundationUserLifecycleStatus? ResolveLifecycleFilter(UserListFilter filter)
    {
        if (filter.LifecycleStatus is not null)
        {
            return filter.LifecycleStatus;
        }

        return Enum.TryParse<FoundationUserLifecycleStatus>(filter.Status, ignoreCase: true, out var status)
            ? status
            : null;
    }

    private static IQueryable<FoundationUser> ApplyLifecycleFilter(
        IQueryable<FoundationUser> query,
        FoundationUserLifecycleStatus status,
        DateTimeOffset now) =>
        status switch
        {
            FoundationUserLifecycleStatus.Invited => query.Where(user =>
                !user.IsDeleted &&
                !user.IsActive &&
                !user.EmailConfirmed &&
                user.InvitationAcceptedAtUtc == null &&
                user.ActivationRevokedAtUtc == null &&
                (user.PasswordHash == null || user.PasswordHash == string.Empty) &&
                (user.InvitationSentAtUtc != null || user.ActivationExpiresAtUtc != null)),
            FoundationUserLifecycleStatus.Deleted => query.Where(user => user.IsDeleted),
            FoundationUserLifecycleStatus.Locked => query.Where(user => !user.IsDeleted && user.LockoutEnd != null && user.LockoutEnd > now),
            FoundationUserLifecycleStatus.Disabled => query.Where(user =>
                !user.IsDeleted &&
                !user.IsActive &&
                !(!user.EmailConfirmed &&
                  user.InvitationAcceptedAtUtc == null &&
                  user.ActivationRevokedAtUtc == null &&
                  (user.PasswordHash == null || user.PasswordHash == string.Empty) &&
                  (user.InvitationSentAtUtc != null || user.ActivationExpiresAtUtc != null))),
            FoundationUserLifecycleStatus.Active => query.Where(user =>
                !user.IsDeleted &&
                user.IsActive &&
                (user.LockoutEnd == null || user.LockoutEnd <= now)),
            _ => query.Where(_ => false)
        };

    private static string NewConcurrencyStamp() => Guid.NewGuid().ToString("N");

    private static void RequireMatchingConcurrencyStamp(
        string? provided,
        string? current,
        string entityName)
    {
        if (string.IsNullOrWhiteSpace(provided))
        {
            throw new FoundationProblemException(
                StatusCodes.Status400BadRequest,
                "Concurrency stamp required",
                $"A current concurrency stamp is required to update this {entityName}.",
                "https://foundation.dotnet/problems/concurrency-stamp-required");
        }

        if (!string.Equals(provided, current, StringComparison.Ordinal))
        {
            throw new FoundationProblemException(
                StatusCodes.Status409Conflict,
                "Concurrency conflict",
                $"The {entityName} has changed since it was read. Refresh it and retry the update.",
                "https://foundation.dotnet/problems/concurrency-conflict");
        }
    }

    private Task WriteAuditAsync(
        string eventType,
        string targetType,
        string? targetId,
        string? targetDisplayName,
        object? metadata,
        CancellationToken cancellationToken) =>
        auditWriter.WriteAsync(
            new FoundationIdentityAuditEventWriteModel
            {
                EventType = eventType,
                Outcome = "Success",
                TargetType = targetType,
                TargetId = targetId,
                TargetDisplayName = targetDisplayName,
                MetadataJson = metadata is null
                    ? null
                    : JsonSerializer.Serialize(metadata, AuditMetadataJsonOptions)
            },
            cancellationToken);

    private sealed record ResolvedCompanyAssignment(
        IReadOnlyList<FoundationCompany> Companies,
        Guid? DefaultCompanyId);

    private sealed class RoleSummaryRow
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public string? Description { get; init; }

        public bool IsSystemRole { get; init; }

        public bool IsActive { get; init; }

        public bool IsDeleted { get; init; }

        public DateTime CreatedAtUtc { get; init; }

        public DateTime? UpdatedAtUtc { get; init; }

        public string? ConcurrencyStamp { get; init; }

        public int UserCount { get; init; }

        public int PermissionCount { get; init; }

        public int StatusSortRank { get; init; }
    }

    private sealed record CompanyAssignmentSnapshot(
        Guid Id,
        string Name,
        string? DisplayName,
        bool IsDefault);

    private sealed record CompanyTreeSource(
        FoundationCompany Company,
        int AssignedUserCount,
        string? ParentCompanyName);

    private sealed record CompanyBranchLifecycleImpact(
        FoundationCompany Root,
        IReadOnlyList<FoundationCompany> AffectedCompanies,
        FoundationCompanyBranchLifecyclePreviewDto Preview);

    private sealed record UserIdentityConflict(
        string? NormalizedUserName,
        string? NormalizedEmail,
        bool IsDeleted);

    private sealed record EffectivePermissionRequestContext(
        IReadOnlyList<EffectivePermissionEvaluation> Evaluations,
        IReadOnlyList<FoundationEffectiveRequestedPermissionDto> RequestedPermissions,
        FoundationPermissionMatchMode MatchMode,
        string? Search,
        int UserSkip,
        int UserTake,
        FoundationEffectivePermissionUserSortField UserSortBy,
        TableSortDirection UserSortDirection,
        int RoleSkip,
        int RoleTake,
        FoundationEffectivePermissionRoleSortField RoleSortBy,
        TableSortDirection RoleSortDirection);

    private sealed record EffectivePermissionEvaluation(
        FoundationPermission RequestedPermission,
        string? CompatibilityPermissionName,
        FoundationPermission? CompatibilityPermission);

    private sealed record EffectivePermissionUserOverrideSource(
        Guid UserId,
        Guid PermissionId,
        FoundationPermissionState State);

    private sealed record EffectivePermissionUserRoleGrantSource(
        Guid UserId,
        Guid RoleId,
        string RoleName,
        Guid PermissionId,
        string PermissionName);

    private sealed record EffectivePermissionUserGrantSource(
        Guid UserId,
        Guid PermissionId);

    private sealed record EffectivePermissionRolePermissionSource(
        Guid RoleId,
        Guid PermissionId);

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        var errors = result.Errors
            .Select(error => error.Description)
            .Where(description => !string.IsNullOrWhiteSpace(description))
            .ToArray();

        throw new FoundationProblemException(
            StatusCodes.Status400BadRequest,
            "Validation failed",
            errors.Length == 0
                ? "The request contains invalid identity data."
                : string.Join("; ", errors),
            "https://foundation.dotnet/problems/validation-error",
            new Dictionary<string, object?>
            {
                ["errors"] = errors
            });
    }
}
