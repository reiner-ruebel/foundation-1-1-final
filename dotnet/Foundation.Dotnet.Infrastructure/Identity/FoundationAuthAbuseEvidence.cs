using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class FoundationAuthAbuseEvidence
{
    public Guid Id { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public FoundationAuthAbuseEvidenceKind Kind { get; set; }

    public string AuthPhase { get; set; } = string.Empty;

    public bool? KnownUser { get; set; }

    public string? AccountCohortToken { get; set; }

    public string? SourceCohortToken { get; set; }

    public DateTime WindowStartedAtUtc { get; set; }

    public DateTime WindowEndsAtUtc { get; set; }

    public int ObservationCount { get; set; }

    public int DistinctUnknownAccountCount { get; set; }

    public string Classifier { get; set; } = string.Empty;

    /// <summary>
    /// Bounded classifier state containing only versioned HMAC cohort tokens. It is never
    /// returned by the report projection.
    /// </summary>
    public string? ClassifierMetadataJson { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}

public sealed class FoundationAuthAbuseEvidenceService(
    FoundationDbContext db,
    IOptions<FoundationIdentityOptions> identityOptions,
    IEnumerable<IFoundationAuthAbuseEvidenceScannerObserver> scannerObservers,
    TimeProvider timeProvider,
    ILogger<FoundationAuthAbuseEvidenceService> logger) :
    IFoundationAuthAbuseEvidenceService,
    IFoundationAuthAbuseEvidenceMaintenanceService,
    IFoundationAuthAbuseEvidenceQueryService
{
    private const string AccountCooldownClassifier = "foundation.auth-abuse.account-cooldown.v1";
    private const string UnknownAccountSourceScannerClassifier = "foundation.auth-abuse.unknown-account-source-scanner.v1";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task ObserveFailureAsync(
        FoundationAuthAbuseEvidenceObservation observation,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetConfiguration(out var configuration))
        {
            return;
        }

        try
        {
            var now = UtcNow();
            var accountToken = CohortToken(configuration, "account", observation.AccountKey);
            var sourceToken = CohortToken(configuration, "source", observation.DirectSourceAddress);
            FoundationAuthAbuseScannerSignal? scannerSignal = null;

            if (!observation.KnownUser &&
                observation.Phase == FoundationAuthAbusePhase.PasswordLogin &&
                accountToken is not null &&
                sourceToken is not null)
            {
                scannerSignal = await ObserveUnknownAccountScannerAsync(
                    configuration,
                    sourceToken,
                    accountToken,
                    observation.Phase,
                    now,
                    cancellationToken);
            }

            if (observation.GuardDecision?.IsBlocked == true)
            {
                await ObserveBlockStartAsync(
                    configuration,
                    accountToken,
                    sourceToken,
                    observation.Phase,
                    observation.KnownUser,
                    observation.GuardDecision,
                    now,
                    cancellationToken);
            }

            if (db.ChangeTracker.HasChanges())
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            if (scannerSignal is not null)
            {
                await NotifyScannerObserversAsync(scannerSignal, cancellationToken);
            }
        }
        catch (Exception exception)
        {
            // Evidence is explicitly observational. A missing artifact migration or transient
            // evidence-store failure must never change authentication behavior.
            logger.LogWarning(exception, "Foundation auth-abuse evidence observation failed without affecting authentication.");
            db.ChangeTracker.Clear();
        }
    }

    public async Task ObserveBlockedAsync(
        FoundationAuthAbuseEvidenceObservation observation,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetConfiguration(out var configuration) || observation.GuardDecision?.IsBlocked != true)
        {
            return;
        }

        try
        {
            var now = UtcNow();
            var accountToken = CohortToken(configuration, "account", observation.AccountKey);
            var sourceToken = CohortToken(configuration, "source", observation.DirectSourceAddress);
            var subjectQuery = SubjectQuery(accountToken, sourceToken, observation.Phase);
            if (subjectQuery is null)
            {
                return;
            }

            var latest = await subjectQuery
                .OrderByDescending(item => item.OccurredAtUtc)
                .FirstOrDefaultAsync(cancellationToken);
            if (latest is null || latest.Kind == FoundationAuthAbuseEvidenceKind.Recovery)
            {
                AddBlockEvidence(
                    configuration,
                    FoundationAuthAbuseEvidenceKind.BlockStart,
                    accountToken,
                    sourceToken,
                    observation.Phase,
                    observation.KnownUser,
                    observation.GuardDecision,
                    now);
            }
            else if (latest.OccurredAtUtc <= now.AddMinutes(-configuration.PeriodicAggregateIntervalMinutes))
            {
                AddBlockEvidence(
                    configuration,
                    FoundationAuthAbuseEvidenceKind.BlockAggregate,
                    accountToken,
                    sourceToken,
                    observation.Phase,
                    observation.KnownUser,
                    observation.GuardDecision,
                    now);
            }

            if (db.ChangeTracker.HasChanges())
            {
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Foundation auth-abuse blocked observation failed without affecting authentication.");
            db.ChangeTracker.Clear();
        }
    }

    public async Task ObserveSuccessAsync(
        FoundationAuthAbuseEvidenceObservation observation,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetConfiguration(out var configuration))
        {
            return;
        }

        try
        {
            var now = UtcNow();
            var accountToken = CohortToken(configuration, "account", observation.AccountKey);
            var sourceToken = CohortToken(configuration, "source", observation.DirectSourceAddress);
            var subjectQuery = SubjectQuery(accountToken, sourceToken, observation.Phase);
            if (subjectQuery is null)
            {
                return;
            }

            var latest = await subjectQuery
                .OrderByDescending(item => item.OccurredAtUtc)
                .FirstOrDefaultAsync(cancellationToken);
            if (latest is not null &&
                latest.Kind is FoundationAuthAbuseEvidenceKind.BlockStart or FoundationAuthAbuseEvidenceKind.BlockAggregate)
            {
                db.AuthAbuseEvidence.Add(new FoundationAuthAbuseEvidence
                {
                    Id = Guid.NewGuid(),
                    OccurredAtUtc = now,
                    Kind = FoundationAuthAbuseEvidenceKind.Recovery,
                    AuthPhase = PhaseName(observation.Phase),
                    KnownUser = observation.KnownUser,
                    AccountCohortToken = accountToken,
                    SourceCohortToken = sourceToken,
                    WindowStartedAtUtc = latest.WindowStartedAtUtc,
                    WindowEndsAtUtc = now,
                    ObservationCount = 0,
                    DistinctUnknownAccountCount = 0,
                    Classifier = AccountCooldownClassifier,
                    ExpiresAtUtc = ExpiresAt(configuration, now),
                    CreatedAtUtc = now
                });
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Foundation auth-abuse recovery observation failed without affecting authentication.");
            db.ChangeTracker.Clear();
        }
    }

    public async Task<int> PurgeExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = UtcNow();
        // Retention deliberately does not require the collection secret or the collection
        // feature to remain enabled. Disabling collection is often the action that should
        // stop new evidence while still allowing existing evidence to age out.
        var retentionDays = Math.Max(1, identityOptions.Value.AuthAbuseEvidence.RetentionDays);
        var currentRetentionCutoffUtc = now.AddDays(-retentionDays);
        var expired = db.AuthAbuseEvidence.Where(item =>
            item.ExpiresAtUtc <= now || item.OccurredAtUtc <= currentRetentionCutoffUtc);
        if (db.Database.IsRelational())
        {
            return await expired.ExecuteDeleteAsync(cancellationToken);
        }

        var expiredItems = await expired.ToListAsync(cancellationToken);
        if (expiredItems.Count == 0)
        {
            return 0;
        }

        db.AuthAbuseEvidence.RemoveRange(expiredItems);
        await db.SaveChangesAsync(cancellationToken);
        return expiredItems.Count;
    }

    public async Task<FoundationAuthAbuseEvidenceQueryResult> QueryAsync(
        FoundationAuthAbuseEvidenceFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var query = db.AuthAbuseEvidence.AsNoTracking().AsQueryable();
        if (filter.OccurredFromUtc is not null)
        {
            query = query.Where(item => item.OccurredAtUtc >= filter.OccurredFromUtc.Value);
        }

        if (filter.OccurredToUtc is not null)
        {
            query = query.Where(item => item.OccurredAtUtc <= filter.OccurredToUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.EventKind) &&
            Enum.TryParse<FoundationAuthAbuseEvidenceKind>(filter.EventKind, true, out var kind))
        {
            query = query.Where(item => item.Kind == kind);
        }

        if (!string.IsNullOrWhiteSpace(filter.AuthPhase))
        {
            var phase = filter.AuthPhase.Trim();
            query = query.Where(item => item.AuthPhase == phase);
        }

        if (!string.IsNullOrWhiteSpace(filter.Classifier))
        {
            var classifier = filter.Classifier.Trim();
            query = query.Where(item => item.Classifier == classifier);
        }

        if (filter.KnownUser is not null)
        {
            query = query.Where(item => item.KnownUser == filter.KnownUser);
        }

        var rows = await query.ToListAsync(cancellationToken);
        var projections = rows.Select(ToProjection).ToList();
        if (!string.IsNullOrWhiteSpace(filter.CohortAlias))
        {
            var alias = filter.CohortAlias.Trim();
            projections = projections
                .Where(item => item.CohortAlias.Contains(alias, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            projections = projections
                .Where(item =>
                    item.EventKind.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    item.AuthPhase.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    item.Classifier.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                    item.CohortAlias.Contains(search, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var summary = new FoundationAuthAbuseEvidenceSummary(
            projections.Count,
            projections.Count(item => string.Equals(item.EventKind, nameof(FoundationAuthAbuseEvidenceKind.BlockStart), StringComparison.Ordinal)),
            projections.Count(item => string.Equals(item.EventKind, nameof(FoundationAuthAbuseEvidenceKind.ScannerStart), StringComparison.Ordinal)),
            projections.Count(item => string.Equals(item.RecoveryState, "Recovered", StringComparison.Ordinal)),
            projections.Select(item => item.CohortAlias).Distinct(StringComparer.Ordinal).Count());
        var sorted = ApplySort(projections, filter.SortBy, filter.SortDescending);
        var skip = Math.Max(0, filter.Skip);
        var take = Math.Clamp(filter.Take, 1, 1000);

        return new FoundationAuthAbuseEvidenceQueryResult(
            sorted.Skip(skip).Take(take).ToList(),
            projections.Count,
            summary);
    }

    private async Task<FoundationAuthAbuseScannerSignal?> ObserveUnknownAccountScannerAsync(
        EvidenceConfiguration configuration,
        string sourceToken,
        string accountToken,
        FoundationAuthAbusePhase phase,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var phaseName = PhaseName(phase);
        var windowSeconds = configuration.ScannerWindowSeconds;
        var aggregate = await db.AuthAbuseEvidence
            .Where(item => item.Kind == FoundationAuthAbuseEvidenceKind.ScannerAggregate &&
                           item.Classifier == UnknownAccountSourceScannerClassifier &&
                           item.SourceCohortToken == sourceToken &&
                           item.AuthPhase == phaseName &&
                           item.WindowEndsAtUtc > now)
            .OrderByDescending(item => item.WindowStartedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (aggregate is null)
        {
            aggregate = new FoundationAuthAbuseEvidence
            {
                Id = Guid.NewGuid(),
                OccurredAtUtc = now,
                Kind = FoundationAuthAbuseEvidenceKind.ScannerAggregate,
                AuthPhase = phaseName,
                KnownUser = false,
                SourceCohortToken = sourceToken,
                WindowStartedAtUtc = now,
                WindowEndsAtUtc = now.AddSeconds(windowSeconds),
                ObservationCount = 0,
                DistinctUnknownAccountCount = 0,
                Classifier = UnknownAccountSourceScannerClassifier,
                ExpiresAtUtc = ExpiresAt(configuration, now),
                CreatedAtUtc = now
            };
            db.AuthAbuseEvidence.Add(aggregate);
        }

        var state = ScannerAggregateState.Parse(aggregate.ClassifierMetadataJson);
        aggregate.ObservationCount++;
        aggregate.OccurredAtUtc = now;
        aggregate.ExpiresAtUtc = ExpiresAt(configuration, now);
        if (state.AddIfCapacity(accountToken, configuration.ScannerDistinctUnknownAccountThreshold))
        {
            aggregate.DistinctUnknownAccountCount = state.AccountCohortTokens.Count;
            aggregate.ClassifierMetadataJson = state.Serialize();
        }

        if (aggregate.DistinctUnknownAccountCount < configuration.ScannerDistinctUnknownAccountThreshold ||
            await db.AuthAbuseEvidence.AnyAsync(
                item => item.Kind == FoundationAuthAbuseEvidenceKind.ScannerStart &&
                        item.Classifier == UnknownAccountSourceScannerClassifier &&
                        item.SourceCohortToken == sourceToken &&
                        item.AuthPhase == phaseName &&
                        item.WindowStartedAtUtc == aggregate.WindowStartedAtUtc,
                cancellationToken))
        {
            return null;
        }

        var scannerStart = new FoundationAuthAbuseEvidence
        {
            Id = Guid.NewGuid(),
            OccurredAtUtc = now,
            Kind = FoundationAuthAbuseEvidenceKind.ScannerStart,
            AuthPhase = phaseName,
            KnownUser = false,
            SourceCohortToken = sourceToken,
            WindowStartedAtUtc = aggregate.WindowStartedAtUtc,
            WindowEndsAtUtc = aggregate.WindowEndsAtUtc,
            ObservationCount = aggregate.ObservationCount,
            DistinctUnknownAccountCount = aggregate.DistinctUnknownAccountCount,
            Classifier = UnknownAccountSourceScannerClassifier,
            ExpiresAtUtc = ExpiresAt(configuration, now),
            CreatedAtUtc = now
        };
        db.AuthAbuseEvidence.Add(scannerStart);
        return new FoundationAuthAbuseScannerSignal(
            scannerStart.Id,
            scannerStart.OccurredAtUtc,
            scannerStart.AuthPhase,
            scannerStart.ObservationCount,
            scannerStart.DistinctUnknownAccountCount,
            scannerStart.WindowStartedAtUtc,
            scannerStart.WindowEndsAtUtc,
            sourceToken);
    }

    private async Task ObserveBlockStartAsync(
        EvidenceConfiguration configuration,
        string? accountToken,
        string? sourceToken,
        FoundationAuthAbusePhase phase,
        bool knownUser,
        FoundationAuthAbuseDecision decision,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var subjectQuery = SubjectQuery(accountToken, sourceToken, phase);
        if (subjectQuery is null)
        {
            return;
        }

        var alreadyActive = await subjectQuery.AnyAsync(
            item => (item.Kind == FoundationAuthAbuseEvidenceKind.BlockStart ||
                     item.Kind == FoundationAuthAbuseEvidenceKind.BlockAggregate) &&
                    item.WindowEndsAtUtc > now,
            cancellationToken);
        if (!alreadyActive)
        {
            AddBlockEvidence(
                configuration,
                FoundationAuthAbuseEvidenceKind.BlockStart,
                accountToken,
                sourceToken,
                phase,
                knownUser,
                decision,
                now);
        }
    }

    private void AddBlockEvidence(
        EvidenceConfiguration configuration,
        FoundationAuthAbuseEvidenceKind kind,
        string? accountToken,
        string? sourceToken,
        FoundationAuthAbusePhase phase,
        bool knownUser,
        FoundationAuthAbuseDecision decision,
        DateTime now) =>
        db.AuthAbuseEvidence.Add(new FoundationAuthAbuseEvidence
        {
            Id = Guid.NewGuid(),
            OccurredAtUtc = now,
            Kind = kind,
            AuthPhase = PhaseName(phase),
            KnownUser = knownUser,
            AccountCohortToken = accountToken,
            SourceCohortToken = sourceToken,
            WindowStartedAtUtc = now,
            WindowEndsAtUtc = decision.BlockedUntilUtc ?? now,
            ObservationCount = 1,
            DistinctUnknownAccountCount = 0,
            Classifier = AccountCooldownClassifier,
            ExpiresAtUtc = ExpiresAt(configuration, now),
            CreatedAtUtc = now
        });

    private IQueryable<FoundationAuthAbuseEvidence>? SubjectQuery(
        string? accountToken,
        string? sourceToken,
        FoundationAuthAbusePhase phase)
    {
        var phaseName = PhaseName(phase);
        if (accountToken is not null)
        {
            return db.AuthAbuseEvidence.Where(item =>
                item.Classifier == AccountCooldownClassifier &&
                item.AuthPhase == phaseName &&
                item.AccountCohortToken == accountToken);
        }

        if (sourceToken is not null)
        {
            return db.AuthAbuseEvidence.Where(item =>
                item.Classifier == AccountCooldownClassifier &&
                item.AuthPhase == phaseName &&
                item.SourceCohortToken == sourceToken &&
                item.AccountCohortToken == null);
        }

        return null;
    }

    private async Task NotifyScannerObserversAsync(
        FoundationAuthAbuseScannerSignal signal,
        CancellationToken cancellationToken)
    {
        foreach (var observer in scannerObservers)
        {
            try
            {
                await observer.OnScannerStartedAsync(signal, cancellationToken);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Foundation auth-abuse scanner observer failed without affecting authentication.");
            }
        }
    }

    private bool TryGetConfiguration(out EvidenceConfiguration configuration)
    {
        var options = identityOptions.Value.AuthAbuseEvidence;
        var secret = FoundationSecretResolver.Resolve(options.CohortTokenSecret);
        if (!options.Enabled || string.IsNullOrWhiteSpace(secret))
        {
            configuration = default;
            return false;
        }

        configuration = new EvidenceConfiguration(
            secret,
            NormalizeVersion(options.CohortTokenVersion),
            Math.Max(1, options.RetentionDays),
            Math.Max(1, options.ScannerWindowSeconds),
            Math.Max(1, options.ScannerDistinctUnknownAccountThreshold),
            Math.Max(1, options.PeriodicAggregateIntervalMinutes));
        return true;
    }

    private string? CohortToken(EvidenceConfiguration configuration, string purpose, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        var input = Encoding.UTF8.GetBytes($"{configuration.Version}|{purpose}|{normalized}");
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(configuration.Secret));
        return $"{configuration.Version}.{Convert.ToHexString(hmac.ComputeHash(input))}";
    }

    private static FoundationAuthAbuseEvidenceProjection ToProjection(FoundationAuthAbuseEvidence item) =>
        new(
            item.Id,
            item.OccurredAtUtc,
            item.Kind.ToString(),
            item.AuthPhase,
            item.KnownUser,
            CohortAlias(item.SourceCohortToken, item.AccountCohortToken),
            item.WindowStartedAtUtc,
            item.WindowEndsAtUtc,
            item.ObservationCount,
            item.DistinctUnknownAccountCount,
            item.Classifier,
            item.Kind is FoundationAuthAbuseEvidenceKind.Recovery or FoundationAuthAbuseEvidenceKind.ScannerRecovery
                ? "Recovered"
                : "Open");

    private static IEnumerable<FoundationAuthAbuseEvidenceProjection> ApplySort(
        IEnumerable<FoundationAuthAbuseEvidenceProjection> items,
        FoundationAuthAbuseEvidenceSortField sortBy,
        bool descending) =>
        (sortBy, descending) switch
        {
            (FoundationAuthAbuseEvidenceSortField.EventKind, true) => items.OrderByDescending(item => item.EventKind, StringComparer.Ordinal),
            (FoundationAuthAbuseEvidenceSortField.EventKind, false) => items.OrderBy(item => item.EventKind, StringComparer.Ordinal),
            (FoundationAuthAbuseEvidenceSortField.AuthPhase, true) => items.OrderByDescending(item => item.AuthPhase, StringComparer.Ordinal),
            (FoundationAuthAbuseEvidenceSortField.AuthPhase, false) => items.OrderBy(item => item.AuthPhase, StringComparer.Ordinal),
            (FoundationAuthAbuseEvidenceSortField.CohortAlias, true) => items.OrderByDescending(item => item.CohortAlias, StringComparer.Ordinal),
            (FoundationAuthAbuseEvidenceSortField.CohortAlias, false) => items.OrderBy(item => item.CohortAlias, StringComparer.Ordinal),
            (FoundationAuthAbuseEvidenceSortField.ObservationCount, true) => items.OrderByDescending(item => item.ObservationCount),
            (FoundationAuthAbuseEvidenceSortField.ObservationCount, false) => items.OrderBy(item => item.ObservationCount),
            (FoundationAuthAbuseEvidenceSortField.DistinctUnknownAccountCount, true) => items.OrderByDescending(item => item.DistinctUnknownAccountCount),
            (FoundationAuthAbuseEvidenceSortField.DistinctUnknownAccountCount, false) => items.OrderBy(item => item.DistinctUnknownAccountCount),
            (_, false) => items.OrderBy(item => item.OccurredAtUtc),
            _ => items.OrderByDescending(item => item.OccurredAtUtc)
        };

    private static string CohortAlias(string? sourceToken, string? accountToken)
    {
        var token = sourceToken ?? accountToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            return "Unavailable";
        }

        var separator = token.IndexOf('.', StringComparison.Ordinal);
        var version = separator > 0 ? token[..separator] : "v?";
        var digest = separator >= 0 ? token[(separator + 1)..] : token;
        var kind = sourceToken is not null ? "SRC" : "ACC";
        return $"{kind}-{version.ToUpperInvariant()}-{digest[..Math.Min(12, digest.Length)]}";
    }

    private static string PhaseName(FoundationAuthAbusePhase phase) => phase.ToString();

    private DateTime UtcNow() => timeProvider.GetUtcNow().UtcDateTime;

    private static DateTime ExpiresAt(EvidenceConfiguration configuration, DateTime now) =>
        now.AddDays(configuration.RetentionDays);

    private static string NormalizeVersion(string? value)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? "v1" : value.Trim().ToLowerInvariant();
        return normalized.Length <= 16 && normalized.All(character => char.IsLetterOrDigit(character) || character is '-' or '_')
            ? normalized
            : "v1";
    }

    private readonly record struct EvidenceConfiguration(
        string Secret,
        string Version,
        int RetentionDays,
        int ScannerWindowSeconds,
        int ScannerDistinctUnknownAccountThreshold,
        int PeriodicAggregateIntervalMinutes);

    private sealed class ScannerAggregateState
    {
        public List<string> AccountCohortTokens { get; set; } = [];

        public static ScannerAggregateState Parse(string? json)
        {
            try
            {
                return string.IsNullOrWhiteSpace(json)
                    ? new ScannerAggregateState()
                    : JsonSerializer.Deserialize<ScannerAggregateState>(json, JsonOptions) ?? new ScannerAggregateState();
            }
            catch (JsonException)
            {
                return new ScannerAggregateState();
            }
        }

        public bool AddIfCapacity(string accountToken, int capacity)
        {
            if (AccountCohortTokens.Contains(accountToken, StringComparer.Ordinal) || AccountCohortTokens.Count >= capacity)
            {
                return false;
            }

            AccountCohortTokens.Add(accountToken);
            return true;
        }

        public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);
    }
}

internal sealed class NullFoundationAuthAbuseEvidenceService : IFoundationAuthAbuseEvidenceService
{
    public static readonly NullFoundationAuthAbuseEvidenceService Instance = new();

    public Task ObserveFailureAsync(FoundationAuthAbuseEvidenceObservation observation, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task ObserveBlockedAsync(FoundationAuthAbuseEvidenceObservation observation, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task ObserveSuccessAsync(FoundationAuthAbuseEvidenceObservation observation, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
