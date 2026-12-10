using Foundation.Dotnet.Application.CompanyMetadata;
using Foundation.Dotnet.Application.Exceptions;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.CompanyMetadata;

public sealed class FoundationCompanyMetadataService(
    FoundationDbContext db,
    IFoundationCompanyMetadataDefinitionRegistry definitions,
    ICurrentUserContext currentUser,
    IFoundationIdentityAuditEventWriter auditWriter) : IFoundationCompanyMetadataService
{
    private const string MetadataChangedEventType = "foundation.identity.company.metadataChanged";
    private static readonly JsonSerializerOptions AuditMetadataJsonOptions = new(JsonSerializerDefaults.Web);

    public Task<IReadOnlyList<FoundationCompanyMetadataDefinition>> GetDefinitionsAsync(
        string appId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(definitions.GetDefinitions(appId));
    }

    public async Task<IReadOnlyList<FoundationResolvedCompanyMetadata>?> ResolveCompanyMetadataAsync(
        Guid companyId,
        string appId,
        CancellationToken cancellationToken = default)
    {
        RequireCompanyId(companyId);
        var normalizedAppId = NormalizeRequired(appId, nameof(appId));
        var company = await GetCompanyAsync(companyId, cancellationToken);
        if (company is null)
        {
            return null;
        }

        RequireReadableCompanyMetadataTarget(company);
        var appDefinitions = definitions.GetDefinitions(normalizedAppId);
        if (appDefinitions.Count == 0)
        {
            return [];
        }

        var keys = appDefinitions.Select(definition => definition.Key).ToList();
        var storedValues = await db.CompanyMetadataValues
            .AsNoTracking()
            .Where(value =>
                value.CompanyId == companyId &&
                value.AppId == normalizedAppId &&
                keys.Contains(value.Key))
            .ToListAsync(cancellationToken);
        var valuesByKey = storedValues.ToDictionary(value => value.Key, StringComparer.OrdinalIgnoreCase);

        return appDefinitions
            .Select(definition =>
            {
                valuesByKey.TryGetValue(definition.Key, out var value);
                return Resolve(companyId, definition, value);
            })
            .ToList();
    }

    public async Task<FoundationResolvedCompanyMetadata?> ResolveCompanyMetadataValueAsync(
        Guid companyId,
        string appId,
        string key,
        CancellationToken cancellationToken = default)
    {
        RequireCompanyId(companyId);
        var definition = GetDefinition(appId, key);
        var company = await GetCompanyAsync(companyId, cancellationToken);
        if (company is null)
        {
            return null;
        }

        RequireReadableCompanyMetadataTarget(company);
        var value = await db.CompanyMetadataValues
            .AsNoTracking()
            .FirstOrDefaultAsync(
                item =>
                    item.CompanyId == companyId &&
                    item.AppId == definition.AppId &&
                    item.Key == definition.Key,
                cancellationToken);

        return Resolve(companyId, definition, value);
    }

    public async Task<FoundationResolvedCompanyMetadata?> SetCompanyMetadataValueAsync(
        FoundationCompanyMetadataValueUpdateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireCompanyId(request.CompanyId);
        var definition = GetDefinition(request.AppId, request.Key);
        RequireEditableDefinition(definition);
        if (request.ExpectedValueType is not null && request.ExpectedValueType != definition.ValueType)
        {
            throw ValidationProblem(
                $"Company metadata '{definition.AppId}.{definition.Key}' expects value type '{definition.ValueType}'.");
        }

        var company = await GetCompanyAsync(request.CompanyId, cancellationToken);
        if (company is null)
        {
            return null;
        }

        RequireEditableCompany(company);
        var valueJson = FoundationCompanyMetadataValueValidator.ValidateForRequest(
            definition,
            request.ValueJson ?? string.Empty);
        var entity = await db.CompanyMetadataValues.FirstOrDefaultAsync(
            item =>
                item.CompanyId == request.CompanyId &&
                item.AppId == definition.AppId &&
                item.Key == definition.Key,
            cancellationToken);
        var previous = Resolve(request.CompanyId, definition, entity);
        var now = DateTime.UtcNow;

        if (entity is null)
        {
            entity = new FoundationCompanyMetadataValueEntity
            {
                Id = Guid.NewGuid(),
                CompanyId = request.CompanyId,
                AppId = definition.AppId,
                Key = definition.Key,
                CreatedAtUtc = now
            };
            db.CompanyMetadataValues.Add(entity);
        }
        else
        {
            RequireMatchingConcurrencyStamp(
                request.ConcurrencyStamp,
                entity.ConcurrencyStamp,
                "company metadata value");
        }

        entity.ValueJson = valueJson;
        entity.ValueType = definition.ValueType;
        entity.UpdatedByUserId = currentUser.UserId;
        entity.UpdatedAtUtc = now;
        entity.ConcurrencyStamp = NewConcurrencyStamp();

        await db.SaveChangesAsync(cancellationToken);
        var resolved = Resolve(request.CompanyId, definition, entity);
        await WriteAuditAsync(company, definition, previous, resolved, wasCleared: false, cancellationToken);

        return resolved;
    }

    public async Task<FoundationResolvedCompanyMetadata?> ClearCompanyMetadataValueAsync(
        Guid companyId,
        string appId,
        string key,
        string? concurrencyStamp,
        CancellationToken cancellationToken = default)
    {
        RequireCompanyId(companyId);
        var definition = GetDefinition(appId, key);
        RequireEditableDefinition(definition);
        var company = await GetCompanyAsync(companyId, cancellationToken);
        if (company is null)
        {
            return null;
        }

        RequireEditableCompany(company);
        var entity = await db.CompanyMetadataValues.FirstOrDefaultAsync(
            item =>
                item.CompanyId == companyId &&
                item.AppId == definition.AppId &&
                item.Key == definition.Key,
            cancellationToken);

        if (entity is null)
        {
            if (definition.IsRequired && string.IsNullOrWhiteSpace(definition.DefaultValueJson))
            {
                throw ValidationProblem(
                    $"Company metadata '{definition.AppId}.{definition.Key}' is required and has no default value.");
            }

            return Resolve(companyId, definition, null);
        }

        if (definition.IsRequired && string.IsNullOrWhiteSpace(definition.DefaultValueJson))
        {
            throw ValidationProblem(
                $"Company metadata '{definition.AppId}.{definition.Key}' is required and cannot be cleared because it has no default value.");
        }

        RequireMatchingConcurrencyStamp(
            concurrencyStamp,
            entity.ConcurrencyStamp,
            "company metadata value");

        var previous = Resolve(companyId, definition, entity);
        db.CompanyMetadataValues.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        var resolved = Resolve(companyId, definition, null);
        await WriteAuditAsync(company, definition, previous, resolved, wasCleared: true, cancellationToken);

        return resolved;
    }

    private FoundationCompanyMetadataDefinition GetDefinition(string appId, string key)
    {
        var definition = definitions.Find(appId, key);
        if (definition is null)
        {
            throw new FoundationProblemException(
                StatusCodes.Status404NotFound,
                "Company metadata definition not found",
                $"Foundation company metadata definition '{appId}.{key}' was not found.",
                "https://foundation.dotnet/problems/company-metadata-definition-not-found");
        }

        return definition;
    }

    private static FoundationResolvedCompanyMetadata Resolve(
        Guid companyId,
        FoundationCompanyMetadataDefinition definition,
        FoundationCompanyMetadataValueEntity? value)
    {
        if (value is not null)
        {
            if (value.ValueType != definition.ValueType)
            {
                throw ValidationProblem(
                    $"Stored company metadata '{definition.AppId}.{definition.Key}' has value type '{value.ValueType}' but definition expects '{definition.ValueType}'.");
            }

            FoundationCompanyMetadataValueValidator.ValidateForRequest(definition, value.ValueJson);
            return new FoundationResolvedCompanyMetadata(
                definition,
                companyId,
                value.ValueJson,
                FoundationCompanyMetadataValueSource.ExplicitCompanyValue,
                value.ValueJson,
                value.Id,
                value.UpdatedByUserId,
                value.CreatedAtUtc,
                value.UpdatedAtUtc,
                value.ConcurrencyStamp);
        }

        if (!string.IsNullOrWhiteSpace(definition.DefaultValueJson))
        {
            return new FoundationResolvedCompanyMetadata(
                definition,
                companyId,
                definition.DefaultValueJson,
                FoundationCompanyMetadataValueSource.DefinitionDefault,
                null,
                null,
                null,
                null,
                null,
                null);
        }

        return new FoundationResolvedCompanyMetadata(
            definition,
            companyId,
            null,
            FoundationCompanyMetadataValueSource.Unavailable,
            null,
            null,
            null,
            null,
            null,
            null);
    }

    private async Task<FoundationCompany?> GetCompanyAsync(
        Guid companyId,
        CancellationToken cancellationToken) =>
        await db.Companies
            .FirstOrDefaultAsync(company => company.Id == companyId, cancellationToken);

    private static void RequireEditableDefinition(FoundationCompanyMetadataDefinition definition)
    {
        if (!definition.IsEditableInAdmin)
        {
            throw ValidationProblem(
                $"Company metadata '{definition.AppId}.{definition.Key}' is not editable through admin APIs.");
        }

        if (definition.IsSensitive)
        {
            throw ValidationProblem(
                $"Company metadata '{definition.AppId}.{definition.Key}' is sensitive and cannot be edited through v0 admin APIs.");
        }
    }

    private static void RequireEditableCompany(FoundationCompany company)
    {
        RequireReadableCompanyMetadataTarget(company);

        if (company.IsDeleted)
        {
            throw ValidationProblem(
                $"Company '{GetCompanyDisplayName(company)}' is deleted and cannot be edited.");
        }

        if (!company.IsActive)
        {
            throw ValidationProblem(
                $"Company '{GetCompanyDisplayName(company)}' is not active and cannot be edited.");
        }
    }

    private static void RequireReadableCompanyMetadataTarget(FoundationCompany company)
    {
        if (company.Kind == FoundationCompanyNodeKind.Group)
        {
            throw ValidationProblem(
                $"Group node '{GetCompanyDisplayName(company)}' does not expose company metadata.");
        }
    }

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
        FoundationCompany company,
        FoundationCompanyMetadataDefinition definition,
        FoundationResolvedCompanyMetadata previous,
        FoundationResolvedCompanyMetadata resolved,
        bool wasCleared,
        CancellationToken cancellationToken) =>
        auditWriter.WriteAsync(
            new FoundationIdentityAuditEventWriteModel
            {
                EventType = MetadataChangedEventType,
                Outcome = "Success",
                TargetType = "Company",
                TargetId = company.Id.ToString(),
                TargetDisplayName = GetCompanyDisplayName(company),
                MetadataJson = JsonSerializer.Serialize(
                    new
                    {
                        definition.AppId,
                        definition.Key,
                        definition.DisplayName,
                        ValueType = definition.ValueType.ToString(),
                        PreviousValueJson = previous.EffectiveValueJson,
                        NewValueJson = resolved.EffectiveValueJson,
                        PreviousSource = previous.Source.ToString(),
                        NewSource = resolved.Source.ToString(),
                        WasCleared = wasCleared,
                        DefinitionSchemaVersion = definition.SchemaVersion
                    },
                    AuditMetadataJsonOptions)
            },
            cancellationToken);

    private static string NewConcurrencyStamp() => Guid.NewGuid().ToString("N");

    private static void RequireCompanyId(Guid companyId)
    {
        if (companyId == Guid.Empty)
        {
            throw ValidationProblem("Company id must not be empty.");
        }
    }

    private static string NormalizeRequired(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw ValidationProblem($"{name} is required.");
        }

        return value.Trim();
    }

    private static string GetCompanyDisplayName(FoundationCompany company) =>
        string.IsNullOrWhiteSpace(company.DisplayName) ? company.Name : company.DisplayName;

    private static FoundationProblemException ValidationProblem(string detail) =>
        new(
            StatusCodes.Status422UnprocessableEntity,
            "Company metadata validation failed",
            detail,
            "https://foundation.dotnet/problems/company-metadata-validation");
}
