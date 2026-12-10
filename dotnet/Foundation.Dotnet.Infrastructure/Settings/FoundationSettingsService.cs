using Foundation.Dotnet.Application.Settings;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Settings;

public sealed class FoundationSettingsService(
    FoundationDbContext db,
    IFoundationSettingDefinitionRegistry definitions) : IFoundationSettingsService
{
    public Task<IReadOnlyList<FoundationSettingDefinition>> GetDefinitionsAsync(
        string appId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(definitions.GetDefinitions(appId));
    }

    public async Task<IReadOnlyList<FoundationSettingValue>> GetOwnValuesAsync(
        string appId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var normalizedAppId = NormalizeRequired(appId, nameof(appId));
        RequireUserId(userId);

        var values = await db.SettingValues
            .AsNoTracking()
            .Where(value =>
                value.AppId == normalizedAppId &&
                value.Scope == FoundationSettingScope.User &&
                value.UserId == userId)
            .OrderBy(value => value.Key)
            .ToListAsync(cancellationToken);

        return values.Select(Map).ToList();
    }

    public async Task<IReadOnlyList<FoundationSettingValue>> GetGlobalValuesAsync(
        string appId,
        CancellationToken cancellationToken = default)
    {
        var normalizedAppId = NormalizeRequired(appId, nameof(appId));

        var values = await db.SettingValues
            .AsNoTracking()
            .Where(value =>
                value.AppId == normalizedAppId &&
                value.Scope == FoundationSettingScope.Global &&
                value.UserId == null)
            .OrderBy(value => value.Key)
            .ToListAsync(cancellationToken);

        return values.Select(Map).ToList();
    }

    public Task<FoundationSettingValue> SetOwnValueAsync(
        string appId,
        string key,
        Guid userId,
        FoundationSettingValueUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        RequireUserId(userId);
        var definition = GetDefinition(appId, key);
        if (!definition.AllowUserOverride)
        {
            throw new InvalidOperationException($"Foundation setting '{definition.AppId}.{definition.Key}' does not allow user overrides.");
        }

        return SetValueAsync(definition, FoundationSettingScope.User, userId, userId, request, cancellationToken);
    }

    public async Task<bool> ClearOwnValueAsync(
        string appId,
        string key,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        RequireUserId(userId);
        var definition = GetDefinition(appId, key);
        var entity = await db.SettingValues.FirstOrDefaultAsync(
            value =>
                value.AppId == definition.AppId &&
                value.Key == definition.Key &&
                value.Scope == FoundationSettingScope.User &&
                value.UserId == userId,
            cancellationToken);

        if (entity is null)
        {
            return false;
        }

        db.SettingValues.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task<FoundationSettingValue> SetGlobalValueAsync(
        string appId,
        string key,
        Guid? updatedByUserId,
        FoundationSettingValueUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        var definition = GetDefinition(appId, key);
        if (!definition.AllowGlobalDefault)
        {
            throw new InvalidOperationException($"Foundation setting '{definition.AppId}.{definition.Key}' does not allow global defaults.");
        }

        return SetValueAsync(definition, FoundationSettingScope.Global, null, updatedByUserId, request, cancellationToken);
    }

    public async Task<bool> ClearGlobalValueAsync(
        string appId,
        string key,
        CancellationToken cancellationToken = default)
    {
        var definition = GetDefinition(appId, key);
        var entity = await db.SettingValues.FirstOrDefaultAsync(
            value =>
                value.AppId == definition.AppId &&
                value.Key == definition.Key &&
                value.Scope == FoundationSettingScope.Global &&
                value.UserId == null,
            cancellationToken);

        if (entity is null)
        {
            return false;
        }

        db.SettingValues.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<FoundationResolvedSetting>> ResolveSettingsAsync(
        string appId,
        Guid userId,
        IReadOnlyCollection<string>? keys = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedAppId = NormalizeRequired(appId, nameof(appId));
        RequireUserId(userId);
        var keyFilter = NormalizeKeys(keys);
        var appDefinitions = definitions.GetDefinitions(normalizedAppId)
            .Where(definition => keyFilter is null || keyFilter.Contains(definition.Key))
            .ToList();

        if (appDefinitions.Count == 0)
        {
            return [];
        }

        var definitionKeys = appDefinitions.Select(definition => definition.Key).ToList();
        var storedValues = await db.SettingValues
            .AsNoTracking()
            .Where(value =>
                value.AppId == normalizedAppId &&
                definitionKeys.Contains(value.Key) &&
                (value.Scope == FoundationSettingScope.Global ||
                 (value.Scope == FoundationSettingScope.User && value.UserId == userId)))
            .ToListAsync(cancellationToken);

        var globalValues = storedValues
            .Where(value => value.Scope == FoundationSettingScope.Global && value.UserId == null)
            .ToDictionary(value => value.Key, StringComparer.OrdinalIgnoreCase);
        var userValues = storedValues
            .Where(value => value.Scope == FoundationSettingScope.User && value.UserId == userId)
            .ToDictionary(value => value.Key, StringComparer.OrdinalIgnoreCase);

        return appDefinitions
            .Select(definition =>
            {
                userValues.TryGetValue(definition.Key, out var userValue);
                globalValues.TryGetValue(definition.Key, out var globalValue);

                if (userValue is not null)
                {
                    return new FoundationResolvedSetting(
                        definition,
                        userValue.ValueJson,
                        FoundationSettingSource.UserOverride,
                        userValue.ValueJson,
                        globalValue?.ValueJson);
                }

                if (globalValue is not null)
                {
                    return new FoundationResolvedSetting(
                        definition,
                        globalValue.ValueJson,
                        FoundationSettingSource.GlobalDefault,
                        null,
                        globalValue.ValueJson);
                }

                return new FoundationResolvedSetting(
                    definition,
                    definition.DefaultValueJson,
                    FoundationSettingSource.ManifestDefault,
                    null,
                    null);
            })
            .ToList();
    }

    private async Task<FoundationSettingValue> SetValueAsync(
        FoundationSettingDefinition definition,
        FoundationSettingScope scope,
        Guid? userId,
        Guid? updatedByUserId,
        FoundationSettingValueUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var valueJson = ValidateRequest(definition, request);
        var now = DateTime.UtcNow;

        var entity = await db.SettingValues.FirstOrDefaultAsync(
            value =>
                value.AppId == definition.AppId &&
                value.Key == definition.Key &&
                value.Scope == scope &&
                value.UserId == userId,
            cancellationToken);

        if (entity is null)
        {
            entity = new FoundationSettingValueEntity
            {
                Id = Guid.NewGuid(),
                AppId = definition.AppId,
                Key = definition.Key,
                Scope = scope,
                UserId = userId,
                CreatedAtUtc = now
            };
            db.SettingValues.Add(entity);
        }

        entity.ValueJson = valueJson;
        entity.ValueType = definition.ValueType;
        entity.UpdatedByUserId = updatedByUserId;
        entity.UpdatedAtUtc = now;

        await db.SaveChangesAsync(cancellationToken);
        return Map(entity);
    }

    private FoundationSettingDefinition GetDefinition(string appId, string key)
    {
        var definition = definitions.Find(appId, key);
        if (definition is null)
        {
            throw new InvalidOperationException($"Foundation setting definition '{appId}.{key}' was not found.");
        }

        return definition;
    }

    private static string ValidateRequest(
        FoundationSettingDefinition definition,
        FoundationSettingValueUpdateRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ExpectedValueType is not null && request.ExpectedValueType != definition.ValueType)
        {
            throw new InvalidOperationException(
                $"Foundation setting '{definition.AppId}.{definition.Key}' expects value type '{definition.ValueType}'.");
        }

        if (string.IsNullOrWhiteSpace(request.ValueJson))
        {
            throw new InvalidOperationException($"Foundation setting '{definition.AppId}.{definition.Key}' value must not be empty.");
        }

        return FoundationSettingValueValidator.Validate(definition, request.ValueJson);
    }

    private static HashSet<string>? NormalizeKeys(IReadOnlyCollection<string>? keys)
    {
        if (keys is null || keys.Count == 0)
        {
            return null;
        }

        return keys
            .Select(key => NormalizeRequired(key, nameof(keys)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static string NormalizeRequired(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Foundation setting {name} must not be empty.");
        }

        return value.Trim();
    }

    private static void RequireUserId(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new InvalidOperationException("Foundation setting user id must not be empty.");
        }
    }

    private static FoundationSettingValue Map(FoundationSettingValueEntity entity) =>
        new(
            entity.Id,
            entity.AppId,
            entity.Key,
            entity.Scope,
            entity.UserId,
            entity.ValueJson,
            entity.ValueType,
            entity.UpdatedByUserId,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);
}
