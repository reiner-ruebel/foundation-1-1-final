using Foundation.Dotnet.Application.Exceptions;
using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class FoundationPasswordPolicyValidator(
    IOptions<FoundationIdentityOptions> options,
    Foundation.Dotnet.Infrastructure.Persistence.Sql.Context.FoundationDbContext db) : IPasswordValidator<FoundationUser>
{
    public async Task<IdentityResult> ValidateAsync(
        UserManager<FoundationUser> manager,
        FoundationUser user,
        string? password)
    {
        var roleNames = await db.UserRoles.AsNoTracking()
            .Where(item => item.UserId == user.Id)
            .Join(
                db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsDeleted),
                userRole => userRole.RoleId,
                role => role.Id,
                (_, role) => role.Name ?? role.NormalizedName ?? string.Empty)
            .ToListAsync();
        var errors = FoundationPasswordPolicy.Validate(
            password,
            FoundationPasswordPolicy.RequiresStrongerPolicy(roleNames, options.Value.Password),
            options.Value.Password)
            .Select(error => new IdentityError
            {
                Code = "FoundationPasswordPolicy",
                Description = error
            })
            .ToArray();

        return errors.Length == 0
            ? IdentityResult.Success
            : IdentityResult.Failed(errors);
    }
}

public static class FoundationPasswordPolicy
{
    public static IReadOnlyList<string> Validate(
        string? password,
        bool isAdmin,
        FoundationIdentityPasswordOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();
        var minimumLength = isAdmin
            ? options.EffectiveAdminRequiredLength
            : options.EffectiveUserRequiredLength;

        if (string.IsNullOrEmpty(password) || password.Length < minimumLength)
        {
            errors.Add(isAdmin
                ? $"Admin passwords must be at least {minimumLength} characters."
                : $"Passwords must be at least {minimumLength} characters.");
        }

        if (options.RequireUppercase && password?.Any(char.IsUpper) != true)
        {
            errors.Add("Passwords must contain an uppercase letter.");
        }

        if (options.RequireLowercase && password?.Any(char.IsLower) != true)
        {
            errors.Add("Passwords must contain a lowercase letter.");
        }

        if (options.RequireDigit && password?.Any(char.IsDigit) != true)
        {
            errors.Add("Passwords must contain a number.");
        }

        if (options.RequireNonAlphanumeric && password?.Any(character => !char.IsLetterOrDigit(character)) != true)
        {
            errors.Add("Passwords must contain a special character.");
        }

        var disallowed = options.DisallowedCharacters ?? string.Empty;
        foreach (var character in disallowed.Distinct())
        {
            if (!char.IsWhiteSpace(character) && password?.Contains(character, StringComparison.Ordinal) == true)
            {
                errors.Add($"Passwords cannot contain '{character}'.");
            }
        }

        return errors;
    }

    public static bool RequiresStrongerPolicy(
        IEnumerable<string>? roleNames,
        FoundationIdentityPasswordOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var strongerRoles = options.StrongerPasswordRoleNames ?? [];
        return roleNames?.Any(role => strongerRoles.Any(strongerRole =>
            string.Equals(role?.Trim(), strongerRole?.Trim(), StringComparison.OrdinalIgnoreCase))) == true;
    }

    public static PasswordPolicyDto Describe(bool requiresStrongerPolicy, FoundationIdentityPasswordOptions options) =>
        new(
            requiresStrongerPolicy ? options.EffectiveAdminRequiredLength : options.EffectiveUserRequiredLength,
            options.RequireUppercase,
            options.RequireLowercase,
            options.RequireDigit,
            options.RequireNonAlphanumeric,
            options.DisallowedCharacters ?? string.Empty);

    public static void ThrowIfInvalid(
        string? password,
        bool isAdmin,
        FoundationIdentityPasswordOptions options)
    {
        var errors = Validate(password, isAdmin, options);
        if (errors.Count == 0)
        {
            return;
        }

        throw new FoundationProblemException(
            StatusCodes.Status400BadRequest,
            "Validation failed",
            string.Join("; ", errors),
            "https://foundation.dotnet/problems/validation-error",
            new Dictionary<string, object?>
            {
                ["errors"] = errors
            });
    }
}

/// <summary>
/// Resolves the server-authoritative requirement to change a password before an
/// account may receive normal authenticated access.  It is deliberately shared by
/// token issuance, bearer-token validation, and permission checks so the browser
/// cannot be used as a security boundary.
/// </summary>
public sealed class FoundationPasswordChangeGate(
    Foundation.Dotnet.Infrastructure.Persistence.Sql.Context.FoundationDbContext db,
    IOptions<FoundationIdentityOptions> options)
{
    public Task<bool> IsPasswordChangeRequiredAsync(
        FoundationUser user,
        CancellationToken cancellationToken = default) =>
        user.PasswordChangeRequired
            ? Task.FromResult(true)
            : IsLegacyStrongerPolicyConfirmationRequiredAsync(
                user.Id,
                user.PasswordPolicyConfirmedAtUtc,
                cancellationToken);

    public async Task<bool> IsPasswordChangeRequiredAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await db.Users
            .AsNoTracking()
            .Where(item => item.Id == userId)
            .Select(item => new { item.Id, item.PasswordChangeRequired, item.PasswordPolicyConfirmedAtUtc })
            .SingleOrDefaultAsync(cancellationToken);

        return user is not null &&
               (user.PasswordChangeRequired ||
                await IsLegacyStrongerPolicyConfirmationRequiredAsync(
                    user.Id,
                    user.PasswordPolicyConfirmedAtUtc,
                    cancellationToken));
    }

    public async Task<bool> IsNormalAccessTokenVersionCurrentAsync(
        Guid userId,
        string? presentedVersion,
        CancellationToken cancellationToken = default)
    {
        var expectedVersion = await db.Users
            .AsNoTracking()
            .Where(item => item.Id == userId)
            .Select(item => item.NormalAccessTokenVersion)
            .SingleOrDefaultAsync(cancellationToken);

        return expectedVersion is null ||
               string.Equals(expectedVersion, presentedVersion, StringComparison.Ordinal);
    }

    private async Task<bool> IsLegacyStrongerPolicyConfirmationRequiredAsync(
        Guid userId,
        DateTime? passwordPolicyConfirmedAtUtc,
        CancellationToken cancellationToken)
    {
        if (passwordPolicyConfirmedAtUtc is not null)
        {
            return false;
        }

        var roleNames = await db.UserRoles
            .AsNoTracking()
            .Where(item => item.UserId == userId)
            .Join(
                db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsDeleted),
                userRole => userRole.RoleId,
                role => role.Id,
                (_, role) => role.Name ?? role.NormalizedName ?? string.Empty)
            .ToListAsync(cancellationToken);

        return FoundationPasswordPolicy.RequiresStrongerPolicy(roleNames, options.Value.Password);
    }
}
