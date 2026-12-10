using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.MigrationRuns;
using Foundation.Dotnet.Infrastructure.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// Target-domain companion to the generic migration-run core. It persists only
/// caller-supplied pending target identities and their existing role/company
/// relationships; it has no source, runtime, endpoint, or credential path.
/// </summary>
public sealed class SqlPendingIdentityImportService(FoundationDbContext db) : IPendingIdentityImportService
{
    internal const string PendingIdentityUserEntityKind = "FoundationPendingIdentityUser";
    internal const int MaxUserCount = 2_000;
    private const int CollisionLookupBatchSize = 500;
    private const int MaxOpaqueValueLength = 256;
    private const int MaxUserNameLength = 256;
    private const int MaxEmailLength = 256;
    private const int MaxDisplayNameLength = 256;
    private const int MaxPersonalNameLength = 128;

    public async Task<PendingIdentityImportResult> ImportAsync(
        ImportPendingIdentitiesRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(request);

        // Durable history comes first so exact replay is safe even if the run
        // has subsequently reached a terminal state.
        var existing = await GetPendingIdentityCrosswalksAsync(normalized.RunId, cancellationToken);
        if (existing.Count != 0)
        {
            await ResolveExistingImportAsync(existing, normalized, cancellationToken);
            return ReusedResult(normalized);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // This conditional update is the durable arbitration point. It
            // holds the active run through all target and crosswalk writes.
            var runWasActive = await db.MigrationRuns
                .Where(run => run.Id == normalized.RunId && run.State == MigrationRunState.Active)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(run => run.UpdatedAtUtc, DateTime.UtcNow),
                    cancellationToken);
            if (runWasActive != 1)
            {
                throw StateConflict();
            }

            // A first-write race may have committed while this call waited for
            // the run arbitration. Resolve only exact durable history; never
            // append an unrelated batch after losing that race.
            existing = await GetPendingIdentityCrosswalksAsync(normalized.RunId, cancellationToken);
            if (existing.Count != 0)
            {
                await ResolveExistingImportAsync(existing, normalized, cancellationToken);
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return ReusedResult(normalized);
            }

            var companiesByReference = await ResolveCompaniesAsync(normalized, cancellationToken);
            var rolesByName = await ResolveRolesAsync(normalized, cancellationToken);
            await EnsureNoTargetIdentityCollisionAsync(normalized, cancellationToken);

            var now = DateTime.UtcNow;
            var usersByReference = normalized.Users.ToDictionary(item => item.CorrespondenceReference, _ => Guid.NewGuid(), StringComparer.Ordinal);
            var users = normalized.Users.Select(item => CreatePendingUser(
                item,
                usersByReference[item.CorrespondenceReference],
                companiesByReference[item.CompanyAssignments.Single(assignment => assignment.IsDefault).CompanyCorrespondenceReference].Id,
                now)).ToArray();
            db.Users.AddRange(users);
            await db.SaveChangesAsync(cancellationToken);

            var userRoles = normalized.Users
                .SelectMany(item => item.RoleNames.Select(roleName => new FoundationUserRole
                {
                    UserId = usersByReference[item.CorrespondenceReference],
                    RoleId = rolesByName[roleName].Id
                }))
                .ToArray();
            db.UserRoles.AddRange(userRoles);

            var userCompanies = normalized.Users
                .SelectMany(item => item.CompanyAssignments.Select(assignment => new FoundationUserCompany
                {
                    UserId = usersByReference[item.CorrespondenceReference],
                    CompanyId = companiesByReference[assignment.CompanyCorrespondenceReference].Id,
                    IsDefault = assignment.IsDefault,
                    CreatedAtUtc = now
                }))
                .ToArray();
            db.UserCompanies.AddRange(userCompanies);

            var crosswalks = normalized.Users.Select(item => new MigrationCrosswalk
            {
                Id = Guid.NewGuid(),
                MigrationRunId = normalized.RunId,
                EntityKind = PendingIdentityUserEntityKind,
                OpaqueReference = item.CorrespondenceReference,
                CounterpartReference = usersByReference[item.CorrespondenceReference].ToString("N"),
                IntentFingerprint = item.IntentFingerprint,
                CreatedAtUtc = now
            }).ToArray();
            db.MigrationCrosswalks.AddRange(crosswalks);
            await db.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return CreatedResult(normalized);
        }
        catch (PendingIdentityImportValidationException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            throw;
        }
        catch (PendingIdentityImportConflictException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            throw;
        }
        catch (PendingIdentityImportStateConflictException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            throw;
        }
        catch (OperationCanceledException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            throw;
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();

            // A competing completed write may be an exact durable replay. All
            // other persistence failures are surfaced without provider detail.
            existing = await GetPendingIdentityCrosswalksAsync(normalized.RunId, CancellationToken.None);
            if (existing.Count != 0)
            {
                await ResolveExistingImportAsync(existing, normalized, CancellationToken.None);
                return ReusedResult(normalized);
            }

            throw DurableStateConflict();
        }
    }

    private async Task<IReadOnlyList<MigrationCrosswalk>> GetPendingIdentityCrosswalksAsync(
        Guid runId,
        CancellationToken cancellationToken) =>
        await db.MigrationCrosswalks
            .AsNoTracking()
            .Where(crosswalk =>
                crosswalk.MigrationRunId == runId &&
                crosswalk.EntityKind == PendingIdentityUserEntityKind)
            .ToListAsync(cancellationToken);

    private async Task<Dictionary<string, FoundationCompany>> ResolveCompaniesAsync(
        NormalizedRequest request,
        CancellationToken cancellationToken)
    {
        var references = request.Users
            .SelectMany(user => user.CompanyAssignments)
            .Select(assignment => assignment.CompanyCorrespondenceReference)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var crosswalks = await db.MigrationCrosswalks
            .AsNoTracking()
            .Where(crosswalk =>
                crosswalk.MigrationRunId == request.RunId &&
                crosswalk.EntityKind == SqlCompanyHierarchyImportService.CompanyHierarchyEntityKind &&
                references.Contains(crosswalk.OpaqueReference))
            .ToListAsync(cancellationToken);
        if (crosswalks.Count != references.Length)
        {
            throw DurableStateConflict();
        }

        var crosswalksByReference = crosswalks
            .GroupBy(crosswalk => crosswalk.OpaqueReference, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        if (crosswalksByReference.Count != references.Length || crosswalksByReference.Values.Any(group => group.Length != 1))
        {
            throw DurableStateConflict();
        }

        var companyIdsByReference = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var reference in references)
        {
            if (!crosswalksByReference.TryGetValue(reference, out var match) ||
                !Guid.TryParseExact(match[0].CounterpartReference, "N", out var companyId) ||
                !companyIdsByReference.TryAdd(reference, companyId))
            {
                throw DurableStateConflict();
            }
        }

        if (companyIdsByReference.Values.Distinct().Count() != companyIdsByReference.Count)
        {
            throw DurableStateConflict();
        }

        var companyIds = companyIdsByReference.Values.ToArray();
        var companiesById = (await db.Companies
            .AsNoTracking()
            .Where(company => companyIds.Contains(company.Id))
            .ToListAsync(cancellationToken))
            .ToDictionary(company => company.Id);
        if (companiesById.Count != companyIds.Length)
        {
            throw DurableStateConflict();
        }

        var result = new Dictionary<string, FoundationCompany>(StringComparer.Ordinal);
        foreach (var (reference, companyId) in companyIdsByReference)
        {
            var company = companiesById[companyId];
            if (!company.IsActive || company.IsDeleted || company.Kind != FoundationCompanyNodeKind.Company)
            {
                throw DurableStateConflict();
            }

            result.Add(reference, company);
        }

        return result;
    }

    private async Task<Dictionary<string, FoundationRole>> ResolveRolesAsync(
        NormalizedRequest request,
        CancellationToken cancellationToken)
    {
        var roleNames = request.Users
            .SelectMany(user => user.RoleNames)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (roleNames.Length == 0)
        {
            return new Dictionary<string, FoundationRole>(StringComparer.Ordinal);
        }

        var candidateRoles = await db.Roles
            .AsNoTracking()
            .Where(role => role.Name != null && roleNames.Contains(role.Name.ToUpper()))
            .ToListAsync(cancellationToken);
        var candidatesByName = candidateRoles
            .GroupBy(role => role.Name!.ToUpperInvariant(), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var result = new Dictionary<string, FoundationRole>(StringComparer.Ordinal);
        foreach (var roleName in roleNames)
        {
            if (!candidatesByName.TryGetValue(roleName, out var candidates) ||
                candidates.Length != 1 ||
                !candidates[0].IsActive ||
                candidates[0].IsDeleted)
            {
                throw DurableStateConflict();
            }

            result.Add(roleName, candidates[0]);
        }

        return result;
    }

    private async Task EnsureNoTargetIdentityCollisionAsync(
        NormalizedRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedUserNames = request.Users.Select(user => user.NormalizedUserName).ToArray();
        var normalizedEmails = request.Users.Select(user => user.NormalizedEmail).ToArray();
        foreach (var batch in normalizedUserNames.Chunk(CollisionLookupBatchSize))
        {
            if (await db.Users
                .AsNoTracking()
                .AnyAsync(user => batch.Contains(user.NormalizedUserName!), cancellationToken))
            {
                throw DurableStateConflict();
            }
        }

        foreach (var batch in normalizedEmails.Chunk(CollisionLookupBatchSize))
        {
            if (await db.Users
                .AsNoTracking()
                .AnyAsync(user => batch.Contains(user.NormalizedEmail!), cancellationToken))
            {
                throw DurableStateConflict();
            }
        }
    }

    private async Task ResolveExistingImportAsync(
        IReadOnlyList<MigrationCrosswalk> existing,
        NormalizedRequest request,
        CancellationToken cancellationToken)
    {
        if (existing.Count != request.Users.Count)
        {
            throw DurableStateConflict();
        }

        var existingByReference = existing
            .GroupBy(crosswalk => crosswalk.OpaqueReference, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        if (existingByReference.Count != request.Users.Count || existingByReference.Values.Any(group => group.Length != 1))
        {
            throw DurableStateConflict();
        }

        var userIdsByReference = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var user in request.Users)
        {
            if (!existingByReference.TryGetValue(user.CorrespondenceReference, out var durable) ||
                !string.Equals(durable[0].IntentFingerprint, user.IntentFingerprint, StringComparison.Ordinal) ||
                !Guid.TryParseExact(durable[0].CounterpartReference, "N", out var userId) ||
                !userIdsByReference.TryAdd(user.CorrespondenceReference, userId))
            {
                throw DurableStateConflict();
            }
        }

        if (userIdsByReference.Values.Distinct().Count() != request.Users.Count)
        {
            throw DurableStateConflict();
        }

        var companiesByReference = await ResolveCompaniesAsync(request, cancellationToken);
        var rolesByName = await ResolveRolesAsync(request, cancellationToken);
        var userIds = userIdsByReference.Values.ToArray();
        var usersById = (await db.Users
            .AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToListAsync(cancellationToken))
            .ToDictionary(user => user.Id);
        if (usersById.Count != request.Users.Count)
        {
            throw DurableStateConflict();
        }

        var userRoles = await db.UserRoles
            .AsNoTracking()
            .Where(userRole => userIds.Contains(userRole.UserId))
            .ToListAsync(cancellationToken);
        var userCompanies = await db.UserCompanies
            .AsNoTracking()
            .Where(assignment => userIds.Contains(assignment.UserId))
            .ToListAsync(cancellationToken);
        var userPermissions = await db.UserPermissions
            .AsNoTracking()
            .Where(permission => userIds.Contains(permission.UserId))
            .AnyAsync(cancellationToken);
        var refreshTokens = await db.RefreshTokens
            .AsNoTracking()
            .Where(token => userIds.Contains(token.UserId))
            .AnyAsync(cancellationToken);
        var claims = await db.UserClaims
            .AsNoTracking()
            .Where(claim => userIds.Contains(claim.UserId))
            .AnyAsync(cancellationToken);
        var logins = await db.UserLogins
            .AsNoTracking()
            .Where(login => userIds.Contains(login.UserId))
            .AnyAsync(cancellationToken);
        var tokens = await db.UserTokens
            .AsNoTracking()
            .Where(token => userIds.Contains(token.UserId))
            .AnyAsync(cancellationToken);
        if (userPermissions || refreshTokens || claims || logins || tokens)
        {
            throw DurableStateConflict();
        }

        foreach (var item in request.Users)
        {
            var userId = userIdsByReference[item.CorrespondenceReference];
            if (!usersById.TryGetValue(userId, out var user) || !MatchesPendingUser(user, item))
            {
                throw DurableStateConflict();
            }

            var expectedRoleIds = item.RoleNames.Select(roleName => rolesByName[roleName].Id).Order().ToArray();
            var actualRoleIds = userRoles.Where(role => role.UserId == userId).Select(role => role.RoleId).Order().ToArray();
            if (!expectedRoleIds.SequenceEqual(actualRoleIds))
            {
                throw DurableStateConflict();
            }

            var expectedAssignments = item.CompanyAssignments
                .Select(assignment => new ExpectedCompanyAssignment(
                    companiesByReference[assignment.CompanyCorrespondenceReference].Id,
                    assignment.IsDefault))
                .OrderBy(assignment => assignment.CompanyId)
                .ToArray();
            var actualAssignments = userCompanies
                .Where(assignment => assignment.UserId == userId)
                .Select(assignment => new ExpectedCompanyAssignment(assignment.CompanyId, assignment.IsDefault))
                .OrderBy(assignment => assignment.CompanyId)
                .ToArray();
            if (!expectedAssignments.SequenceEqual(actualAssignments) ||
                user.DefaultCompanyId != expectedAssignments.Single(assignment => assignment.IsDefault).CompanyId)
            {
                throw DurableStateConflict();
            }
        }
    }

    private static FoundationUser CreatePendingUser(
        NormalizedUser item,
        Guid id,
        Guid defaultCompanyId,
        DateTime now) =>
        new()
        {
            Id = id,
            UserName = item.UserName,
            NormalizedUserName = item.NormalizedUserName,
            Email = item.Email,
            NormalizedEmail = item.NormalizedEmail,
            EmailConfirmed = item.EmailConfirmed,
            DisplayName = item.DisplayName,
            FirstName = item.FirstName,
            LastName = item.LastName,
            DefaultCompanyId = defaultCompanyId,
            IsActive = false,
            IsDeleted = false,
            PendingCredentialProofEligible = item.CredentialProofEligible,
            TwoFactorEnabled = false,
            TwoFactorRequired = item.FreshTwoFactorRequired,
            TwoFactorRequiredAtUtc = item.FreshTwoFactorRequired ? now : null,
            TwoFactorEnrollmentCompletedAtUtc = null,
            LockoutEnabled = false,
            LockoutEnd = null,
            AccessFailedCount = 0,
            PasswordHash = null,
            SecurityStamp = null,
            ConcurrencyStamp = null,
            InvitationSentAtUtc = null,
            InvitationAcceptedAtUtc = null,
            ActivationExpiresAtUtc = null,
            ActivationRevokedAtUtc = null,
            PasswordChangeRequired = false,
            PasswordPolicyConfirmedAtUtc = null,
            NormalAccessTokenVersion = null,
            InvitationDeliveryMessageId = null,
            CreatedAtUtc = now,
            UpdatedAtUtc = null
        };

    private static bool MatchesPendingUser(FoundationUser user, NormalizedUser item) =>
        !user.IsActive &&
        !user.IsDeleted &&
        string.Equals(user.UserName, item.UserName, StringComparison.Ordinal) &&
        string.Equals(user.NormalizedUserName, item.NormalizedUserName, StringComparison.Ordinal) &&
        string.Equals(user.Email, item.Email, StringComparison.Ordinal) &&
        string.Equals(user.NormalizedEmail, item.NormalizedEmail, StringComparison.Ordinal) &&
        user.EmailConfirmed == item.EmailConfirmed &&
        user.PendingCredentialProofEligible == item.CredentialProofEligible &&
        string.Equals(user.DisplayName, item.DisplayName, StringComparison.Ordinal) &&
        string.Equals(user.FirstName, item.FirstName, StringComparison.Ordinal) &&
        string.Equals(user.LastName, item.LastName, StringComparison.Ordinal) &&
        user.TwoFactorRequired == item.FreshTwoFactorRequired &&
        (item.FreshTwoFactorRequired == (user.TwoFactorRequiredAtUtc is not null)) &&
        !user.TwoFactorEnabled &&
        user.TwoFactorEnrollmentCompletedAtUtc is null &&
        string.IsNullOrEmpty(user.PhoneNumber) &&
        !user.PhoneNumberConfirmed &&
        string.IsNullOrEmpty(user.PasswordHash) &&
        string.IsNullOrEmpty(user.SecurityStamp) &&
        string.IsNullOrEmpty(user.ConcurrencyStamp) &&
        user.LockoutEnd is null &&
        !user.LockoutEnabled &&
        user.AccessFailedCount == 0 &&
        user.DeletedAtUtc is null &&
        user.DeletedByUserId is null &&
        user.InvitationSentAtUtc is null &&
        user.InvitationAcceptedAtUtc is null &&
        user.ActivationExpiresAtUtc is null &&
        user.ActivationRevokedAtUtc is null &&
        !user.PasswordChangeRequired &&
        user.PasswordPolicyConfirmedAtUtc is null &&
        user.NormalAccessTokenVersion is null &&
        user.InvitationDeliveryMessageId is null;

    private static NormalizedRequest Normalize(ImportPendingIdentitiesRequest request)
    {
        if (request is null || request.RunId == Guid.Empty || request.Users is null)
        {
            throw InvalidRequest();
        }

        var items = request.Users.ToArray();
        if (items.Length == 0 || items.Length > MaxUserCount)
        {
            throw InvalidRequest();
        }

        var requestFingerprint = NormalizeRequired(request.RequestFingerprint, MaxOpaqueValueLength);
        var users = items.Select(item => NormalizeUser(item, requestFingerprint)).ToArray();
        if (users.Select(user => user.CorrespondenceReference).Distinct(StringComparer.Ordinal).Count() != users.Length ||
            users.Select(user => user.NormalizedUserName).Distinct(StringComparer.Ordinal).Count() != users.Length ||
            users.Select(user => user.NormalizedEmail).Distinct(StringComparer.Ordinal).Count() != users.Length)
        {
            throw InvalidRequest();
        }

        return new NormalizedRequest(request.RunId, users);
    }

    private static NormalizedUser NormalizeUser(ImportPendingIdentityItem? item, string requestFingerprint)
    {
        if (item is null || item.RoleNames is null || item.CompanyAssignments is null ||
            (item.CredentialProofEligible && (!item.FreshTwoFactorRequired || !item.EmailConfirmed)))
        {
            throw InvalidRequest();
        }

        var correspondenceReference = NormalizeRequired(item.CorrespondenceReference, MaxOpaqueValueLength);
        var userName = NormalizeRequired(item.UserName, MaxUserNameLength);
        var email = NormalizeEmail(item.Email);
        var displayName = NormalizeOptional(item.DisplayName, MaxDisplayNameLength);
        var firstName = NormalizeOptional(item.FirstName, MaxPersonalNameLength);
        var lastName = NormalizeOptional(item.LastName, MaxPersonalNameLength);
        var roles = item.RoleNames.Select(NormalizeRoleName).Order(StringComparer.Ordinal).ToArray();
        if (roles.Distinct(StringComparer.Ordinal).Count() != roles.Length)
        {
            throw InvalidRequest();
        }

        var companyAssignments = item.CompanyAssignments
            .Select(NormalizeCompanyAssignment)
            .OrderBy(assignment => assignment.CompanyCorrespondenceReference, StringComparer.Ordinal)
            .ToArray();
        if (companyAssignments.Length == 0 ||
            companyAssignments.Select(assignment => assignment.CompanyCorrespondenceReference).Distinct(StringComparer.Ordinal).Count() != companyAssignments.Length ||
            companyAssignments.Count(assignment => assignment.IsDefault) != 1)
        {
            throw InvalidRequest();
        }

        var normalized = new NormalizedUser(
            correspondenceReference,
            userName,
            NormalizeIdentityKey(userName),
            email,
            NormalizeIdentityKey(email),
            displayName,
            firstName,
            lastName,
            item.EmailConfirmed,
            item.FreshTwoFactorRequired,
            item.CredentialProofEligible,
            roles,
            companyAssignments,
            string.Empty);
        return normalized with { IntentFingerprint = CreateItemFingerprint(requestFingerprint, normalized) };
    }

    private static NormalizedCompanyAssignment NormalizeCompanyAssignment(ImportPendingIdentityCompanyAssignment? assignment)
    {
        if (assignment is null)
        {
            throw InvalidRequest();
        }

        return new NormalizedCompanyAssignment(
            NormalizeRequired(assignment.CompanyCorrespondenceReference, MaxOpaqueValueLength),
            assignment.IsDefault);
    }

    private static string NormalizeRoleName(string? roleName) =>
        NormalizeRequired(roleName, MaxOpaqueValueLength).ToUpperInvariant();

    private static string NormalizeEmail(string? value)
    {
        var normalized = NormalizeRequired(value, MaxEmailLength);
        try
        {
            var address = new MailAddress(normalized);
            if (!string.Equals(address.Address, normalized, StringComparison.OrdinalIgnoreCase))
            {
                throw InvalidRequest();
            }
        }
        catch (FormatException)
        {
            throw InvalidRequest();
        }

        return normalized;
    }

    private static string NormalizeIdentityKey(string value) => value.ToUpperInvariant();

    private static string NormalizeRequired(string? value, int maximumLength)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > maximumLength)
        {
            throw InvalidRequest();
        }

        return normalized;
    }

    private static string? NormalizeOptional(string? value, int maximumLength)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        return normalized.Length <= maximumLength ? normalized : throw InvalidRequest();
    }

    private static string CreateItemFingerprint(string requestFingerprint, NormalizedUser user)
    {
        var builder = new StringBuilder();
        AppendValue(builder, requestFingerprint);
        AppendValue(builder, PendingIdentityUserEntityKind);
        AppendValue(builder, user.CorrespondenceReference);
        AppendValue(builder, user.UserName);
        AppendValue(builder, user.NormalizedUserName);
        AppendValue(builder, user.Email);
        AppendValue(builder, user.NormalizedEmail);
        AppendValue(builder, user.DisplayName);
        AppendValue(builder, user.FirstName);
        AppendValue(builder, user.LastName);
        AppendValue(builder, user.EmailConfirmed ? "1" : "0");
        AppendValue(builder, user.FreshTwoFactorRequired ? "1" : "0");
        // Preserve the fingerprint of older imports, whose default is false.
        if (user.CredentialProofEligible) AppendValue(builder, "credential-proof-eligible-v1");
        foreach (var roleName in user.RoleNames)
        {
            AppendValue(builder, roleName);
        }

        foreach (var assignment in user.CompanyAssignments)
        {
            AppendValue(builder, assignment.CompanyCorrespondenceReference);
            AppendValue(builder, assignment.IsDefault ? "1" : "0");
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    private static void AppendValue(StringBuilder builder, string? value)
    {
        var content = value ?? string.Empty;
        builder.Append(content.Length).Append(':').Append(content).Append('|');
    }

    private static PendingIdentityImportResult CreatedResult(NormalizedRequest request) =>
        new(
            request.Users.Count,
            request.Users.Sum(user => user.RoleNames.Count),
            request.Users.Sum(user => user.CompanyAssignments.Count),
            request.Users.Count,
            request.Users.Count);

    private static PendingIdentityImportResult ReusedResult(NormalizedRequest request) =>
        CreatedResult(request) with { ReusedExisting = true };

    private static PendingIdentityImportValidationException InvalidRequest() =>
        new("Pending identity import request is invalid.");

    private static PendingIdentityImportConflictException DurableStateConflict() =>
        new("Pending identity import conflicts with durable state.");

    private static PendingIdentityImportStateConflictException StateConflict() =>
        new("Migration run does not permit pending identity import.");

    private sealed record NormalizedRequest(Guid RunId, IReadOnlyList<NormalizedUser> Users);

    private sealed record NormalizedUser(
        string CorrespondenceReference,
        string UserName,
        string NormalizedUserName,
        string Email,
        string NormalizedEmail,
        string? DisplayName,
        string? FirstName,
        string? LastName,
        bool EmailConfirmed,
        bool FreshTwoFactorRequired,
        bool CredentialProofEligible,
        IReadOnlyList<string> RoleNames,
        IReadOnlyList<NormalizedCompanyAssignment> CompanyAssignments,
        string IntentFingerprint);

    private sealed record NormalizedCompanyAssignment(
        string CompanyCorrespondenceReference,
        bool IsDefault);

    private sealed record ExpectedCompanyAssignment(Guid CompanyId, bool IsDefault);
}
