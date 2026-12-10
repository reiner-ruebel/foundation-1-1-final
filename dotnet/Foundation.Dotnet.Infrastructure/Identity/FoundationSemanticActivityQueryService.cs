using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.TableQueries;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class FoundationSemanticActivityQueryService(FoundationDbContext db) : IFoundationSemanticActivityQueryService
{
    public const string LoginSucceededEventType = "foundation.identity.auth.loginSucceeded";
    public const string LoginFailedEventType = "foundation.identity.auth.loginFailed";
    public const string TwoFactorFailedEventType = "foundation.identity.auth.twoFactorFailed";
    public const string AccountLockedEventType = "foundation.identity.auth.accountLocked";
    public const string LoginBlockedLockedEventType = "foundation.identity.auth.loginBlockedLocked";

    private const int MaxTake = 250;

    public async Task<FoundationSemanticActivityResultDto> QueryAsync(
        FoundationSemanticActivityFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var query = ApplyFilters(db.IdentityAuditEvents.AsNoTracking(), filter);
        var skip = Math.Max(0, filter.Skip ?? 0);
        var take = filter.CompleteResult
            ? Math.Max(1, filter.Take ?? 50)
            : Math.Clamp(filter.Take ?? 50, 1, MaxTake);
        var total = await query.CountAsync(cancellationToken);
        var summary = await BuildSummaryAsync(query, total, cancellationToken);
        var page = await ApplySort(query, filter)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
        var companyNames = await LoadCompanyNamesAsync(page, cancellationToken);
        var items = page
            .Select(item => Map(item, companyNames))
            .ToArray();

        return new FoundationSemanticActivityResultDto(items, summary, total, skip, take);
    }

    private static IQueryable<FoundationIdentityAuditEvent> ApplyFilters(
        IQueryable<FoundationIdentityAuditEvent> query,
        FoundationSemanticActivityFilter filter)
    {
        if (filter.OccurredFromUtc is not null)
        {
            query = query.Where(item => item.OccurredAtUtc >= filter.OccurredFromUtc.Value);
        }

        if (filter.OccurredToUtc is not null)
        {
            query = query.Where(item => item.OccurredAtUtc <= filter.OccurredToUtc.Value);
        }

        if (filter.CompanyIds.Count > 0)
        {
            var companyIds = filter.CompanyIds.ToArray();
            query = query.Where(item =>
                (item.CompanyId != null && companyIds.Contains(item.CompanyId.Value)) ||
                (item.ActorCompanyId != null && companyIds.Contains(item.ActorCompanyId.Value)));
        }

        if (filter.TargetUserId is not null)
        {
            var targetUserId = filter.TargetUserId.Value;
            var targetId = targetUserId.ToString();
            query = query.Where(item =>
                item.TargetUserId == targetUserId ||
                (item.TargetType == "User" && item.TargetId == targetId));
        }

        if (filter.ActorUserId is not null)
        {
            query = query.Where(item => item.ActorUserId == filter.ActorUserId);
        }

        if (!string.IsNullOrWhiteSpace(filter.EventType))
        {
            var value = filter.EventType.Trim();
            query = query.Where(item => item.EventType == value);
        }

        if (!string.IsNullOrWhiteSpace(filter.EventFamily))
        {
            query = ApplyEventFamilyFilter(query, filter.EventFamily.Trim());
        }

        if (!string.IsNullOrWhiteSpace(filter.Outcome))
        {
            var value = filter.Outcome.Trim();
            query = query.Where(item => item.Outcome == value);
        }

        if (!string.IsNullOrWhiteSpace(filter.TargetType))
        {
            var value = filter.TargetType.Trim();
            query = query.Where(item => item.TargetType == value);
        }

        if (filter.KnownUser is not null)
        {
            query = query.Where(item => item.KnownUser == filter.KnownUser.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.FailureReasonBucket))
        {
            var value = filter.FailureReasonBucket.Trim();
            query = query.Where(item => item.FailureReasonBucket == value);
        }

        if (!string.IsNullOrWhiteSpace(filter.AuthFlow))
        {
            var value = filter.AuthFlow.Trim();
            query = query.Where(item => item.AuthFlow == value);
        }

        if (!string.IsNullOrWhiteSpace(filter.AuthPhase))
        {
            var value = filter.AuthPhase.Trim();
            query = query.Where(item => item.AuthPhase == value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            query = ApplySafeSearch(query, filter.Search.Trim());
        }

        return query;
    }

    private static IQueryable<FoundationIdentityAuditEvent> ApplySort(
        IQueryable<FoundationIdentityAuditEvent> query,
        FoundationSemanticActivityFilter filter)
    {
        var direction = filter.SortDirection ?? TableSortDirection.Desc;
        var sortBy = filter.SortBy ?? FoundationSemanticActivitySortField.OccurredAtUtc;

        IOrderedQueryable<FoundationIdentityAuditEvent> ordered = sortBy switch
        {
            FoundationSemanticActivitySortField.EventType => direction == TableSortDirection.Asc
                ? query.OrderBy(item => item.EventType)
                : query.OrderByDescending(item => item.EventType),
            FoundationSemanticActivitySortField.EventFamily => direction == TableSortDirection.Asc
                ? query.OrderBy(item => item.EventFamily)
                : query.OrderByDescending(item => item.EventFamily),
            FoundationSemanticActivitySortField.Outcome => direction == TableSortDirection.Asc
                ? query.OrderBy(item => item.Outcome)
                : query.OrderByDescending(item => item.Outcome),
            _ => direction == TableSortDirection.Asc
                ? query.OrderBy(item => item.OccurredAtUtc)
                : query.OrderByDescending(item => item.OccurredAtUtc)
        };

        if (filter.RequiredStableSort.Count == 0)
        {
            return sortBy switch
            {
                FoundationSemanticActivitySortField.EventType or
                FoundationSemanticActivitySortField.EventFamily or
                FoundationSemanticActivitySortField.Outcome => ordered
                    .ThenByDescending(item => item.OccurredAtUtc)
                    .ThenBy(item => item.Id),
                _ => direction == TableSortDirection.Asc
                    ? ordered.ThenBy(item => item.CreatedAtUtc).ThenBy(item => item.Id)
                    : ordered.ThenByDescending(item => item.CreatedAtUtc).ThenBy(item => item.Id)
            };
        }

        foreach (var stableSort in filter.RequiredStableSort)
        {
            if (sortBy == FoundationSemanticActivitySortField.OccurredAtUtc &&
                string.Equals(stableSort.Field, "occurredAtUtc", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ordered = ApplyStableSort(ordered, stableSort);
        }

        return ordered;
    }

    private static IOrderedQueryable<FoundationIdentityAuditEvent> ApplyStableSort(
        IOrderedQueryable<FoundationIdentityAuditEvent> query,
        TableSortCondition sort) =>
        sort.Field.Trim().ToLowerInvariant() switch
        {
            "occurredatutc" => sort.Direction == TableSortDirection.Desc
                ? query.ThenByDescending(item => item.OccurredAtUtc)
                : query.ThenBy(item => item.OccurredAtUtc),
            "createdatutc" => sort.Direction == TableSortDirection.Desc
                ? query.ThenByDescending(item => item.CreatedAtUtc)
                : query.ThenBy(item => item.CreatedAtUtc),
            "auditeventid" => sort.Direction == TableSortDirection.Desc
                ? query.ThenByDescending(item => item.Id)
                : query.ThenBy(item => item.Id),
            _ => throw new InvalidOperationException("Semantic activity received an invalid stable sort field.")
        };

    private static IQueryable<FoundationIdentityAuditEvent> ApplyEventFamilyFilter(
        IQueryable<FoundationIdentityAuditEvent> query,
        string family) =>
        family switch
        {
            "authentication" => query.Where(item =>
                item.EventFamily == "authentication" ||
                (item.EventFamily == null &&
                    item.EventType.StartsWith("foundation.identity.auth.") &&
                    item.EventType != AccountLockedEventType &&
                    item.EventType != LoginBlockedLockedEventType)),
            "lockout" => query.Where(item =>
                item.EventFamily == "lockout" ||
                item.EventType == AccountLockedEventType ||
                item.EventType == LoginBlockedLockedEventType),
            "account_assistance" => query.Where(item =>
                item.EventFamily == "account_assistance" ||
                (item.EventFamily == null &&
                    (item.EventType.StartsWith("foundation.identity.passwordReset.") ||
                     item.EventType.StartsWith("foundation.identity.twoFactorReset.") ||
                     item.EventType == "foundation.identity.password.changed" ||
                     item.EventType == "foundation.identity.user.activated" ||
                     item.EventType == "foundation.identity.user.invited" ||
                     item.EventType == "foundation.identity.user.activationResent" ||
                     item.EventType == "foundation.identity.user.activationCancelled" ||
                     item.EventType == "foundation.identity.user.unlocked" ||
                     item.EventType == "foundation.identity.user.twoFactorReset" ||
                     item.EventType == "foundation.identity.user.twoFactorEnrollmentCompleted"))),
            "administration_change" => query.Where(item =>
                item.EventFamily == "administration_change" ||
                (item.EventFamily == null &&
                    item.EventType != "foundation.identity.user.activated" &&
                    item.EventType != "foundation.identity.user.invited" &&
                    item.EventType != "foundation.identity.user.activationResent" &&
                    item.EventType != "foundation.identity.user.activationCancelled" &&
                    item.EventType != "foundation.identity.user.unlocked" &&
                    item.EventType != "foundation.identity.user.twoFactorReset" &&
                    item.EventType != "foundation.identity.user.twoFactorEnrollmentCompleted" &&
                    (item.EventType.StartsWith("foundation.identity.user.") ||
                     item.EventType.StartsWith("foundation.identity.users.") ||
                     item.EventType.StartsWith("foundation.identity.role.") ||
                     item.EventType.StartsWith("foundation.identity.company.") ||
                     item.EventType.StartsWith("foundation.identity.companyBranch.")))),
            _ => query.Where(item => item.EventFamily == family)
        };

    private static IQueryable<FoundationIdentityAuditEvent> ApplySafeSearch(
        IQueryable<FoundationIdentityAuditEvent> query,
        string value) =>
        query.Where(item =>
            item.EventType.Contains(value) ||
            item.Outcome.Contains(value) ||
            (item.EventFamily != null && item.EventFamily.Contains(value)) ||
            (item.ActorUserName != null && item.ActorUserName.Contains(value)) ||
            (item.TargetType != null && item.TargetType.Contains(value)) ||
            (item.TargetDisplayName != null && item.TargetDisplayName.Contains(value)) ||
            (item.ReasonCode != null && item.ReasonCode.Contains(value)) ||
            (item.ReasonText != null && item.ReasonText.Contains(value)) ||
            (item.FailureReasonBucket != null && item.FailureReasonBucket.Contains(value)) ||
            (item.AuthFlow != null && item.AuthFlow.Contains(value)) ||
            (item.AuthPhase != null && item.AuthPhase.Contains(value)) ||
            (item.CorrelationId != null && item.CorrelationId.Contains(value)) ||
            (item.TraceId != null && item.TraceId.Contains(value)));

    private static async Task<FoundationSemanticActivitySummaryDto> BuildSummaryAsync(
        IQueryable<FoundationIdentityAuditEvent> query,
        int total,
        CancellationToken cancellationToken)
    {
        var loginSuccess = await query.CountAsync(item => item.EventType == LoginSucceededEventType, cancellationToken);
        var knownLoginFailures = await query.CountAsync(
            item => item.EventType == LoginFailedEventType && item.KnownUser == true,
            cancellationToken);
        var unknownLoginFailures = await query.CountAsync(
            item => item.EventType == LoginFailedEventType && item.KnownUser == false,
            cancellationToken);
        var twoFactorFailures = await query.CountAsync(item => item.EventType == TwoFactorFailedEventType, cancellationToken);
        var lockouts = await ApplyEventFamilyFilter(query, "lockout").CountAsync(cancellationToken);
        var accountAssistance = await ApplyEventFamilyFilter(query, "account_assistance").CountAsync(cancellationToken);
        var administrationChanges = await ApplyEventFamilyFilter(query, "administration_change").CountAsync(cancellationToken);

        return new FoundationSemanticActivitySummaryDto(
            total,
            loginSuccess,
            knownLoginFailures,
            unknownLoginFailures,
            twoFactorFailures,
            lockouts,
            accountAssistance,
            administrationChanges);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> LoadCompanyNamesAsync(
        IReadOnlyList<FoundationIdentityAuditEvent> page,
        CancellationToken cancellationToken)
    {
        var companyIds = page
            .Select(item => item.CompanyId)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToArray();

        if (companyIds.Length == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await db.Companies.AsNoTracking()
            .Where(company => companyIds.Contains(company.Id))
            .Select(company => new { company.Id, Name = company.DisplayName ?? company.Name })
            .ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
    }

    private static FoundationSemanticActivityItemDto Map(
        FoundationIdentityAuditEvent item,
        IReadOnlyDictionary<Guid, string> companyNames)
    {
        var family = item.EventFamily ?? FoundationIdentityAuditEventService.DeriveEventFamily(item.EventType);
        var companyName = item.CompanyId is not null && companyNames.TryGetValue(item.CompanyId.Value, out var name)
            ? name
            : null;

        return new FoundationSemanticActivityItemDto(
            item.Id,
            item.OccurredAtUtc,
            item.EventType,
            family,
            item.Outcome,
            GetCategory(family),
            new FoundationSemanticActivityActorDto(item.ActorUserId, item.ActorUserName, item.ActorCompanyId),
            new FoundationSemanticActivityTargetDto(
                item.TargetType,
                CanExposeTargetId(item) ? item.TargetId : null,
                item.TargetDisplayName,
                item.TargetUserId,
                item.CompanyId,
                companyName),
            new FoundationSemanticActivityLinkageDto(item.CorrelationId, item.TraceId, item.HttpAuditLogId),
            item.ReasonCode,
            item.ReasonText,
            item.FailureReasonBucket,
            item.KnownUser,
            item.AuthFlow,
            item.AuthPhase,
            BuildSafeMetadata(item));
    }

    private static Dictionary<string, object?> BuildSafeMetadata(FoundationIdentityAuditEvent item)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        Add(values, "knownUser", item.KnownUser);
        Add(values, "failureReasonBucket", item.FailureReasonBucket);
        Add(values, "authPhase", item.AuthPhase);
        Add(values, "authFlow", item.AuthFlow);
        Add(values, "companyId", item.CompanyId);
        return values;
    }

    private static void Add(Dictionary<string, object?> values, string key, object? value)
    {
        if (value is null)
        {
            return;
        }

        if (value is string text && string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        values[key] = value;
    }

    private static bool CanExposeTargetId(FoundationIdentityAuditEvent item) =>
        item.KnownUser != false &&
        !string.Equals(item.TargetType, "AuthenticationAttempt", StringComparison.OrdinalIgnoreCase);

    private static string GetCategory(string family) =>
        family switch
        {
            "authentication" => "Identity Authentication",
            "lockout" => "Identity Lockout",
            "account_assistance" => "Identity Account Assistance",
            "administration_change" => "Identity Administration",
            _ => "Identity Activity"
        };
}
