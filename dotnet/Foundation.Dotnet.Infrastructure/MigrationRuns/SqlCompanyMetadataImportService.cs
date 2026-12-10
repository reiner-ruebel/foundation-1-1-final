using Foundation.Dotnet.Application.CompanyMetadata;
using Foundation.Dotnet.Application.Exceptions;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.MigrationRuns;
using Foundation.Dotnet.Infrastructure.CompanyMetadata;
using Foundation.Dotnet.Infrastructure.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// Run-scoped target-domain metadata import. It resolves only same-run company
/// hierarchy crosswalks and commits a complete metadata batch with private
/// durable replay evidence in one transaction.
/// </summary>
public sealed class SqlCompanyMetadataImportService(
    FoundationDbContext db,
    IFoundationCompanyMetadataDefinitionRegistry definitions)
    : ICompanyMetadataImportService
{
    internal const string CompanyMetadataEntityKind = "FoundationCompanyMetadata";
    private const int MaxValueCount = 512;
    private const int MaxOpaqueValueLength = 256;
    private const int MaxAppIdLength = 128;
    private const int MaxKeyLength = 256;
    private const int MaxValueJsonLength = 65_536;

    public async Task<CompanyMetadataImportResult> ImportAsync(
        ImportCompanyMetadataRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(request);

        // Durable history is checked before the active-run guard so an exact
        // replay remains verifiable after the run reaches a terminal state.
        var existing = await GetMetadataCrosswalksAsync(normalized.RunId, cancellationToken);
        if (existing.Count != 0)
        {
            await ResolveExistingImportAsync(existing, normalized, cancellationToken);
            return ReusedResult(normalized);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        try
        {
            var runWasActive = await db.MigrationRuns
                .Where(run => run.Id == normalized.RunId && run.State == MigrationRunState.Active)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(run => run.UpdatedAtUtc, DateTime.UtcNow),
                    cancellationToken);
            if (runWasActive != 1)
            {
                throw StateConflict();
            }

            // The run update is the first-write arbitration point. Recheck
            // durable history after acquiring it so a losing writer cannot
            // append a second batch.
            existing = await GetMetadataCrosswalksAsync(normalized.RunId, cancellationToken);
            if (existing.Count != 0)
            {
                await ResolveExistingImportAsync(existing, normalized, cancellationToken);
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return ReusedResult(normalized);
            }

            var companiesByReference = await ResolveCompaniesAsync(normalized, cancellationToken);
            await EnsureNoTargetCollisionAsync(normalized, companiesByReference, cancellationToken);

            var now = DateTime.UtcNow;
            var valueIdsByReference = normalized.Values.ToDictionary(
                value => value.CorrespondenceReference,
                _ => Guid.NewGuid(),
                StringComparer.Ordinal);
            var values = normalized.Values.Select(value => new FoundationCompanyMetadataValueEntity
            {
                Id = valueIdsByReference[value.CorrespondenceReference],
                CompanyId = companiesByReference[value.CompanyCorrespondenceReference].Id,
                AppId = value.AppId,
                Key = value.Key,
                ValueJson = value.ValueJson,
                ValueType = value.ExpectedValueType,
                UpdatedByUserId = null,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                ConcurrencyStamp = Guid.NewGuid().ToString("N")
            }).ToArray();
            db.CompanyMetadataValues.AddRange(values);

            var crosswalks = normalized.Values.Select(value => new MigrationCrosswalk
            {
                Id = Guid.NewGuid(),
                MigrationRunId = normalized.RunId,
                EntityKind = CompanyMetadataEntityKind,
                OpaqueReference = value.CorrespondenceReference,
                CounterpartReference = valueIdsByReference[value.CorrespondenceReference].ToString("N"),
                IntentFingerprint = value.IntentFingerprint,
                CreatedAtUtc = now
            }).ToArray();
            db.MigrationCrosswalks.AddRange(crosswalks);
            await db.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return new CompanyMetadataImportResult(values.Length, crosswalks.Length);
        }
        catch (CompanyMetadataImportConflictException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();

            existing = await GetMetadataCrosswalksAsync(normalized.RunId, cancellationToken);
            if (existing.Count != 0)
            {
                await ResolveExistingImportAsync(existing, normalized, cancellationToken);
                return ReusedResult(normalized);
            }

            throw DurableStateConflict();
        }
    }

    private async Task<IReadOnlyList<MigrationCrosswalk>> GetMetadataCrosswalksAsync(
        Guid runId,
        CancellationToken cancellationToken) =>
        await db.MigrationCrosswalks
            .AsNoTracking()
            .Where(crosswalk =>
                crosswalk.MigrationRunId == runId &&
                crosswalk.EntityKind == CompanyMetadataEntityKind)
            .ToListAsync(cancellationToken);

    private async Task<IReadOnlyDictionary<string, FoundationCompany>> ResolveCompaniesAsync(
        NormalizedRequest request,
        CancellationToken cancellationToken)
    {
        var references = request.Values
            .Select(value => value.CompanyCorrespondenceReference)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var crosswalks = await db.MigrationCrosswalks
            .AsNoTracking()
            .Where(crosswalk =>
                crosswalk.MigrationRunId == request.RunId &&
                crosswalk.EntityKind == SqlCompanyHierarchyImportService.CompanyHierarchyEntityKind &&
                references.Contains(crosswalk.OpaqueReference))
            .ToListAsync(cancellationToken);
        var crosswalksByReference = crosswalks
            .GroupBy(crosswalk => crosswalk.OpaqueReference, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var companyIdsByReference = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var reference in references)
        {
            if (!crosswalksByReference.TryGetValue(reference, out var matches) ||
                matches.Length != 1 ||
                !Guid.TryParseExact(matches[0].CounterpartReference, "N", out var companyId) ||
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

    private async Task EnsureNoTargetCollisionAsync(
        NormalizedRequest request,
        IReadOnlyDictionary<string, FoundationCompany> companiesByReference,
        CancellationToken cancellationToken)
    {
        var companyIds = companiesByReference.Values.Select(company => company.Id).Distinct().ToArray();
        var appIds = request.Values.Select(value => value.AppId).Distinct(StringComparer.Ordinal).ToArray();
        var keys = request.Values.Select(value => value.Key).Distinct(StringComparer.Ordinal).ToArray();
        var candidates = await db.CompanyMetadataValues
            .AsNoTracking()
            .Where(value =>
                companyIds.Contains(value.CompanyId) &&
                appIds.Contains(value.AppId) &&
                keys.Contains(value.Key))
            .ToListAsync(cancellationToken);
        if (candidates.Any(candidate => request.Values.Any(value =>
                companiesByReference[value.CompanyCorrespondenceReference].Id == candidate.CompanyId &&
                string.Equals(value.AppId, candidate.AppId, StringComparison.Ordinal) &&
                string.Equals(value.Key, candidate.Key, StringComparison.Ordinal))))
        {
            throw DurableStateConflict();
        }
    }

    private async Task ResolveExistingImportAsync(
        IReadOnlyList<MigrationCrosswalk> existing,
        NormalizedRequest request,
        CancellationToken cancellationToken)
    {
        if (existing.Count != request.Values.Count)
        {
            throw DurableStateConflict();
        }

        var existingByReference = existing
            .GroupBy(crosswalk => crosswalk.OpaqueReference, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        if (existingByReference.Count != request.Values.Count || existingByReference.Values.Any(group => group.Length != 1))
        {
            throw DurableStateConflict();
        }

        var valueIdsByReference = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var item in request.Values)
        {
            if (!existingByReference.TryGetValue(item.CorrespondenceReference, out var durable) ||
                !string.Equals(durable[0].IntentFingerprint, item.IntentFingerprint, StringComparison.Ordinal) ||
                !Guid.TryParseExact(durable[0].CounterpartReference, "N", out var valueId) ||
                !valueIdsByReference.TryAdd(item.CorrespondenceReference, valueId))
            {
                throw DurableStateConflict();
            }
        }

        if (valueIdsByReference.Values.Distinct().Count() != request.Values.Count)
        {
            throw DurableStateConflict();
        }

        var companiesByReference = await ResolveCompaniesAsync(request, cancellationToken);
        var valueIds = valueIdsByReference.Values.ToArray();
        var valuesById = (await db.CompanyMetadataValues
            .AsNoTracking()
            .Where(value => valueIds.Contains(value.Id))
            .ToListAsync(cancellationToken))
            .ToDictionary(value => value.Id);
        if (valuesById.Count != request.Values.Count)
        {
            throw DurableStateConflict();
        }

        foreach (var item in request.Values)
        {
            var value = valuesById[valueIdsByReference[item.CorrespondenceReference]];
            if (value.CompanyId != companiesByReference[item.CompanyCorrespondenceReference].Id ||
                !string.Equals(value.AppId, item.AppId, StringComparison.Ordinal) ||
                !string.Equals(value.Key, item.Key, StringComparison.Ordinal) ||
                !string.Equals(value.ValueJson, item.ValueJson, StringComparison.Ordinal) ||
                value.ValueType != item.ExpectedValueType ||
                value.UpdatedByUserId is not null ||
                value.CreatedAtUtc != value.UpdatedAtUtc)
            {
                throw DurableStateConflict();
            }
        }
    }

    private NormalizedRequest Normalize(ImportCompanyMetadataRequest request)
    {
        if (request is null || request.RunId == Guid.Empty || request.Values is null)
        {
            throw InvalidRequest();
        }

        var items = request.Values.ToArray();
        if (items.Length == 0 || items.Length > MaxValueCount)
        {
            throw InvalidRequest();
        }

        var requestFingerprint = NormalizeRequired(request.RequestFingerprint, MaxOpaqueValueLength);
        var values = items.Select(item => NormalizeItem(item, requestFingerprint)).ToArray();
        if (values.Select(value => value.CorrespondenceReference).Distinct(StringComparer.Ordinal).Count() != values.Length ||
            values.Select(value => (value.CompanyCorrespondenceReference, value.AppId, value.Key)).Distinct().Count() != values.Length)
        {
            throw InvalidRequest();
        }

        return new NormalizedRequest(request.RunId, values);
    }

    private NormalizedValue NormalizeItem(ImportCompanyMetadataItem? item, string requestFingerprint)
    {
        if (item is null)
        {
            throw InvalidRequest();
        }

        var correspondenceReference = NormalizeRequired(item.CorrespondenceReference, MaxOpaqueValueLength);
        var companyCorrespondenceReference = NormalizeRequired(item.CompanyCorrespondenceReference, MaxOpaqueValueLength);
        var appId = NormalizeRequired(item.AppId, MaxAppIdLength);
        var key = NormalizeRequired(item.Key, MaxKeyLength);
        var valueJson = NormalizeRequired(item.ValueJson, MaxValueJsonLength);
        var definition = definitions.Find(appId, key);
        if (definition is null ||
            definition.IsSensitive ||
            !definition.IsEditableInAdmin ||
            item.ExpectedValueType is null ||
            definition.ValueType != item.ExpectedValueType.Value)
        {
            throw InvalidRequest();
        }

        try
        {
            valueJson = FoundationCompanyMetadataValueValidator.ValidateForRequest(definition, valueJson);
        }
        catch (FoundationProblemException)
        {
            throw InvalidRequest();
        }

        var normalized = new NormalizedValue(
            correspondenceReference,
            companyCorrespondenceReference,
            definition.AppId,
            definition.Key,
            valueJson,
            definition.ValueType,
            string.Empty);
        return normalized with { IntentFingerprint = CreateItemFingerprint(requestFingerprint, normalized) };
    }

    private static string NormalizeRequired(string? value, int maximumLength)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > maximumLength)
        {
            throw InvalidRequest();
        }

        return normalized;
    }

    private static string CreateItemFingerprint(string requestFingerprint, NormalizedValue item)
    {
        var builder = new StringBuilder();
        AppendValue(builder, requestFingerprint);
        AppendValue(builder, CompanyMetadataEntityKind);
        AppendValue(builder, item.CorrespondenceReference);
        AppendValue(builder, item.CompanyCorrespondenceReference);
        AppendValue(builder, item.AppId);
        AppendValue(builder, item.Key);
        AppendValue(builder, item.ValueJson);
        AppendValue(builder, ((int)item.ExpectedValueType).ToString(CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    private static void AppendValue(StringBuilder builder, string? value)
    {
        var content = value ?? string.Empty;
        builder.Append(content.Length).Append(':').Append(content).Append('|');
    }

    private static CompanyMetadataImportResult ReusedResult(NormalizedRequest request) =>
        new(request.Values.Count, request.Values.Count, ReusedExisting: true);

    private static CompanyMetadataImportValidationException InvalidRequest() =>
        new("Company metadata import request is invalid.");

    private static CompanyMetadataImportConflictException DurableStateConflict() =>
        new("Company metadata import conflicts with durable state.");

    private static CompanyMetadataImportStateConflictException StateConflict() =>
        new("Migration run does not permit company metadata import.");

    private sealed record NormalizedRequest(Guid RunId, IReadOnlyList<NormalizedValue> Values);

    private sealed record NormalizedValue(
        string CorrespondenceReference,
        string CompanyCorrespondenceReference,
        string AppId,
        string Key,
        string ValueJson,
        FoundationCompanyMetadataValueType ExpectedValueType,
        string IntentFingerprint);
}
