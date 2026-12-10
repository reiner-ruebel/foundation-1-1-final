using System.Data;
using System.Text.Json;
using Foundation.Dotnet.Application.UiPreferences;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.UiPreferences;

public sealed class FoundationUiPreferenceService(
    FoundationDbContext db,
    IOptions<FoundationUiPreferenceOptions> preferenceOptions) : IFoundationUiPreferenceService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> DisallowedRootKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "accessToken",
        "currentPage",
        "filter",
        "filters",
        "page",
        "pageIndex",
        "pageNumber",
        "password",
        "refreshToken",
        "row",
        "rowData",
        "rows",
        "search",
        "searchText",
        "skip",
        "sort",
        "sorts",
        "take",
        "token"
    };

    private readonly FoundationUiPreferenceOptions options = preferenceOptions.Value;

    public async Task<FoundationUiPreference?> GetOwnPreferenceAsync(
        Guid userId,
        string scope,
        string key,
        CancellationToken cancellationToken = default)
    {
        RequireUserId(userId);
        var normalizedScope = NormalizeKeyPart(scope, nameof(scope), options.MaxScopeLength);
        var normalizedKey = NormalizeKeyPart(key, nameof(key), options.MaxKeyLength);

        var entity = await db.UiPreferences
            .AsNoTracking()
            .FirstOrDefaultAsync(
                preference =>
                    preference.UserId == userId &&
                    preference.Scope == normalizedScope &&
                    preference.Key == normalizedKey,
                cancellationToken);

        return entity is null ? null : Map(entity);
    }

    public async Task<FoundationUiPreference> SetOwnPreferenceAsync(
        Guid userId,
        string scope,
        string key,
        FoundationUiPreferenceUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        RequireUserId(userId);
        ArgumentNullException.ThrowIfNull(request);

        var normalizedScope = NormalizeKeyPart(scope, nameof(scope), options.MaxScopeLength);
        var normalizedKey = NormalizeKeyPart(key, nameof(key), options.MaxKeyLength);
        var normalizedVersion = NormalizeKeyPart(request.Version, nameof(request.Version), options.MaxVersionLength);
        var valueJson = ValidateValue(request.Value, options.MaxValueJsonLength);
        var now = DateTime.UtcNow;

        var entity = await db.UiPreferences.FirstOrDefaultAsync(
            preference =>
                preference.UserId == userId &&
                preference.Scope == normalizedScope &&
                preference.Key == normalizedKey,
            cancellationToken);

        if (entity is null)
        {
            entity = new FoundationUiPreferenceEntity
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                Scope = normalizedScope,
                Key = normalizedKey,
                CreatedAtUtc = now
            };
            db.UiPreferences.Add(entity);
        }

        entity.Version = normalizedVersion;
        entity.ValueJson = valueJson;
        entity.UpdatedAtUtc = now;

        await db.SaveChangesAsync(cancellationToken);
        return Map(entity);
    }

    public async Task<FoundationUiPreference> MergeOwnPreferenceAsync(
        Guid userId,
        string scope,
        string key,
        Func<FoundationUiPreference?, FoundationUiPreferenceUpdateRequest> merge,
        CancellationToken cancellationToken = default)
    {
        RequireUserId(userId);
        ArgumentNullException.ThrowIfNull(merge);

        var normalizedScope = NormalizeKeyPart(scope, nameof(scope), options.MaxScopeLength);
        var normalizedKey = NormalizeKeyPart(key, nameof(key), options.MaxKeyLength);
        IDbContextTransaction? transaction = null;
        if (db.Database.IsRelational() && db.Database.CurrentTransaction is null)
        {
            transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        }

        try
        {
            var entity = await FindForMergeAsync(userId, normalizedScope, normalizedKey, cancellationToken);
            var request = merge(entity is null ? null : Map(entity))
                ?? throw new InvalidOperationException("Foundation UI preference merge must return a value.");
            var normalizedVersion = NormalizeKeyPart(request.Version, nameof(request.Version), options.MaxVersionLength);
            var valueJson = ValidateValue(request.Value, options.MaxValueJsonLength);
            var now = DateTime.UtcNow;

            if (entity is null)
            {
                entity = new FoundationUiPreferenceEntity
                {
                    Id = Guid.NewGuid(),
                    UserId = userId,
                    Scope = normalizedScope,
                    Key = normalizedKey,
                    CreatedAtUtc = now
                };
                db.UiPreferences.Add(entity);
            }

            entity.Version = normalizedVersion;
            entity.ValueJson = valueJson;
            entity.UpdatedAtUtc = now;

            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return Map(entity);
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<bool> ClearOwnPreferenceAsync(
        Guid userId,
        string scope,
        string key,
        CancellationToken cancellationToken = default)
    {
        RequireUserId(userId);
        var normalizedScope = NormalizeKeyPart(scope, nameof(scope), options.MaxScopeLength);
        var normalizedKey = NormalizeKeyPart(key, nameof(key), options.MaxKeyLength);

        var entity = await db.UiPreferences.FirstOrDefaultAsync(
            preference =>
                preference.UserId == userId &&
                preference.Scope == normalizedScope &&
                preference.Key == normalizedKey,
            cancellationToken);

        if (entity is null)
        {
            return false;
        }

        db.UiPreferences.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static string ValidateValue(JsonElement value, int maxValueJsonLength)
    {
        if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            throw new InvalidOperationException("Foundation UI preference value is required.");
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("Foundation UI preference value must be a JSON object.");
        }

        foreach (var property in value.EnumerateObject())
        {
            if (DisallowedRootKeys.Contains(property.Name))
            {
                throw new InvalidOperationException(
                    $"Foundation UI preference value must not persist transient or sensitive root field '{property.Name}'.");
            }
        }

        var valueJson = JsonSerializer.Serialize(value, JsonOptions);
        if (valueJson.Length > maxValueJsonLength)
        {
            throw new InvalidOperationException(
                $"Foundation UI preference value must not exceed {maxValueJsonLength} characters.");
        }

        return valueJson;
    }

    private static string NormalizeKeyPart(string? value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Foundation UI preference {name} must not be empty.");
        }

        var normalized = value.Trim();
        if (normalized.Length > maxLength)
        {
            throw new InvalidOperationException(
                $"Foundation UI preference {name} must not exceed {maxLength} characters.");
        }

        if (normalized.Any(IsUnsafeKeyPartCharacter))
        {
            throw new InvalidOperationException(
                $"Foundation UI preference {name} contains unsupported characters.");
        }

        return normalized;
    }

    private static bool IsUnsafeKeyPartCharacter(char value) =>
        char.IsControl(value) ||
        char.IsWhiteSpace(value) ||
        value is '?' or '&' or '=' or '#' or '/';

    private static void RequireUserId(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new InvalidOperationException("Foundation UI preference user id must not be empty.");
        }
    }

    private static FoundationUiPreference Map(FoundationUiPreferenceEntity entity) =>
        new(
            entity.Id,
            entity.UserId,
            entity.Scope,
            entity.Key,
            entity.Version,
            entity.ValueJson,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);

    private async Task<FoundationUiPreferenceEntity?> FindForMergeAsync(
        Guid userId,
        string scope,
        string key,
        CancellationToken cancellationToken)
    {
        if (db.Database.IsSqlServer())
        {
            return await db.UiPreferences
                .FromSqlInterpolated($$"""
                    SELECT *
                    FROM [Foundation].[UiPreferences] WITH (UPDLOCK, HOLDLOCK)
                    WHERE [UserId] = {{userId}} AND [Scope] = {{scope}} AND [Key] = {{key}}
                    """)
                .SingleOrDefaultAsync(cancellationToken);
        }

        return await db.UiPreferences.FirstOrDefaultAsync(
            preference =>
                preference.UserId == userId &&
                preference.Scope == scope &&
                preference.Key == key,
            cancellationToken);
    }
}
