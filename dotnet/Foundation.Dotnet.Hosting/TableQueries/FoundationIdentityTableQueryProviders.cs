using Foundation.Dotnet.Application.CompanyMetadata;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.TableQueries;
using Foundation.Dotnet.Infrastructure.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Foundation.Dotnet.Hosting.TableQueries;

internal static class FoundationIdentityTableQueryGuardrails
{
    public const int SmallIdentityMaxMaterializedRows = 5000;
    public const int AuditEventsMaxMaterializedRows = 1000;

    public static readonly TableQueryProcessingGuardrailsDto SmallIdentityProcessing = new(
        TableQueryProcessingMode.SmallTableInMemoryAllowed,
        SmallIdentityMaxMaterializedRows,
        AllowsCalculatedFieldFiltering: true);

    public static readonly TableQueryProcessingGuardrailsDto BoundedAuditProcessing = new(
        TableQueryProcessingMode.Mixed,
        AuditEventsMaxMaterializedRows);
}

public sealed class FoundationIdentityUsersTableQueryProvider(
    FoundationDbContext db,
    IOptions<FoundationTableQueryOptions> options) : ITableQueryProvider
{
    public const string Key = "foundation.identity.users";
    private const int UsersMaxTake = 250;
    private static readonly TableFilterOperator[] EqualsOrInOperators =
    [
        TableFilterOperator.Equals,
        TableFilterOperator.In
    ];

    public string TableKey => Key;

    public Task<TableDefinitionDto> GetDefinitionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(GetDefinition(options.Value));

    public async Task<TableQueryResultDto> QueryAsync(
        TableQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        var definition = GetDefinition(options.Value);
        ValidateRequest(definition, request, options.Value);

        var now = DateTimeOffset.UtcNow;
        var search = NormalizeSearch(request.Search);
        var filters = request.Filters ?? [];
        var sort = request.Sort ?? [];
        var requestedFacets = ResolveRequestedFacets(definition, request.Facets ?? []);
        var paging = definition.Paging ?? new TablePagingDefinitionDto(options.Value.DefaultTake, options.Value.MaxTake);
        var skip = Math.Max(0, request.Skip);
        var take = Math.Clamp(
            request.Take ?? paging.DefaultTake,
            1,
            request.CompleteResult ? options.Value.MaxExportRows : paging.MaxTake);
        var companyBranchFilterIds = await ResolveCompanyBranchFilterIdsAsync(filters, cancellationToken);
        var permissionFilterUserIdsByFilter = await ResolvePermissionFilterUserIdsByFilterAsync(filters, cancellationToken);

        var searchedUsers = ApplySearch(db.Users.AsNoTracking(), search, now);
        var filteredUsers = ApplyFilters(searchedUsers, filters, now, companyBranchFilterIds, permissionFilterUserIdsByFilter);
        var total = await filteredUsers.CountAsync(cancellationToken);
        var unfilteredTotal = search is not null || filters.Count > 0
            ? await db.Users.AsNoTracking().CountAsync(cancellationToken)
            : total;
        var pageQuery = ApplySort(ProjectUsers(filteredUsers, now), sort);
        var pageRows = await pageQuery
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        var pageUserIds = pageRows.Select(row => row.UserId).ToArray();
        var roleNamesByUser = await LoadRoleNamesByUserAsync(pageUserIds, cancellationToken);
        var companiesByUser = await LoadCompaniesByUserAsync(pageUserIds, cancellationToken);
        var lastAdminActionByUser = await LoadLastAdminActionByUserAsync(pageUserIds, cancellationToken);
        var facets = await BuildFacetsAsync(
            searchedUsers,
            filters,
            requestedFacets,
            now,
            companyBranchFilterIds,
            permissionFilterUserIdsByFilter,
            cancellationToken);

        var rows = pageRows.Select(row =>
        {
            var roleNames = roleNamesByUser.GetValueOrDefault(row.UserId) ?? [];
            var companies = companiesByUser.GetValueOrDefault(row.UserId) ?? [];
            var defaultCompany = companies.FirstOrDefault(company => company.IsDefault) ??
                                 companies.FirstOrDefault(company => company.CompanyId == row.DefaultCompanyId);
            var defaultCompanyName = row.DefaultCompanyName ?? defaultCompany?.CompanyName;
            var companyNames = companies
                .Select(company => company.CompanyName)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var lifecycleStatus = ComputeLifecycleStatus(row, now).ToString();

            return new Dictionary<string, object?>
            {
                ["userId"] = row.UserId,
                ["userName"] = row.UserName,
                ["email"] = row.Email,
                ["displayName"] = row.DisplayName,
                ["firstName"] = row.FirstName,
                ["lastName"] = row.LastName,
                ["lifecycleStatus"] = lifecycleStatus,
                ["status"] = lifecycleStatus,
                ["isActive"] = row.IsActive,
                ["isDeleted"] = row.IsDeleted,
                ["emailConfirmed"] = row.EmailConfirmed,
                ["twoFactorEnabled"] = row.TwoFactorEnabled,
                ["twoFactorRequired"] = row.TwoFactorRequired,
                ["isLocked"] = row.IsLocked,
                ["locked"] = row.IsLocked,
                ["lockoutEndUtc"] = row.LockoutEnd?.UtcDateTime,
                ["accessFailedCount"] = row.AccessFailedCount,
                ["defaultCompanyId"] = row.DefaultCompanyId,
                ["companyId"] = row.DefaultCompanyId,
                ["defaultCompanyName"] = defaultCompanyName,
                ["company"] = defaultCompanyName,
                ["companyNames"] = string.Join(", ", companyNames),
                ["roles"] = string.Join(", ", roleNames),
                ["role"] = string.Join(", ", roleNames),
                ["roleNames"] = roleNames,
                ["companyCount"] = companies.Count,
                ["createdAtUtc"] = row.CreatedAtUtc,
                ["updatedAtUtc"] = row.UpdatedAtUtc,
                ["lastAdminActionAtUtc"] = lastAdminActionByUser.GetValueOrDefault(row.UserId),
                ["lastLoginAtUtc"] = null,
                ["concurrencyStamp"] = row.ConcurrencyStamp
            };
        }).ToList<IReadOnlyDictionary<string, object?>>();

        return new TableQueryResultDto(
            definition.TableKey,
            definition.Title,
            definition.Columns,
            rows,
            total,
            skip,
            take,
            facets,
            unfilteredTotal);
    }

    private static TableDefinitionDto GetDefinition(FoundationTableQueryOptions tableOptions) =>
        new(
            Key,
            "Foundation Identity Users",
            [
                new("userId", "User Id", TableFieldDataType.Guid, Filterable: false, IsKey: true, IncludeInExport: false),
                new("userName", "User Name", TableFieldDataType.String, Filterable: false, ExportHeader: "User name"),
                new("email", "Email", TableFieldDataType.String, Filterable: false, ExportHeader: "Email"),
                new("displayName", "Display Name", TableFieldDataType.String, Filterable: false, ExportHeader: "Display name"),
                new("firstName", "First Name", TableFieldDataType.String, Filterable: false, VisibleByDefault: false, IncludeInExport: false),
                new("lastName", "Last Name", TableFieldDataType.String, Filterable: false, VisibleByDefault: false, IncludeInExport: false),
                new("lifecycleStatus", "Lifecycle", TableFieldDataType.String, Filterable: true, Sortable: true, FilterOperators: EqualsOrInOperators, ExportHeader: "Status"),
                new("status", "Status", TableFieldDataType.String, Filterable: true, Sortable: true, VisibleByDefault: false, FilterOperators: EqualsOrInOperators, IncludeInExport: false),
                new("isActive", "Active", TableFieldDataType.Boolean, FilterOperators: EqualsOrInOperators, IncludeInExport: false),
                new("isDeleted", "Deleted", TableFieldDataType.Boolean, FilterOperators: EqualsOrInOperators, IncludeInExport: false),
                new("emailConfirmed", "Email Confirmed", TableFieldDataType.Boolean, FilterOperators: EqualsOrInOperators, ExportHeader: "Email confirmed"),
                new("twoFactorEnabled", "2FA", TableFieldDataType.Boolean, FilterOperators: EqualsOrInOperators, ExportHeader: "2FA enabled"),
                new("twoFactorRequired", "2FA Required", TableFieldDataType.Boolean, FilterOperators: EqualsOrInOperators, ExportHeader: "2FA required"),
                new("isLocked", "Locked", TableFieldDataType.Boolean, FilterOperators: EqualsOrInOperators, IncludeInExport: false),
                new("locked", "Locked Filter", TableFieldDataType.Boolean, VisibleByDefault: false, FilterOperators: EqualsOrInOperators, IncludeInExport: false),
                new("lockoutEndUtc", "Lockout End", TableFieldDataType.DateTime, Filterable: false, Format: "u", ExportHeader: "Lockout end"),
                new("accessFailedCount", "Failed Access", TableFieldDataType.Integer, Filterable: false, IncludeInExport: false),
                new("defaultCompanyId", "Default Company Id", TableFieldDataType.Guid, VisibleByDefault: false, FilterOperators: EqualsOrInOperators, IncludeInExport: false),
                new("companyId", "Company Id", TableFieldDataType.Guid, Sortable: false, VisibleByDefault: false, FilterOperators: EqualsOrInOperators, IncludeInExport: false),
                new("companyBranchId", "Company Branch Id", TableFieldDataType.Guid, Sortable: false, VisibleByDefault: false, FilterOperators: EqualsOrInOperators, IncludeInExport: false),
                new("defaultCompanyName", "Default Company", TableFieldDataType.String, Filterable: false, ExportHeader: "Company"),
                new("company", "Company", TableFieldDataType.String, Filterable: false, Sortable: false, VisibleByDefault: false, IncludeInExport: false),
                new("companyNames", "Companies", TableFieldDataType.String, Filterable: false, Sortable: false, VisibleByDefault: false, IncludeInExport: false),
                new("roles", "Roles", TableFieldDataType.String, Filterable: false, Sortable: false, ExportHeader: "Roles"),
                new("role", "Role Filter", TableFieldDataType.String, Sortable: false, VisibleByDefault: false, FilterOperators: EqualsOrInOperators, IncludeInExport: false),
                new("roleNames", "Role Names", TableFieldDataType.String, Filterable: false, Sortable: false, VisibleByDefault: false, IncludeInExport: false),
                new("permission", "Effective Permission", TableFieldDataType.String, Sortable: false, VisibleByDefault: false, FilterOperators: EqualsOrInOperators, IncludeInExport: false),
                new("companyCount", "Companies", TableFieldDataType.Integer, Filterable: false, Sortable: false, IncludeInExport: false),
                new("createdAtUtc", "Created", TableFieldDataType.DateTime, Filterable: false, Format: "u", ExportHeader: "Created"),
                new("updatedAtUtc", "Updated", TableFieldDataType.DateTime, Filterable: false, Format: "u", ExportHeader: "Updated"),
                new("lastAdminActionAtUtc", "Last Admin Action", TableFieldDataType.DateTime, Filterable: false, Sortable: false, Format: "u", IncludeInExport: false),
                new("lastLoginAtUtc", "Last Login", TableFieldDataType.DateTime, Filterable: false, Sortable: false, Format: "u", IncludeInExport: false),
                new("concurrencyStamp", "Concurrency Stamp", TableFieldDataType.String, Filterable: false, Sortable: false, VisibleByDefault: false, IncludeInExport: false)
            ],
            CanExport: true,
            KeyFields: ["userId"],
            Facets:
            [
                new(
                    "lifecycleStatus",
                    "Lifecycle",
                    TableFieldDataType.String,
                    Multiple: false,
                    Options: Enum.GetNames<FoundationUserLifecycleStatus>()
                        .Where(status => !string.Equals(status, nameof(FoundationUserLifecycleStatus.Archived), StringComparison.OrdinalIgnoreCase))
                        .Select(status => new TableFacetOptionDefinitionDto(status, status))
                        .ToArray()),
                new("role", "Role", TableFieldDataType.String),
                new("companyId", "Company", TableFieldDataType.Guid, Multiple: false),
                new("twoFactorEnabled", "2FA", TableFieldDataType.Boolean, Multiple: false),
                new("twoFactorRequired", "2FA Required", TableFieldDataType.Boolean, Multiple: false),
                new("emailConfirmed", "Email Confirmed", TableFieldDataType.Boolean, Multiple: false),
                new("isLocked", "Locked", TableFieldDataType.Boolean, Multiple: false)
            ],
            RequiredPermissionName: FoundationPermissionNames.UsersView,
            Processing: new(TableQueryProcessingMode.ServerSide),
            SearchEnabled: true,
            SearchFields: ["userName", "email", "displayName", "firstName", "lastName", "role", "company", "defaultCompanyName"],
            StableSort:
            [
                new() { Field = "userName" },
                new() { Field = "userId" }
            ],
            Paging: new(Math.Min(tableOptions.DefaultTake, UsersMaxTake), Math.Min(tableOptions.MaxTake, UsersMaxTake)));

    private IQueryable<FoundationUser> ApplySearch(
        IQueryable<FoundationUser> query,
        string? search,
        DateTimeOffset now)
    {
        if (search is null)
        {
            return query;
        }

        var normalized = search.ToUpperInvariant();
        return query.Where(user =>
            (user.NormalizedUserName != null && user.NormalizedUserName.Contains(normalized)) ||
            (user.NormalizedEmail != null && user.NormalizedEmail.Contains(normalized)) ||
            (user.DisplayName != null && user.DisplayName.ToUpper().Contains(normalized)) ||
            (user.FirstName != null && user.FirstName.ToUpper().Contains(normalized)) ||
            (user.LastName != null && user.LastName.ToUpper().Contains(normalized)) ||
            db.UserRoles.AsNoTracking()
                .Join(
                    db.Roles.AsNoTracking(),
                    userRole => userRole.RoleId,
                    role => role.Id,
                    (userRole, role) => new { userRole.UserId, role.Name, role.NormalizedName })
                .Any(role =>
                    role.UserId == user.Id &&
                    ((role.NormalizedName != null && role.NormalizedName.Contains(normalized)) ||
                     (role.Name != null && role.Name.ToUpper().Contains(normalized)))) ||
            db.UserCompanies.AsNoTracking()
                .Join(
                    db.Companies.AsNoTracking(),
                    userCompany => userCompany.CompanyId,
                    company => company.Id,
                    (userCompany, company) => new { userCompany.UserId, company.Name, company.DisplayName, company.ExternalCode })
                .Any(company =>
                    company.UserId == user.Id &&
                    (company.Name.ToUpper().Contains(normalized) ||
                     (company.DisplayName != null && company.DisplayName.ToUpper().Contains(normalized)) ||
                     (company.ExternalCode != null && company.ExternalCode.ToUpper().Contains(normalized)))) ||
            db.Companies.AsNoTracking()
                .Any(company =>
                    user.DefaultCompanyId != null &&
                    company.Id == user.DefaultCompanyId &&
                    (company.Name.ToUpper().Contains(normalized) ||
                     (company.DisplayName != null && company.DisplayName.ToUpper().Contains(normalized)) ||
                     (company.ExternalCode != null && company.ExternalCode.ToUpper().Contains(normalized)))));
    }

    private IQueryable<FoundationUser> ApplyFilters(
        IQueryable<FoundationUser> query,
        IReadOnlyList<TableFilterCondition> filters,
        DateTimeOffset now,
        IReadOnlyDictionary<Guid, IReadOnlyCollection<Guid>> companyBranchFilterIds,
        IReadOnlyDictionary<TableFilterCondition, IReadOnlyCollection<Guid>> permissionFilterUserIdsByFilter)
    {
        foreach (var filter in filters)
        {
            query = ApplyFilter(query, filter, now, companyBranchFilterIds, permissionFilterUserIdsByFilter);
        }

        return query;
    }

    private IQueryable<FoundationUser> ApplyFilter(
        IQueryable<FoundationUser> query,
        TableFilterCondition filter,
        DateTimeOffset now,
        IReadOnlyDictionary<Guid, IReadOnlyCollection<Guid>> companyBranchFilterIds,
        IReadOnlyDictionary<TableFilterCondition, IReadOnlyCollection<Guid>> permissionFilterUserIdsByFilter)
    {
        var values = GetFilterValues(filter);
        return NormalizeField(filter.Field) switch
        {
            "lifecycleStatus" or "status" => ApplyLifecycleFilter(query, values.Select(ParseLifecycleStatus).ToArray(), now),
            "role" => ApplyRoleFilter(query, values),
            "permission" => ApplyPermissionFilter(query, filter, permissionFilterUserIdsByFilter),
            "companyId" => ApplyCompanyFilter(query, values.Select(ParseGuid).ToArray()),
            "companyBranchId" => ApplyCompanyBranchFilter(query, values.Select(ParseGuid).ToArray(), companyBranchFilterIds),
            "defaultCompanyId" => ApplyDefaultCompanyFilter(query, values.Select(ParseGuid).ToArray()),
            "isActive" => ApplyBooleanFilter(query, user => user.IsActive, values),
            "isDeleted" => ApplyBooleanFilter(query, user => user.IsDeleted, values),
            "emailConfirmed" => ApplyBooleanFilter(query, user => user.EmailConfirmed, values),
            "twoFactorEnabled" => ApplyBooleanFilter(query, user => user.TwoFactorEnabled, values),
            "twoFactorRequired" => ApplyBooleanFilter(query, user => user.TwoFactorRequired, values),
            "isLocked" or "locked" => ApplyLockedFilter(query, values, now),
            _ => query
        };
    }

    private static IQueryable<FoundationUser> ApplyLifecycleFilter(
        IQueryable<FoundationUser> query,
        IReadOnlyCollection<FoundationUserLifecycleStatus> statuses,
        DateTimeOffset now)
    {
        if (statuses.Count == 0)
        {
            return query.Where(_ => false);
        }

        var includeInvited = statuses.Contains(FoundationUserLifecycleStatus.Invited);
        var includeDeleted = statuses.Contains(FoundationUserLifecycleStatus.Deleted);
        var includeLocked = statuses.Contains(FoundationUserLifecycleStatus.Locked);
        var includeDisabled = statuses.Contains(FoundationUserLifecycleStatus.Disabled);
        var includeActive = statuses.Contains(FoundationUserLifecycleStatus.Active);

        return query.Where(user =>
            (includeInvited &&
                !user.IsDeleted &&
                !user.IsActive &&
                !user.EmailConfirmed &&
                user.InvitationAcceptedAtUtc == null &&
                user.ActivationRevokedAtUtc == null &&
                (user.PasswordHash == null || user.PasswordHash == string.Empty) &&
                (user.InvitationSentAtUtc != null || user.ActivationExpiresAtUtc != null)) ||
            (includeDeleted && user.IsDeleted) ||
            (includeLocked && !user.IsDeleted && user.LockoutEnd != null && user.LockoutEnd > now) ||
            (includeDisabled &&
                !user.IsDeleted &&
                (user.LockoutEnd == null || user.LockoutEnd <= now) &&
                !user.IsActive &&
                !(!user.EmailConfirmed &&
                  user.InvitationAcceptedAtUtc == null &&
                  user.ActivationRevokedAtUtc == null &&
                  (user.PasswordHash == null || user.PasswordHash == string.Empty) &&
                  (user.InvitationSentAtUtc != null || user.ActivationExpiresAtUtc != null))) ||
            (includeActive &&
                !user.IsDeleted &&
                user.IsActive &&
                (user.LockoutEnd == null || user.LockoutEnd <= now)));
    }

    private IQueryable<FoundationUser> ApplyRoleFilter(
        IQueryable<FoundationUser> query,
        IReadOnlyCollection<string> values)
    {
        var normalizedRoles = values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim().ToUpperInvariant())
            .ToArray();
        return query.Where(user => db.UserRoles.AsNoTracking()
            .Join(
                db.Roles.AsNoTracking().Where(role => role.NormalizedName != null && normalizedRoles.Contains(role.NormalizedName)),
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => userRole)
            .Any(userRole => userRole.UserId == user.Id));
    }

    private static IQueryable<FoundationUser> ApplyPermissionFilter(
        IQueryable<FoundationUser> query,
        TableFilterCondition filter,
        IReadOnlyDictionary<TableFilterCondition, IReadOnlyCollection<Guid>> permissionFilterUserIdsByFilter)
    {
        if (!permissionFilterUserIdsByFilter.TryGetValue(filter, out var userIds))
        {
            throw new InvalidOperationException($"Permission filter '{filter.Field}' could not be resolved.");
        }

        var ids = userIds.ToArray();
        return query.Where(user => ids.Contains(user.Id));
    }

    private async Task<IReadOnlyDictionary<TableFilterCondition, IReadOnlyCollection<Guid>>> ResolvePermissionFilterUserIdsByFilterAsync(
        IReadOnlyList<TableFilterCondition> filters,
        CancellationToken cancellationToken)
    {
        var permissionFilters = filters
            .Where(filter => string.Equals(NormalizeField(filter.Field), "permission", StringComparison.Ordinal))
            .ToArray();
        if (permissionFilters.Length == 0)
        {
            return new Dictionary<TableFilterCondition, IReadOnlyCollection<Guid>>();
        }

        var result = new Dictionary<TableFilterCondition, IReadOnlyCollection<Guid>>();
        foreach (var filter in permissionFilters)
        {
            var permissionNames = NormalizePermissionFilterNames(GetFilterValues(filter));
            if (permissionNames.Count == 0)
            {
                throw new InvalidOperationException($"Permission filter '{filter.Field}' requires at least one permission name.");
            }

            var matchMode = filter.Operator == TableFilterOperator.In
                ? FoundationPermissionMatchMode.Any
                : FoundationPermissionMatchMode.All;
            result[filter] = await ResolveMatchingEffectiveUserIdsAsync(permissionNames, matchMode, cancellationToken);
        }

        return result;
    }

    private async Task<Guid[]> ResolveMatchingEffectiveUserIdsAsync(
        IReadOnlyList<string> permissionNames,
        FoundationPermissionMatchMode matchMode,
        CancellationToken cancellationToken)
    {
        if (matchMode is not FoundationPermissionMatchMode.All and not FoundationPermissionMatchMode.Any)
        {
            throw new InvalidOperationException("Permission match mode must be All or Any.");
        }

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
            throw new InvalidOperationException(
                $"Unknown, inactive, or deleted permission names: {string.Join(", ", missingPermissionNames)}.");
        }

        var activePermissionsByName = permissionCatalog
            .Where(permission => permission.IsActive && !permission.IsDeleted)
            .ToDictionary(permission => permission.Name, StringComparer.OrdinalIgnoreCase);
        var evaluations = permissionNames
            .Select(permissionName =>
            {
                var permission = activePermissionsByName[permissionName];
                var compatibilityPermissionName = FoundationPermissionNames.GetCompatibilityPermission(permission.Name);
                var compatibilityPermission = compatibilityPermissionName is not null &&
                                              activePermissionsByName.TryGetValue(compatibilityPermissionName, out var compatible)
                    ? compatible
                    : null;
                return new EffectivePermissionEvaluation(permission, compatibilityPermission);
            })
            .ToArray();
        var permissionIds = GetEffectivePermissionIds(evaluations);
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

        return ResolveMatchingEffectiveIds(evaluations, matchMode, grantsByPermission, denialsByPermission);
    }

    private IQueryable<FoundationUser> ApplyCompanyFilter(
        IQueryable<FoundationUser> query,
        IReadOnlyCollection<Guid> companyIds) =>
        query.Where(user => db.UserCompanies.AsNoTracking().Any(company =>
            company.UserId == user.Id && companyIds.Contains(company.CompanyId)));

    private IQueryable<FoundationUser> ApplyCompanyBranchFilter(
        IQueryable<FoundationUser> query,
        IReadOnlyCollection<Guid> requestedCompanyIds,
        IReadOnlyDictionary<Guid, IReadOnlyCollection<Guid>> companyBranchFilterIds)
    {
        var companyIds = requestedCompanyIds
            .SelectMany(companyId => companyBranchFilterIds.GetValueOrDefault(companyId) ?? [])
            .Distinct()
            .ToArray();

        return companyIds.Length == 0
            ? query.Where(_ => false)
            : ApplyCompanyFilter(query, companyIds);
    }

    private static IQueryable<FoundationUser> ApplyDefaultCompanyFilter(
        IQueryable<FoundationUser> query,
        IReadOnlyCollection<Guid> companyIds) =>
        query.Where(user => user.DefaultCompanyId != null && companyIds.Contains(user.DefaultCompanyId.Value));

    private async Task<IReadOnlyDictionary<Guid, IReadOnlyCollection<Guid>>> ResolveCompanyBranchFilterIdsAsync(
        IReadOnlyList<TableFilterCondition> filters,
        CancellationToken cancellationToken)
    {
        var requestedCompanyIds = filters
            .Where(filter => string.Equals(NormalizeField(filter.Field), "companyBranchId", StringComparison.Ordinal))
            .SelectMany(GetFilterValues)
            .Select(ParseGuid)
            .Distinct()
            .ToArray();
        if (requestedCompanyIds.Length == 0)
        {
            return new Dictionary<Guid, IReadOnlyCollection<Guid>>();
        }

        var companies = await db.Companies.AsNoTracking()
            .Select(company => new CompanyBranchSource(
                company.Id,
                company.ParentCompanyId,
                company.Kind))
            .ToListAsync(cancellationToken);
        var childrenByParentId = companies
            .Where(company => company.ParentCompanyId is not null)
            .GroupBy(company => company.ParentCompanyId!.Value)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var companyById = companies.ToDictionary(company => company.Id);

        return requestedCompanyIds.ToDictionary(
            companyId => companyId,
            companyId => (IReadOnlyCollection<Guid>)ResolveCompanyBranchAssignableIds(
                companyId,
                companyById,
                childrenByParentId));
    }

    private static IReadOnlyCollection<Guid> ResolveCompanyBranchAssignableIds(
        Guid companyId,
        IReadOnlyDictionary<Guid, CompanyBranchSource> companyById,
        IReadOnlyDictionary<Guid, CompanyBranchSource[]> childrenByParentId)
    {
        if (!companyById.TryGetValue(companyId, out var root))
        {
            return [];
        }

        var result = new List<Guid>();
        var stack = new Stack<CompanyBranchSource>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current.Kind == FoundationCompanyNodeKind.Company)
            {
                result.Add(current.Id);
            }

            if (!childrenByParentId.TryGetValue(current.Id, out var children))
            {
                continue;
            }

            foreach (var child in children)
            {
                stack.Push(child);
            }
        }

        return result;
    }

    private static IQueryable<FoundationUser> ApplyBooleanFilter(
        IQueryable<FoundationUser> query,
        System.Linq.Expressions.Expression<Func<FoundationUser, bool>> selector,
        IReadOnlyCollection<string> values)
    {
        var requested = values.Select(ParseBoolean).Distinct().ToArray();
        return requested.Length == 1
            ? requested[0]
                ? query.Where(selector)
                : query.Where(Negate(selector))
            : query;
    }

    private static IQueryable<FoundationUser> ApplyLockedFilter(
        IQueryable<FoundationUser> query,
        IReadOnlyCollection<string> values,
        DateTimeOffset now)
    {
        var requested = values.Select(ParseBoolean).Distinct().ToArray();
        return requested.Length == 1
            ? requested[0]
                ? query.Where(user => user.LockoutEnd != null && user.LockoutEnd > now)
                : query.Where(user => user.LockoutEnd == null || user.LockoutEnd <= now)
            : query;
    }

    private static System.Linq.Expressions.Expression<Func<FoundationUser, bool>> Negate(
        System.Linq.Expressions.Expression<Func<FoundationUser, bool>> expression)
    {
        var not = System.Linq.Expressions.Expression.Not(expression.Body);
        return System.Linq.Expressions.Expression.Lambda<Func<FoundationUser, bool>>(not, expression.Parameters);
    }

    private IQueryable<UserTablePageRow> ProjectUsers(
        IQueryable<FoundationUser> query,
        DateTimeOffset now) =>
        query.Select(user => new UserTablePageRow
        {
            UserId = user.Id,
            UserName = user.UserName ?? string.Empty,
            Email = user.Email ?? string.Empty,
            DisplayName = user.DisplayName,
            FirstName = user.FirstName,
            LastName = user.LastName,
            IsActive = user.IsActive,
            IsDeleted = user.IsDeleted,
            EmailConfirmed = user.EmailConfirmed,
            TwoFactorEnabled = user.TwoFactorEnabled,
            TwoFactorRequired = user.TwoFactorRequired,
            IsLocked = user.LockoutEnd != null && user.LockoutEnd > now,
            LockoutEnd = user.LockoutEnd,
            AccessFailedCount = user.AccessFailedCount,
            DefaultCompanyId = user.DefaultCompanyId,
            DefaultCompanyName = db.Companies.AsNoTracking()
                .Where(company => company.Id == user.DefaultCompanyId)
                .Select(company => company.DisplayName ?? company.Name)
                .FirstOrDefault(),
            CreatedAtUtc = user.CreatedAtUtc,
            UpdatedAtUtc = user.UpdatedAtUtc,
            InvitationSentAtUtc = user.InvitationSentAtUtc,
            InvitationAcceptedAtUtc = user.InvitationAcceptedAtUtc,
            ActivationExpiresAtUtc = user.ActivationExpiresAtUtc,
            ActivationRevokedAtUtc = user.ActivationRevokedAtUtc,
            HasPassword = user.PasswordHash != null && user.PasswordHash != string.Empty,
            ConcurrencyStamp = user.ConcurrencyStamp,
            LifecycleSortRank = user.IsDeleted
                ? 5
                : user.LockoutEnd != null && user.LockoutEnd > now
                    ? 4
                    : !user.IsActive &&
                      !user.EmailConfirmed &&
                      user.InvitationAcceptedAtUtc == null &&
                      user.ActivationRevokedAtUtc == null &&
                      (user.PasswordHash == null || user.PasswordHash == string.Empty) &&
                      (user.InvitationSentAtUtc != null || user.ActivationExpiresAtUtc != null)
                        ? 1
                        : user.IsActive
                            ? 2
                            : 3
        });

    private static IQueryable<UserTablePageRow> ApplySort(
        IQueryable<UserTablePageRow> query,
        IReadOnlyList<TableSortCondition> requestedSort)
    {
        var sort = requestedSort.Count == 0
            ? [new TableSortCondition { Field = "userName" }]
            : requestedSort;
        IOrderedQueryable<UserTablePageRow>? ordered = null;
        foreach (var sortCondition in sort)
        {
            ordered = ApplySortCondition(ordered, query, sortCondition);
        }

        if (!sort.Any(item => string.Equals(item.Field, "userName", StringComparison.OrdinalIgnoreCase)))
        {
            ordered = ApplySortCondition(ordered, query, new TableSortCondition { Field = "userName" });
        }

        if (!sort.Any(item => string.Equals(item.Field, "userId", StringComparison.OrdinalIgnoreCase)))
        {
            ordered = ApplySortCondition(ordered, query, new TableSortCondition { Field = "userId" });
        }

        return ordered ?? query.OrderBy(row => row.UserName).ThenBy(row => row.UserId);
    }

    private static IOrderedQueryable<UserTablePageRow> ApplySortCondition(
        IOrderedQueryable<UserTablePageRow>? ordered,
        IQueryable<UserTablePageRow> query,
        TableSortCondition sort)
    {
        var thenBy = ordered is not null;
        var desc = sort.Direction == TableSortDirection.Desc;
        return NormalizeField(sort.Field) switch
        {
            "userId" => ApplyOrder(ordered, query, row => row.UserId, desc, thenBy),
            "userName" => ApplyOrder(ordered, query, row => row.UserName, desc, thenBy),
            "email" => ApplyOrder(ordered, query, row => row.Email, desc, thenBy),
            "displayName" => ApplyOrder(ordered, query, row => row.DisplayName ?? row.UserName, desc, thenBy),
            "firstName" => ApplyOrder(ordered, query, row => row.FirstName ?? string.Empty, desc, thenBy),
            "lastName" => ApplyOrder(ordered, query, row => row.LastName ?? string.Empty, desc, thenBy),
            "lifecycleStatus" or "status" => ApplyOrder(ordered, query, row => row.LifecycleSortRank, desc, thenBy),
            "isActive" => ApplyOrder(ordered, query, row => row.IsActive, desc, thenBy),
            "isDeleted" => ApplyOrder(ordered, query, row => row.IsDeleted, desc, thenBy),
            "emailConfirmed" => ApplyOrder(ordered, query, row => row.EmailConfirmed, desc, thenBy),
            "twoFactorEnabled" => ApplyOrder(ordered, query, row => row.TwoFactorEnabled, desc, thenBy),
            "twoFactorRequired" => ApplyOrder(ordered, query, row => row.TwoFactorRequired, desc, thenBy),
            "isLocked" or "locked" => ApplyOrder(ordered, query, row => row.IsLocked, desc, thenBy),
            "defaultCompanyName" => ApplyOrder(ordered, query, row => row.DefaultCompanyName ?? string.Empty, desc, thenBy),
            "createdAtUtc" => ApplyOrder(ordered, query, row => row.CreatedAtUtc, desc, thenBy),
            "updatedAtUtc" => ApplyOrder(ordered, query, row => row.UpdatedAtUtc ?? DateTime.MinValue, desc, thenBy),
            _ => query.OrderBy(row => row.UserName)
        };
    }

    private static IOrderedQueryable<UserTablePageRow> ApplyOrder<TKey>(
        IOrderedQueryable<UserTablePageRow>? ordered,
        IQueryable<UserTablePageRow> query,
        System.Linq.Expressions.Expression<Func<UserTablePageRow, TKey>> keySelector,
        bool descending,
        bool thenBy) =>
        thenBy
            ? descending
                ? ordered!.ThenByDescending(keySelector)
                : ordered!.ThenBy(keySelector)
            : descending
                ? query.OrderByDescending(keySelector)
                : query.OrderBy(keySelector);

    private async Task<IReadOnlyDictionary<Guid, string[]>> LoadRoleNamesByUserAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, string[]>();
        }

        var roleRows = await db.UserRoles.AsNoTracking()
            .Join(
                db.Roles.AsNoTracking(),
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => new { userRole.UserId, role.Name })
            .Where(item => userIds.Contains(item.UserId) && item.Name != null)
            .ToListAsync(cancellationToken);

        return roleRows
            .GroupBy(item => item.UserId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(item => item.Name!)
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .ToArray());
    }

    private async Task<IReadOnlyDictionary<Guid, List<UserCompanyTableRow>>> LoadCompaniesByUserAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, List<UserCompanyTableRow>>();
        }

        var companyRows = await db.UserCompanies.AsNoTracking()
            .Join(
                db.Companies.AsNoTracking(),
                userCompany => userCompany.CompanyId,
                company => company.Id,
                (userCompany, company) => new UserCompanyTableRow
                {
                    UserId = userCompany.UserId,
                    CompanyId = company.Id,
                    IsDefault = userCompany.IsDefault,
                    CompanyName = company.DisplayName ?? company.Name
                })
            .Where(item => userIds.Contains(item.UserId))
            .ToListAsync(cancellationToken);

        return companyRows
            .GroupBy(item => item.UserId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(item => item.IsDefault)
                    .ThenBy(item => item.CompanyName, StringComparer.OrdinalIgnoreCase)
                    .ToList());
    }

    private async Task<IReadOnlyDictionary<Guid, DateTime?>> LoadLastAdminActionByUserAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, DateTime?>();
        }

        var userIdText = userIds.Select(id => id.ToString()).ToArray();
        var lastAdminActions = await db.IdentityAuditEvents.AsNoTracking()
            .Where(item => item.TargetType == "User" && item.TargetId != null)
            .Where(item => userIdText.Contains(item.TargetId!))
            .GroupBy(item => item.TargetId!)
            .Select(group => new { TargetId = group.Key, LastActionAtUtc = group.Max(item => item.OccurredAtUtc) })
            .ToListAsync(cancellationToken);

        return lastAdminActions
            .ToDictionary(
                item => Guid.Parse(item.TargetId),
                item => (DateTime?)item.LastActionAtUtc,
                EqualityComparer<Guid>.Default);
    }

    private async Task<IReadOnlyList<TableFacetResultDto>> BuildFacetsAsync(
        IQueryable<FoundationUser> searchedUsers,
        IReadOnlyList<TableFilterCondition> filters,
        IReadOnlyList<TableFacetDefinitionDto> requestedFacets,
        DateTimeOffset now,
        IReadOnlyDictionary<Guid, IReadOnlyCollection<Guid>> companyBranchFilterIds,
        IReadOnlyDictionary<TableFilterCondition, IReadOnlyCollection<Guid>> permissionFilterUserIdsByFilter,
        CancellationToken cancellationToken)
    {
        if (requestedFacets.Count == 0)
        {
            return [];
        }

        var results = new List<TableFacetResultDto>(requestedFacets.Count);
        foreach (var facet in requestedFacets)
        {
            var facetUsers = ApplyFilters(
                searchedUsers,
                filters.Where(filter => !IsEquivalentFacetField(facet.Field, filter.Field)).ToList(),
                now,
                companyBranchFilterIds,
                permissionFilterUserIdsByFilter);
            results.Add(NormalizeField(facet.Field) switch
            {
                "lifecycleStatus" => await BuildLifecycleFacetAsync(facet, facetUsers, filters, now, cancellationToken),
                "role" => await BuildRoleFacetAsync(facet, facetUsers, filters, cancellationToken),
                "companyId" => await BuildCompanyFacetAsync(facet, facetUsers, filters, cancellationToken),
                "emailConfirmed" => await BuildBooleanFacetAsync(facet, facetUsers, filters, user => user.EmailConfirmed, cancellationToken),
                "twoFactorEnabled" => await BuildBooleanFacetAsync(facet, facetUsers, filters, user => user.TwoFactorEnabled, cancellationToken),
                "twoFactorRequired" => await BuildBooleanFacetAsync(facet, facetUsers, filters, user => user.TwoFactorRequired, cancellationToken),
                "isLocked" => await BuildLockedFacetAsync(facet, facetUsers, filters, now, cancellationToken),
                _ => new TableFacetResultDto(facet.Field, facet.Title, [])
            });
        }

        return results;
    }

    private async Task<TableFacetResultDto> BuildLifecycleFacetAsync(
        TableFacetDefinitionDto facet,
        IQueryable<FoundationUser> facetUsers,
        IReadOnlyList<TableFilterCondition> filters,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var values = new List<TableFacetValueCountDto>();
        foreach (var status in Enum.GetValues<FoundationUserLifecycleStatus>()
                     .Where(status => status != FoundationUserLifecycleStatus.Archived))
        {
            var count = await ApplyLifecycleFilter(facetUsers, [status], now).CountAsync(cancellationToken);
            values.Add(new TableFacetValueCountDto(
                status.ToString(),
                status.ToString(),
                count,
                IsSelected(facet.Field, status.ToString(), filters)));
        }

        return new TableFacetResultDto(facet.Field, facet.Title, SortFacetValues(values));
    }

    private async Task<TableFacetResultDto> BuildRoleFacetAsync(
        TableFacetDefinitionDto facet,
        IQueryable<FoundationUser> facetUsers,
        IReadOnlyList<TableFilterCondition> filters,
        CancellationToken cancellationToken)
    {
        var scopedUserIds = facetUsers.Select(user => user.Id);
        var counts = await db.UserRoles.AsNoTracking()
            .Where(userRole => scopedUserIds.Contains(userRole.UserId))
            .Join(
                db.Roles.AsNoTracking(),
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => new { userRole.UserId, role.Name })
            .Where(item => item.Name != null)
            .GroupBy(item => item.Name!)
            .Select(group => new
            {
                Value = group.Key,
                Count = group.Select(item => item.UserId).Distinct().Count()
            })
            .ToListAsync(cancellationToken);

        return new TableFacetResultDto(
            facet.Field,
            facet.Title,
            counts
                .Select(item => new TableFacetValueCountDto(
                    item.Value,
                    item.Value,
                    item.Count,
                    IsSelected(facet.Field, item.Value, filters)))
                .OrderByDescending(item => item.Count)
                .ThenBy(item => item.Label, StringComparer.OrdinalIgnoreCase)
                .ToList());
    }

    private async Task<TableFacetResultDto> BuildCompanyFacetAsync(
        TableFacetDefinitionDto facet,
        IQueryable<FoundationUser> facetUsers,
        IReadOnlyList<TableFilterCondition> filters,
        CancellationToken cancellationToken)
    {
        var scopedUserIds = facetUsers.Select(user => user.Id);
        var counts = await db.UserCompanies.AsNoTracking()
            .Where(userCompany => scopedUserIds.Contains(userCompany.UserId))
            .Join(
                db.Companies.AsNoTracking(),
                userCompany => userCompany.CompanyId,
                company => company.Id,
                (userCompany, company) => new
                {
                    userCompany.UserId,
                    CompanyId = company.Id,
                    CompanyName = company.DisplayName ?? company.Name
                })
            .GroupBy(item => new { item.CompanyId, item.CompanyName })
            .Select(group => new
            {
                group.Key.CompanyId,
                group.Key.CompanyName,
                Count = group.Select(item => item.UserId).Distinct().Count()
            })
            .ToListAsync(cancellationToken);

        return new TableFacetResultDto(
            facet.Field,
            facet.Title,
            counts
                .Select(item => new TableFacetValueCountDto(
                    item.CompanyId.ToString(),
                    item.CompanyName,
                    item.Count,
                    IsSelected(facet.Field, item.CompanyId.ToString(), filters)))
                .OrderByDescending(item => item.Count)
                .ThenBy(item => item.Label, StringComparer.OrdinalIgnoreCase)
                .ToList());
    }

    private static async Task<TableFacetResultDto> BuildBooleanFacetAsync(
        TableFacetDefinitionDto facet,
        IQueryable<FoundationUser> facetUsers,
        IReadOnlyList<TableFilterCondition> filters,
        System.Linq.Expressions.Expression<Func<FoundationUser, bool>> selector,
        CancellationToken cancellationToken)
    {
        var trueCount = await facetUsers.CountAsync(selector, cancellationToken);
        var falseCount = await facetUsers.CountAsync(Negate(selector), cancellationToken);
        return new TableFacetResultDto(
            facet.Field,
            facet.Title,
            SortFacetValues(
            [
                new("True", "True", trueCount, IsSelected(facet.Field, "true", filters)),
                new("False", "False", falseCount, IsSelected(facet.Field, "false", filters))
            ]));
    }

    private static async Task<TableFacetResultDto> BuildLockedFacetAsync(
        TableFacetDefinitionDto facet,
        IQueryable<FoundationUser> facetUsers,
        IReadOnlyList<TableFilterCondition> filters,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var lockedCount = await facetUsers.CountAsync(
            user => user.LockoutEnd != null && user.LockoutEnd > now,
            cancellationToken);
        var unlockedCount = await facetUsers.CountAsync(
            user => user.LockoutEnd == null || user.LockoutEnd <= now,
            cancellationToken);
        return new TableFacetResultDto(
            facet.Field,
            facet.Title,
            SortFacetValues(
            [
                new("True", "True", lockedCount, IsSelected(facet.Field, "true", filters)),
                new("False", "False", unlockedCount, IsSelected(facet.Field, "false", filters))
            ]));
    }

    private static IReadOnlyList<TableFacetValueCountDto> SortFacetValues(IReadOnlyList<TableFacetValueCountDto> values) =>
        values
            .OrderByDescending(value => value.Count)
            .ThenBy(value => value.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static bool IsSelected(
        string facetField,
        string value,
        IReadOnlyList<TableFilterCondition> filters) =>
        filters
            .Where(filter => IsEquivalentFacetField(facetField, filter.Field))
            .SelectMany(GetFilterValues)
            .Any(selected => string.Equals(selected, value, StringComparison.OrdinalIgnoreCase));

    private static bool IsEquivalentFacetField(string facetField, string filterField)
    {
        var normalizedFacet = NormalizeField(facetField);
        var normalizedFilter = NormalizeField(filterField);
        return normalizedFacet == normalizedFilter ||
               normalizedFacet == "lifecycleStatus" && normalizedFilter == "status" ||
               normalizedFacet == "isLocked" && normalizedFilter == "locked";
    }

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

    private static FoundationUserLifecycleStatus ComputeLifecycleStatus(
        UserTablePageRow user,
        DateTimeOffset now)
    {
        if (user.IsDeleted)
        {
            return FoundationUserLifecycleStatus.Deleted;
        }

        if (user.IsLocked)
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

    private static bool IsPendingInvitation(FoundationUser user) =>
        !user.IsDeleted &&
        !user.IsActive &&
        !user.EmailConfirmed &&
        user.InvitationAcceptedAtUtc is null &&
        user.ActivationRevokedAtUtc is null &&
        string.IsNullOrEmpty(user.PasswordHash) &&
        (user.InvitationSentAtUtc is not null || user.ActivationExpiresAtUtc is not null);

    private static bool IsPendingInvitation(UserTablePageRow user) =>
        !user.IsDeleted &&
        !user.IsActive &&
        !user.EmailConfirmed &&
        user.InvitationAcceptedAtUtc is null &&
        user.ActivationRevokedAtUtc is null &&
        !user.HasPassword &&
        (user.InvitationSentAtUtc is not null || user.ActivationExpiresAtUtc is not null);

    private static void ValidateRequest(
        TableDefinitionDto definition,
        TableQueryRequest request,
        FoundationTableQueryOptions options)
    {
        var columnsByField = definition.Columns.ToDictionary(
            column => column.Field,
            StringComparer.OrdinalIgnoreCase);
        foreach (var filter in request.Filters ?? [])
        {
            if (!columnsByField.TryGetValue(filter.Field, out var column) || !column.Filterable)
            {
                throw new InvalidOperationException($"Field '{filter.Field}' is not filterable for table '{definition.TableKey}'.");
            }

            if (column.FilterOperators is { Count: > 0 } && !column.FilterOperators.Contains(filter.Operator))
            {
                throw new InvalidOperationException($"Filter operator '{filter.Operator}' is not allowed for field '{filter.Field}' on table '{definition.TableKey}'.");
            }

            ValidateFilterValues(definition, column, filter, options);
        }

        foreach (var sort in request.Sort ?? [])
        {
            if (!columnsByField.TryGetValue(sort.Field, out var column) || !column.Sortable)
            {
                throw new InvalidOperationException($"Field '{sort.Field}' is not sortable for table '{definition.TableKey}'.");
            }
        }

        _ = ResolveRequestedFacets(definition, request.Facets ?? []);
    }

    private static void ValidateFilterValues(
        TableDefinitionDto definition,
        TableColumnDefinitionDto column,
        TableFilterCondition filter,
        FoundationTableQueryOptions options)
    {
        var values = GetFilterValues(filter);
        if (values.Count == 0)
        {
            throw new InvalidOperationException($"Filter field '{filter.Field}' on table '{definition.TableKey}' requires at least one value.");
        }

        var maxValues = column.MaxFilterValues ?? options.MaxFilterValues;
        if (values.Count > maxValues)
        {
            throw new InvalidOperationException($"Filter field '{filter.Field}' on table '{definition.TableKey}' has {values.Count} values, which exceeds the maximum of {maxValues}.");
        }

        foreach (var value in values)
        {
            if (value.Length > options.MaxFilterValueLength)
            {
                throw new InvalidOperationException($"Filter field '{filter.Field}' on table '{definition.TableKey}' has a value longer than the maximum of {options.MaxFilterValueLength} characters.");
            }

            switch (NormalizeField(filter.Field))
            {
                case "lifecycleStatus":
                case "status":
                    _ = ParseLifecycleStatus(value);
                    break;
                case "isActive":
                case "isDeleted":
                case "emailConfirmed":
                case "twoFactorEnabled":
                case "twoFactorRequired":
                case "isLocked":
                case "locked":
                    _ = ParseBoolean(value);
                    break;
                case "companyId":
                case "companyBranchId":
                case "defaultCompanyId":
                    _ = ParseGuid(value);
                    break;
            }
        }
    }

    private static IReadOnlyList<TableFacetDefinitionDto> ResolveRequestedFacets(
        TableDefinitionDto definition,
        IReadOnlyList<TableFacetRequest> requestedFacets)
    {
        if (definition.Facets is null || definition.Facets.Count == 0)
        {
            if (requestedFacets.Count > 0)
            {
                throw new InvalidOperationException($"Table '{definition.TableKey}' does not expose facetable fields.");
            }

            return [];
        }

        if (requestedFacets.Count == 0)
        {
            return definition.Facets;
        }

        var facetsByField = definition.Facets.ToDictionary(
            facet => facet.Field,
            StringComparer.OrdinalIgnoreCase);
        var resolved = new List<TableFacetDefinitionDto>(requestedFacets.Count);
        foreach (var request in requestedFacets)
        {
            if (!facetsByField.TryGetValue(request.Field, out var facet))
            {
                throw new InvalidOperationException($"Field '{request.Field}' is not facetable for table '{definition.TableKey}'.");
            }

            if (!resolved.Any(item => string.Equals(item.Field, facet.Field, StringComparison.OrdinalIgnoreCase)))
            {
                resolved.Add(facet);
            }
        }

        return resolved;
    }

    private static IReadOnlyList<string> GetFilterValues(TableFilterCondition filter) =>
        filter.Operator switch
        {
            TableFilterOperator.Equals => string.IsNullOrWhiteSpace(filter.Value) ? [] : [filter.Value.Trim()],
            TableFilterOperator.In => filter.Values
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .ToArray(),
            _ => []
        };

    private static IReadOnlyList<string> NormalizePermissionFilterNames(IReadOnlyList<string> permissionNames)
    {
        var normalizedNames = new List<string>(permissionNames.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var permissionName in permissionNames)
        {
            var normalized = permissionName.Trim();
            if (string.IsNullOrWhiteSpace(normalized) || !seen.Add(normalized))
            {
                continue;
            }

            normalizedNames.Add(normalized);
        }

        return normalizedNames;
    }

    private static Guid[] GetEffectivePermissionIds(IReadOnlyList<EffectivePermissionEvaluation> evaluations) =>
        evaluations
            .SelectMany(evaluation => evaluation.CompatibilityPermission is null
                ? new[] { evaluation.RequestedPermission.Id }
                : new[] { evaluation.RequestedPermission.Id, evaluation.CompatibilityPermission.Id })
            .Distinct()
            .ToArray();

    private static Dictionary<Guid, HashSet<Guid>> CreatePermissionUserSetMap(IEnumerable<Guid> permissionIds) =>
        permissionIds.ToDictionary(permissionId => permissionId, _ => new HashSet<Guid>());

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

    private static FoundationUserLifecycleStatus ParseLifecycleStatus(string value)
    {
        var normalized = value.Trim();
        if (string.Equals(normalized, "Pending", StringComparison.OrdinalIgnoreCase))
        {
            normalized = nameof(FoundationUserLifecycleStatus.Invited);
        }

        if (Enum.TryParse<FoundationUserLifecycleStatus>(normalized, ignoreCase: true, out var status))
        {
            return status;
        }

        throw new InvalidOperationException($"Lifecycle status '{value}' is not valid.");
    }

    private static bool ParseBoolean(string value)
    {
        if (bool.TryParse(value.Trim(), out var parsed))
        {
            return parsed;
        }

        throw new InvalidOperationException($"Boolean filter value '{value}' is not valid.");
    }

    private static Guid ParseGuid(string value)
    {
        if (Guid.TryParse(value.Trim(), out var parsed))
        {
            return parsed;
        }

        throw new InvalidOperationException("GUID filter value is not valid.");
    }

    private static string? NormalizeSearch(string? search) =>
        string.IsNullOrWhiteSpace(search) ? null : search.Trim();

    private static string NormalizeField(string field) =>
        field.Trim();

    private sealed class UserTablePageRow
    {
        public Guid UserId { get; init; }

        public string UserName { get; init; } = string.Empty;

        public string Email { get; init; } = string.Empty;

        public string? DisplayName { get; init; }

        public string? FirstName { get; init; }

        public string? LastName { get; init; }

        public bool IsActive { get; init; }

        public bool IsDeleted { get; init; }

        public bool EmailConfirmed { get; init; }

        public bool TwoFactorEnabled { get; init; }

        public bool TwoFactorRequired { get; init; }

        public bool IsLocked { get; init; }

        public DateTimeOffset? LockoutEnd { get; init; }

        public int AccessFailedCount { get; init; }

        public Guid? DefaultCompanyId { get; init; }

        public string? DefaultCompanyName { get; init; }

        public DateTime CreatedAtUtc { get; init; }

        public DateTime? UpdatedAtUtc { get; init; }

        public DateTime? InvitationSentAtUtc { get; init; }

        public DateTime? InvitationAcceptedAtUtc { get; init; }

        public DateTime? ActivationExpiresAtUtc { get; init; }

        public DateTime? ActivationRevokedAtUtc { get; init; }

        public bool HasPassword { get; init; }

        public string? ConcurrencyStamp { get; init; }

        public int LifecycleSortRank { get; init; }
    }

    private sealed class UserCompanyTableRow
    {
        public Guid UserId { get; init; }

        public Guid CompanyId { get; init; }

        public bool IsDefault { get; init; }

        public string CompanyName { get; init; } = string.Empty;
    }

    private sealed record EffectivePermissionEvaluation(
        FoundationPermission RequestedPermission,
        FoundationPermission? CompatibilityPermission);

    private sealed record EffectivePermissionUserOverrideSource(
        Guid UserId,
        Guid PermissionId,
        FoundationPermissionState State);

    private sealed record EffectivePermissionUserGrantSource(
        Guid UserId,
        Guid PermissionId);

    private sealed record CompanyBranchSource(
        Guid Id,
        Guid? ParentCompanyId,
        FoundationCompanyNodeKind Kind);
}

public sealed class FoundationIdentityRolesTableQueryProvider(
    FoundationDbContext db,
    IOptions<FoundationTableQueryOptions> options) : ITableQueryProvider
{
    public const string Key = "foundation.identity.roles";
    private static readonly TableFilterOperator[] EqualsOrInOperators =
    [
        TableFilterOperator.Equals,
        TableFilterOperator.In
    ];

    public string TableKey => Key;

    public Task<TableDefinitionDto> GetDefinitionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(GetDefinition(options.Value));

    public async Task<TableQueryResultDto> QueryAsync(
        TableQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        var materializedLimit = request.CompleteResult
            ? options.Value.MaxExportRows
            : FoundationIdentityTableQueryGuardrails.SmallIdentityMaxMaterializedRows;
        var roles = await db.Roles.AsNoTracking()
            .Take(checked(materializedLimit + 1))
            .ToListAsync(cancellationToken);
        if (roles.Count > materializedLimit)
        {
            throw new InvalidOperationException(
                $"Table '{Key}' materialized more than {materializedLimit} rows, which exceeds its post-query guardrail.");
        }

        var roleIds = roles.Select(role => role.Id).ToArray();
        var userCounts = await db.UserRoles.AsNoTracking()
            .Where(userRole => roleIds.Contains(userRole.RoleId))
            .Join(
                db.Users.AsNoTracking().Where(user => !user.IsDeleted),
                userRole => userRole.UserId,
                user => user.Id,
                (userRole, user) => new { userRole.RoleId, userRole.UserId })
            .GroupBy(item => item.RoleId)
            .Select(group => new
            {
                RoleId = group.Key,
                Count = group.Select(item => item.UserId).Distinct().Count()
            })
            .ToListAsync(cancellationToken);
        var usersByRole = userCounts.ToDictionary(item => item.RoleId, item => item.Count);

        var permissionCounts = await db.RolePermissions.AsNoTracking()
            .Where(rolePermission => roleIds.Contains(rolePermission.RoleId))
            .Join(
                db.Permissions.AsNoTracking(),
                rolePermission => rolePermission.PermissionId,
                permission => permission.Id,
                (rolePermission, permission) => new { rolePermission.RoleId, rolePermission.PermissionId })
            .GroupBy(item => item.RoleId)
            .Select(group => new { RoleId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var permissionsByRole = permissionCounts.ToDictionary(item => item.RoleId, item => item.Count);

        var rows = roles.Select(role => new Dictionary<string, object?>
        {
            ["roleId"] = role.Id,
            ["name"] = role.Name ?? string.Empty,
            ["description"] = role.Description,
            ["lifecycleStatus"] = role.IsDeleted ? "Deleted" : role.IsActive ? "Active" : "Inactive",
            ["roleType"] = role.IsSystemRole ? "System" : "Custom",
            ["userCount"] = usersByRole.GetValueOrDefault(role.Id),
            ["permissionCount"] = permissionsByRole.GetValueOrDefault(role.Id),
            ["createdAtUtc"] = role.CreatedAtUtc
        }).ToList();

        return TableQueryProcessor.Apply(GetDefinition(options.Value), rows, request, options.Value);
    }

    private static TableDefinitionDto GetDefinition(FoundationTableQueryOptions tableOptions) =>
        new(
            Key,
            "Foundation Identity Roles",
            [
                new("roleId", "Role Id", TableFieldDataType.Guid, Filterable: false, Sortable: false, IsKey: true),
                new("name", "Name", TableFieldDataType.String, Filterable: false, Sortable: true),
                new("description", "Description", TableFieldDataType.String, Filterable: false, Sortable: true),
                new("lifecycleStatus", "Status", TableFieldDataType.String, Filterable: true, Sortable: false,
                    FilterOperators: EqualsOrInOperators, MaxFilterValues: 3),
                new("roleType", "Type", TableFieldDataType.String, Filterable: true, Sortable: false,
                    FilterOperators: EqualsOrInOperators, MaxFilterValues: 2),
                new("userCount", "Users", TableFieldDataType.Integer, Filterable: false, Sortable: true, IsCalculated: true),
                new("permissionCount", "Permissions", TableFieldDataType.Integer, Filterable: false, Sortable: true, IsCalculated: true),
                new("createdAtUtc", "Created", TableFieldDataType.DateTime, Filterable: false, Sortable: true, Format: "u")
            ],
            CanExport: true,
            KeyFields: ["roleId"],
            Facets:
            [
                new("lifecycleStatus", "Status", TableFieldDataType.String, Multiple: true,
                [
                    new("Active", "Active"),
                    new("Inactive", "Inactive"),
                    new("Deleted", "Deleted")
                ]),
                new("roleType", "Type", TableFieldDataType.String, Multiple: true,
                [
                    new("System", "System"),
                    new("Custom", "Custom")
                ])
            ],
            RequiredPermissionName: FoundationPermissionNames.RolesView,
            Processing: FoundationIdentityTableQueryGuardrails.SmallIdentityProcessing,
            SearchEnabled: true,
            SearchFields: ["name", "description"],
            StableSort: [new() { Field = "roleId" }],
            Paging: new(tableOptions.DefaultTake, tableOptions.MaxTake));
}

public sealed class FoundationIdentityCompaniesTableQueryProvider(
    FoundationDbContext db,
    IOptions<FoundationTableQueryOptions> options,
    IFoundationCompanyMetadataDefinitionRegistry metadataDefinitions) : ITableQueryProvider
{
    public const string Key = "foundation.identity.companies";

    public string TableKey => Key;

    public Task<TableDefinitionDto> GetDefinitionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(GetDefinition(options.Value));

    public async Task<TableQueryResultDto> QueryAsync(
        TableQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        var materializedLimit = request.CompleteResult
            ? options.Value.MaxExportRows
            : FoundationIdentityTableQueryGuardrails.SmallIdentityMaxMaterializedRows;
        var companies = await db.Companies.AsNoTracking()
            .Take(checked(materializedLimit + 1))
            .ToListAsync(cancellationToken);
        if (companies.Count > materializedLimit)
        {
            throw new InvalidOperationException(
                $"Table '{Key}' materialized more than {materializedLimit} rows, which exceeds its post-query guardrail.");
        }
        var companyIds = companies.Select(company => company.Id).ToArray();
        var counts = await db.UserCompanies.AsNoTracking()
            .Where(item => companyIds.Contains(item.CompanyId))
            .GroupBy(item => item.CompanyId)
            .Select(group => new { CompanyId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var countByCompany = counts.ToDictionary(item => item.CompanyId, item => item.Count);
        var exportableMetadata = GetExportableMetadataDefinitions();
        var eligibleCompanyIds = companies
            .Where(company => company.Kind != FoundationCompanyNodeKind.Group)
            .Select(company => company.Id).ToArray();
        var appIds = exportableMetadata.Select(definition => definition.AppId)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var metadataKeys = exportableMetadata.Select(definition => definition.Key)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var storedMetadata = eligibleCompanyIds.Length == 0 || appIds.Length == 0
            ? []
            : await db.CompanyMetadataValues.AsNoTracking()
                .Where(value => eligibleCompanyIds.Contains(value.CompanyId) &&
                                appIds.Contains(value.AppId) && metadataKeys.Contains(value.Key))
                .ToListAsync(cancellationToken);
        var metadataByCompanyAndKey = storedMetadata.ToDictionary(
            value => (value.CompanyId, value.AppId.ToUpperInvariant(), value.Key.ToUpperInvariant()));

        var rows = companies.Select(company =>
        {
            var row = new Dictionary<string, object?>
            {
                ["companyId"] = company.Id,
                ["name"] = company.Name,
                ["displayName"] = company.DisplayName,
                ["externalCode"] = company.ExternalCode,
                ["isActive"] = company.IsActive,
                ["isDeleted"] = company.IsDeleted,
                ["userCount"] = countByCompany.GetValueOrDefault(company.Id),
                ["createdAtUtc"] = company.CreatedAtUtc,
                ["updatedAtUtc"] = company.UpdatedAtUtc,
                ["concurrencyStamp"] = company.ConcurrencyStamp
            };
            foreach (var definition in exportableMetadata)
            {
                if (company.Kind == FoundationCompanyNodeKind.Group)
                {
                    row[MetadataField(definition)] = null;
                    row[MetadataSourceField(definition)] = "Not applicable to Group";
                    continue;
                }
                metadataByCompanyAndKey.TryGetValue(
                    (company.Id, definition.AppId.ToUpperInvariant(), definition.Key.ToUpperInvariant()),
                    out var stored);
                var valueJson = stored?.ValueJson ?? definition.DefaultValueJson;
                row[MetadataField(definition)] = FormatMetadataValue(valueJson);
                row[MetadataSourceField(definition)] = stored is not null
                    ? "Explicit company value"
                    : valueJson is not null ? "Definition default" : "Unavailable";
            }
            return row;
        }).ToList();

        return TableQueryProcessor.Apply(GetDefinition(options.Value), rows, request, options.Value);
    }

    private TableDefinitionDto GetDefinition(FoundationTableQueryOptions tableOptions) =>
        new(
            Key,
            "Foundation Identity Companies",
            GetColumns(),
            CanExport: true,
            KeyFields: ["companyId"],
            Facets:
            [
                new("isActive", "Active", TableFieldDataType.Boolean, Multiple: false),
                new("isDeleted", "Deleted", TableFieldDataType.Boolean, Multiple: false)
            ],
            RequiredPermissionName: FoundationPermissionNames.CompaniesView,
            Processing: FoundationIdentityTableQueryGuardrails.SmallIdentityProcessing,
            SearchEnabled: true,
            SearchFields: ["name", "displayName", "externalCode"],
            StableSort: [new() { Field = "companyId" }],
            Paging: new(tableOptions.DefaultTake, tableOptions.MaxTake));

    private IReadOnlyList<TableColumnDefinitionDto> GetColumns()
    {
        List<TableColumnDefinitionDto> columns =
        [
                new("companyId", "Company Id", TableFieldDataType.Guid, IsKey: true),
                new("name", "Name", TableFieldDataType.String),
                new("displayName", "Display Name", TableFieldDataType.String),
                new("externalCode", "External Code", TableFieldDataType.String),
                new("isActive", "Active", TableFieldDataType.Boolean),
                new("isDeleted", "Deleted", TableFieldDataType.Boolean),
                new("userCount", "Users", TableFieldDataType.Integer, IsCalculated: true),
                new("createdAtUtc", "Created", TableFieldDataType.DateTime, Format: "u"),
                new("updatedAtUtc", "Updated", TableFieldDataType.DateTime, Format: "u"),
                new("concurrencyStamp", "Concurrency Stamp", TableFieldDataType.String, VisibleByDefault: false, IncludeInExport: false)
        ];
        foreach (var definition in GetExportableMetadataDefinitions())
        {
            var title = $"{definition.AppId}: {definition.DisplayName}";
            columns.Add(new(MetadataField(definition), title, TableFieldDataType.String,
                Filterable: false, Sortable: false, VisibleByDefault: false,
                Group: "Metadata", IsCalculated: true));
            columns.Add(new(MetadataSourceField(definition), $"{title} source", TableFieldDataType.String,
                Filterable: false, Sortable: false, VisibleByDefault: false,
                Group: "Metadata", IsCalculated: true));
        }
        return columns;
    }

    private FoundationCompanyMetadataDefinition[] GetExportableMetadataDefinitions() =>
        metadataDefinitions.GetAllDefinitions()
            .Where(definition => definition.IsVisibleInAdmin && !definition.IsSensitive)
            .OrderBy(definition => definition.AppId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(definition => definition.SortOrder)
            .ThenBy(definition => definition.Key, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static string MetadataField(FoundationCompanyMetadataDefinition definition) =>
        $"metadata.{definition.AppId}.{definition.Key}";

    private static string MetadataSourceField(FoundationCompanyMetadataDefinition definition) =>
        $"{MetadataField(definition)}.source";

    private static string? FormatMetadataValue(string? valueJson)
    {
        if (valueJson is null) return null;
        using var document = JsonDocument.Parse(valueJson);
        return document.RootElement.ValueKind switch
        {
            JsonValueKind.String => document.RootElement.GetString(),
            JsonValueKind.Null => null,
            _ => document.RootElement.GetRawText()
        };
    }
}

public sealed class FoundationIdentityAuditEventsTableQueryProvider(
    FoundationDbContext db,
    IOptions<FoundationTableQueryOptions> options) : ITableQueryProvider
{
    public const string Key = "foundation.identity.audit-events";

    public string TableKey => Key;

    public Task<TableDefinitionDto> GetDefinitionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(GetDefinition(options.Value));

    public async Task<TableQueryResultDto> QueryAsync(
        TableQueryRequest request,
        CancellationToken cancellationToken = default)
    {
        var materializedLimit = request.CompleteResult
            ? options.Value.MaxExportRows
            : FoundationIdentityTableQueryGuardrails.AuditEventsMaxMaterializedRows;
        var events = await db.IdentityAuditEvents.AsNoTracking()
            .OrderByDescending(item => item.OccurredAtUtc)
            .ThenByDescending(item => item.CreatedAtUtc)
            .Take(checked(materializedLimit + 1))
            .ToListAsync(cancellationToken);

        var rows = events.Select(item => new Dictionary<string, object?>
        {
            ["auditEventId"] = item.Id,
            ["occurredAtUtc"] = item.OccurredAtUtc,
            ["eventType"] = item.EventType,
            ["outcome"] = item.Outcome,
            ["actorUserId"] = item.ActorUserId,
            ["actorUserName"] = item.ActorUserName,
            ["actorCompanyId"] = item.ActorCompanyId,
            ["targetType"] = item.TargetType,
            ["targetId"] = item.TargetId,
            ["targetDisplayName"] = item.TargetDisplayName,
            ["reasonCode"] = item.ReasonCode,
            ["reasonText"] = item.ReasonText,
            ["correlationId"] = item.CorrelationId,
            ["traceId"] = item.TraceId,
            ["httpAuditLogId"] = item.HttpAuditLogId,
            ["metadataJson"] = item.MetadataJson,
            ["createdAtUtc"] = item.CreatedAtUtc
        }).ToList();

        return TableQueryProcessor.Apply(GetDefinition(options.Value), rows, request, options.Value);
    }

    private static TableDefinitionDto GetDefinition(FoundationTableQueryOptions tableOptions) =>
        new(
            Key,
            "Foundation Identity Audit Events",
            [
                new("auditEventId", "Audit Event Id", TableFieldDataType.Guid, IsKey: true),
                new("occurredAtUtc", "Occurred", TableFieldDataType.DateTime, Format: "u"),
                new("eventType", "Event Type", TableFieldDataType.String),
                new("outcome", "Outcome", TableFieldDataType.String),
                new("actorUserId", "Actor User Id", TableFieldDataType.Guid),
                new("actorUserName", "Actor", TableFieldDataType.String),
                new("actorCompanyId", "Actor Company Id", TableFieldDataType.Guid),
                new("targetType", "Target Type", TableFieldDataType.String),
                new("targetId", "Target Id", TableFieldDataType.String),
                new("targetDisplayName", "Target", TableFieldDataType.String),
                new("reasonCode", "Reason Code", TableFieldDataType.String),
                new("reasonText", "Reason", TableFieldDataType.String),
                new("correlationId", "Correlation Id", TableFieldDataType.String),
                new("traceId", "Trace Id", TableFieldDataType.String),
                new("httpAuditLogId", "HTTP Audit Log Id", TableFieldDataType.Guid),
                new("metadataJson", "Metadata", TableFieldDataType.Json, Filterable: false, Sortable: false, VisibleByDefault: false),
                new("createdAtUtc", "Created", TableFieldDataType.DateTime, Format: "u")
            ],
            CanExport: true,
            KeyFields: ["auditEventId"],
            Facets:
            [
                new("eventType", "Event Type", TableFieldDataType.String, Multiple: false),
                new("outcome", "Outcome", TableFieldDataType.String, Multiple: false),
                new("targetType", "Target Type", TableFieldDataType.String, Multiple: false),
                new("actorUserName", "Actor", TableFieldDataType.String, Multiple: false)
            ],
            RequiredPermissionName: FoundationPermissionNames.IdentityAuditView,
            Processing: FoundationIdentityTableQueryGuardrails.BoundedAuditProcessing,
            StableSort:
            [
                new() { Field = "occurredAtUtc", Direction = TableSortDirection.Desc },
                new() { Field = "createdAtUtc", Direction = TableSortDirection.Desc },
                new() { Field = "auditEventId" }
            ],
            Paging: new(tableOptions.DefaultTake, tableOptions.MaxTake));
}
