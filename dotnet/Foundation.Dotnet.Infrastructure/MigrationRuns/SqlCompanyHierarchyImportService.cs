using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.MigrationRuns;
using Foundation.Dotnet.Infrastructure.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace Foundation.Dotnet.Infrastructure.MigrationRuns;

/// <summary>
/// Target-domain companion to the generic migration-run core. It accepts only
/// complete, caller-owned company hierarchies and commits company rows and
/// their crosswalk rows as one transaction.
/// </summary>
public sealed class SqlCompanyHierarchyImportService(FoundationDbContext db) : ICompanyHierarchyImportService
{
    internal const string CompanyHierarchyEntityKind = "FoundationCompanyHierarchy";
    private const int MaxCompanyCount = 512;
    private const int MaxOpaqueValueLength = 256;
    private const int MaxCompanyNameLength = 256;
    private const int MaxExternalCodeLength = 128;

    public async Task<CompanyHierarchyImportResult> ImportAsync(
        ImportCompanyHierarchyRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(request);

        // Durable history is considered before the active-run guard so an
        // exact retry remains safely reusable after a later terminal state.
        var existing = await GetCompanyHierarchyCrosswalksAsync(normalized.RunId, cancellationToken);
        if (existing.Count != 0)
        {
            await ResolveExistingImportAsync(existing, normalized, cancellationToken);
            return ReusedResult(normalized);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // This conditional update is the run-state arbitration point. It
            // keeps the run active through the target and crosswalk writes.
            var runWasActive = await db.MigrationRuns
                .Where(run => run.Id == normalized.RunId && run.State == MigrationRunState.Active)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(run => run.UpdatedAtUtc, DateTime.UtcNow),
                    cancellationToken);
            if (runWasActive != 1)
            {
                throw new CompanyHierarchyImportStateConflictException(
                    "Migration run does not permit company hierarchy import.");
            }

            // The conditional run update serializes first-time writers. The
            // durable history must be resolved again after that arbitration
            // point, otherwise a request that lost the race could append a
            // disjoint hierarchy batch.
            existing = await GetCompanyHierarchyCrosswalksAsync(normalized.RunId, cancellationToken);
            if (existing.Count != 0)
            {
                await ResolveExistingImportAsync(existing, normalized, cancellationToken);
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return ReusedResult(normalized);
            }

            await EnsureNoTargetNameCollisionAsync(normalized, cancellationToken);

            var companyIdsByKey = normalized.Companies.ToDictionary(item => item.CompanyKey, _ => Guid.NewGuid(), StringComparer.Ordinal);
            var now = DateTime.UtcNow;
            var companies = normalized.Companies
                .Select(item => new FoundationCompany
                {
                    Id = companyIdsByKey[item.CompanyKey],
                    Name = item.Name,
                    DisplayName = item.DisplayName,
                    ExternalCode = item.ExternalCode,
                    Kind = item.Kind,
                    ParentCompanyId = item.ParentCompanyKey is null ? null : companyIdsByKey[item.ParentCompanyKey],
                    IsActive = item.IsActive,
                    IsDeleted = false,
                    ConcurrencyStamp = Guid.NewGuid().ToString("N"),
                    CreatedAtUtc = now
                })
                .ToArray();

            db.Companies.AddRange(companies);
            await db.SaveChangesAsync(cancellationToken);

            var crosswalks = normalized.Companies
                .Select(item => new MigrationCrosswalk
                {
                    Id = Guid.NewGuid(),
                    MigrationRunId = normalized.RunId,
                    EntityKind = CompanyHierarchyEntityKind,
                    OpaqueReference = item.CorrespondenceReference,
                    CounterpartReference = companyIdsByKey[item.CompanyKey].ToString("N"),
                    IntentFingerprint = item.IntentFingerprint,
                    CreatedAtUtc = now
                })
                .ToArray();
            db.MigrationCrosswalks.AddRange(crosswalks);
            await db.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return new CompanyHierarchyImportResult(companies.Length, crosswalks.Length);
        }
        catch (CompanyHierarchyImportConflictException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();

            // A competing equivalent transaction is the only safe durable
            // replay result. Any other unique-key failure is intentionally
            // surfaced as a generic conflict without caller-owned values.
            existing = await GetCompanyHierarchyCrosswalksAsync(normalized.RunId, cancellationToken);
            if (existing.Count != 0)
            {
                await ResolveExistingImportAsync(existing, normalized, cancellationToken);
                return ReusedResult(normalized);
            }

            throw new CompanyHierarchyImportConflictException(
                "Company hierarchy import conflicts with durable state.");
        }
    }

    private async Task<IReadOnlyList<MigrationCrosswalk>> GetCompanyHierarchyCrosswalksAsync(
        Guid runId,
        CancellationToken cancellationToken) =>
        await db.MigrationCrosswalks
            .AsNoTracking()
            .Where(crosswalk =>
                crosswalk.MigrationRunId == runId &&
                crosswalk.EntityKind == CompanyHierarchyEntityKind)
            .ToListAsync(cancellationToken);

    private async Task EnsureNoTargetNameCollisionAsync(
        NormalizedRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedNames = request.Companies
            .Select(item => item.Name.ToUpperInvariant())
            .ToArray();
        var collisionExists = await db.Companies
            .AsNoTracking()
            .AnyAsync(
                company => normalizedNames.Contains(company.Name.ToUpper()),
                cancellationToken);
        if (collisionExists)
        {
            throw new CompanyHierarchyImportConflictException(
                "Company hierarchy import conflicts with durable state.");
        }
    }

    private async Task ResolveExistingImportAsync(
        IReadOnlyList<MigrationCrosswalk> existing,
        NormalizedRequest request,
        CancellationToken cancellationToken)
    {
        if (existing.Count != request.Companies.Count)
        {
            throw DurableStateConflict();
        }

        var existingByReference = existing.ToDictionary(item => item.OpaqueReference, StringComparer.Ordinal);
        var companyIdsByKey = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var item in request.Companies)
        {
            if (!existingByReference.TryGetValue(item.CorrespondenceReference, out var durable) ||
                !string.Equals(durable.IntentFingerprint, item.IntentFingerprint, StringComparison.Ordinal))
            {
                throw DurableStateConflict();
            }

            if (!Guid.TryParseExact(durable.CounterpartReference, "N", out var companyId) ||
                !companyIdsByKey.TryAdd(item.CompanyKey, companyId))
            {
                throw DurableStateConflict();
            }
        }

        if (companyIdsByKey.Values.Distinct().Count() != request.Companies.Count)
        {
            throw DurableStateConflict();
        }

        var companyIds = companyIdsByKey.Values.ToArray();
        var companiesById = (await db.Companies
            .AsNoTracking()
            .Where(company => companyIds.Contains(company.Id))
            .ToListAsync(cancellationToken))
            .ToDictionary(company => company.Id);
        if (companiesById.Count != request.Companies.Count)
        {
            throw DurableStateConflict();
        }

        foreach (var item in request.Companies)
        {
            var companyId = companyIdsByKey[item.CompanyKey];
            var company = companiesById[companyId];
            var expectedParentCompanyId = item.ParentCompanyKey is null
                ? (Guid?)null
                : companyIdsByKey[item.ParentCompanyKey];
            if (company.IsDeleted ||
                !string.Equals(company.Name, item.Name, StringComparison.Ordinal) ||
                !string.Equals(company.DisplayName, item.DisplayName, StringComparison.Ordinal) ||
                !string.Equals(company.ExternalCode, item.ExternalCode, StringComparison.Ordinal) ||
                company.Kind != item.Kind ||
                company.IsActive != item.IsActive ||
                company.ParentCompanyId != expectedParentCompanyId)
            {
                throw DurableStateConflict();
            }
        }
    }

    private static NormalizedRequest Normalize(ImportCompanyHierarchyRequest request)
    {
        if (request is null || request.RunId == Guid.Empty || request.Companies is null)
        {
            throw InvalidRequest();
        }

        var items = request.Companies.ToArray();
        if (items.Length == 0 || items.Length > MaxCompanyCount)
        {
            throw InvalidRequest();
        }

        var requestFingerprint = NormalizeRequired(request.RequestFingerprint, MaxOpaqueValueLength);
        var companies = items.Select(item => NormalizeItem(item, requestFingerprint)).ToArray();

        if (companies.Select(item => item.CorrespondenceReference).Distinct(StringComparer.Ordinal).Count() != companies.Length ||
            companies.Select(item => item.CompanyKey).Distinct(StringComparer.Ordinal).Count() != companies.Length ||
            companies.Select(item => item.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != companies.Length)
        {
            throw InvalidRequest();
        }

        var itemsByKey = companies.ToDictionary(item => item.CompanyKey, StringComparer.Ordinal);
        foreach (var company in companies)
        {
            if (company.ParentCompanyKey is null)
            {
                continue;
            }

            if (!itemsByKey.TryGetValue(company.ParentCompanyKey, out var parent) || !parent.IsActive)
            {
                throw InvalidRequest();
            }
        }

        ValidateAcyclicParentGraph(itemsByKey);
        return new NormalizedRequest(request.RunId, companies);
    }

    private static NormalizedCompany NormalizeItem(ImportCompanyHierarchyItem? item, string requestFingerprint)
    {
        if (item is null || item.Kind is not FoundationCompanyNodeKind.Company and not FoundationCompanyNodeKind.Group)
        {
            throw InvalidRequest();
        }

        var correspondenceReference = NormalizeRequired(item.CorrespondenceReference, MaxOpaqueValueLength);
        var companyKey = NormalizeRequired(item.CompanyKey, MaxOpaqueValueLength);
        var parentCompanyKey = NormalizeOptional(item.ParentCompanyKey, MaxOpaqueValueLength);
        var name = NormalizeRequired(item.Name, MaxCompanyNameLength);
        var displayName = NormalizeOptional(item.DisplayName, MaxCompanyNameLength);
        var externalCode = NormalizeOptional(item.ExternalCode, MaxExternalCodeLength);
        var normalized = new NormalizedCompany(
            correspondenceReference,
            companyKey,
            parentCompanyKey,
            name,
            displayName,
            externalCode,
            item.Kind,
            item.IsActive,
            string.Empty);

        return normalized with { IntentFingerprint = CreateItemFingerprint(requestFingerprint, normalized) };
    }

    private static void ValidateAcyclicParentGraph(IReadOnlyDictionary<string, NormalizedCompany> itemsByKey)
    {
        var visitStates = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in itemsByKey.Keys)
        {
            Visit(key);
        }

        return;

        void Visit(string key)
        {
            if (visitStates.TryGetValue(key, out var state))
            {
                if (state == 1)
                {
                    throw InvalidRequest();
                }

                if (state == 2)
                {
                    return;
                }
            }

            visitStates[key] = 1;
            var parentKey = itemsByKey[key].ParentCompanyKey;
            if (parentKey is not null)
            {
                Visit(parentKey);
            }

            visitStates[key] = 2;
        }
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

    private static string? NormalizeOptional(string? value, int maximumLength)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        return normalized.Length <= maximumLength ? normalized : throw InvalidRequest();
    }

    private static string CreateItemFingerprint(string requestFingerprint, NormalizedCompany item)
    {
        var builder = new StringBuilder();
        AppendValue(builder, requestFingerprint);
        AppendValue(builder, CompanyHierarchyEntityKind);
        AppendValue(builder, item.CorrespondenceReference);
        AppendValue(builder, item.CompanyKey);
        AppendValue(builder, item.ParentCompanyKey);
        AppendValue(builder, item.Name);
        AppendValue(builder, item.DisplayName);
        AppendValue(builder, item.ExternalCode);
        AppendValue(builder, ((int)item.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture));
        AppendValue(builder, item.IsActive ? "1" : "0");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    private static void AppendValue(StringBuilder builder, string? value)
    {
        var content = value ?? string.Empty;
        builder.Append(content.Length).Append(':').Append(content).Append('|');
    }

    private static CompanyHierarchyImportResult ReusedResult(NormalizedRequest request) =>
        new(request.Companies.Count, request.Companies.Count, ReusedExisting: true);

    private static CompanyHierarchyImportConflictException DurableStateConflict() =>
        new("Company hierarchy import conflicts with durable state.");

    private static CompanyHierarchyImportValidationException InvalidRequest() =>
        new("Company hierarchy import request is invalid.");

    private sealed record NormalizedRequest(Guid RunId, IReadOnlyList<NormalizedCompany> Companies);

    private sealed record NormalizedCompany(
        string CorrespondenceReference,
        string CompanyKey,
        string? ParentCompanyKey,
        string Name,
        string? DisplayName,
        string? ExternalCode,
        FoundationCompanyNodeKind Kind,
        bool IsActive,
        string IntentFingerprint);
}
