using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed class FoundationIdentityAuditEventService(
    FoundationDbContext db,
    ICurrentUserContext currentUser,
    ICurrentExecutionContext executionContext) :
    IFoundationIdentityAuditEventWriter,
    IFoundationIdentityTransactionalAuditEventWriter,
    IFoundationIdentityAuditEventQueryService
{
    private const int MaxTake = 250;

    public async Task WriteAsync(
        FoundationIdentityAuditEventWriteModel model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        db.IdentityAuditEvents.Add(CreateEvent(model));

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task WriteInTransactionAsync(
        FoundationIdentityAuditEventWriteModel model,
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        if (!ReferenceEquals(transaction.Connection, connection))
        {
            throw new InvalidOperationException("The audit transaction must belong to the supplied connection.");
        }
        if (connection is not SqlConnection sqlConnection || transaction is not SqlTransaction sqlTransaction)
        {
            throw new NotSupportedException("Transactional identity audit writing requires SQL Server.");
        }

        var options = new DbContextOptionsBuilder<FoundationDbContext>()
            .UseSqlServer(sqlConnection)
            .Options;
        await using var transactionDb = new FoundationDbContext(options);
        await transactionDb.Database.UseTransactionAsync(sqlTransaction, cancellationToken);
        transactionDb.IdentityAuditEvents.Add(CreateEvent(model));
        await transactionDb.SaveChangesAsync(cancellationToken);
    }

    private FoundationIdentityAuditEvent CreateEvent(FoundationIdentityAuditEventWriteModel model)
    {
        var now = DateTime.UtcNow;
        var eventType = TruncateRequired(model.EventType, 128);
        var targetType = Truncate(model.TargetType, 128);
        var targetId = Truncate(model.TargetId, 128);
        var targetUserId = model.TargetUserId ?? TryResolveTargetGuid(targetType, targetId, "User");
        var companyId =
            model.CompanyId ??
            TryResolveTargetGuid(targetType, targetId, "Company") ??
            currentUser.CurrentCompanyId;

        return new FoundationIdentityAuditEvent
        {
            Id = Guid.NewGuid(),
            OccurredAtUtc = now,
            EventType = eventType,
            Outcome = TruncateRequired(model.Outcome, 64),
            EventFamily = Truncate(model.EventFamily ?? DeriveEventFamily(eventType), 64),
            KnownUser = model.KnownUser,
            FailureReasonBucket = Truncate(model.FailureReasonBucket, 128),
            AuthPhase = Truncate(model.AuthPhase, 64),
            AuthFlow = Truncate(model.AuthFlow, 64),
            ActorUserId = currentUser.UserId,
            ActorUserName = Truncate(currentUser.UserName ?? currentUser.Email, 256),
            ActorCompanyId = currentUser.CurrentCompanyId,
            TargetUserId = targetUserId,
            CompanyId = companyId,
            TargetType = targetType,
            TargetId = targetId,
            TargetDisplayName = Truncate(model.TargetDisplayName, 512),
            ReasonCode = Truncate(model.ReasonCode, 128),
            ReasonText = Truncate(model.ReasonText, 1024),
            CorrelationId = Truncate(executionContext.CorrelationId, 128),
            TraceId = Truncate(executionContext.TraceId, 128),
            HttpAuditLogId = model.HttpAuditLogId,
            MetadataJson = model.MetadataJson,
            CreatedAtUtc = now
        };
    }

    public async Task<PagedResult<FoundationIdentityAuditEventDto>> ListAsync(
        FoundationIdentityAuditEventFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var query = ApplyFilters(db.IdentityAuditEvents.AsNoTracking(), filter);
        var skip = Math.Max(0, filter.Skip ?? 0);
        var take = Math.Clamp(filter.Take ?? 50, 1, MaxTake);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(item => item.OccurredAtUtc)
            .ThenByDescending(item => item.CreatedAtUtc)
            .Skip(skip)
            .Take(take)
            .Select(item => Map(item))
            .ToListAsync(cancellationToken);

        return new PagedResult<FoundationIdentityAuditEventDto>(items, total, skip, take);
    }

    private static IQueryable<FoundationIdentityAuditEvent> ApplyFilters(
        IQueryable<FoundationIdentityAuditEvent> query,
        FoundationIdentityAuditEventFilter filter)
    {
        if (!string.IsNullOrWhiteSpace(filter.EventType))
        {
            var value = filter.EventType.Trim();
            query = query.Where(item => item.EventType == value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Outcome))
        {
            var value = filter.Outcome.Trim();
            query = query.Where(item => item.Outcome == value);
        }

        if (filter.ActorUserId is not null)
        {
            query = query.Where(item => item.ActorUserId == filter.ActorUserId);
        }

        if (!string.IsNullOrWhiteSpace(filter.TargetType))
        {
            var value = filter.TargetType.Trim();
            query = query.Where(item => item.TargetType == value);
        }

        if (!string.IsNullOrWhiteSpace(filter.TargetId))
        {
            var value = filter.TargetId.Trim();
            query = query.Where(item => item.TargetId == value);
        }

        if (!string.IsNullOrWhiteSpace(filter.CorrelationId))
        {
            var value = filter.CorrelationId.Trim();
            query = query.Where(item => item.CorrelationId != null && item.CorrelationId.Contains(value));
        }

        if (filter.OccurredFromUtc is not null)
        {
            query = query.Where(item => item.OccurredAtUtc >= filter.OccurredFromUtc.Value);
        }

        if (filter.OccurredToUtc is not null)
        {
            query = query.Where(item => item.OccurredAtUtc <= filter.OccurredToUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var value = filter.Search.Trim();
            query = query.Where(item =>
                item.EventType.Contains(value) ||
                item.Outcome.Contains(value) ||
                (item.ActorUserName != null && item.ActorUserName.Contains(value)) ||
                (item.TargetType != null && item.TargetType.Contains(value)) ||
                (item.TargetId != null && item.TargetId.Contains(value)) ||
                (item.TargetDisplayName != null && item.TargetDisplayName.Contains(value)) ||
                (item.ReasonCode != null && item.ReasonCode.Contains(value)) ||
                (item.ReasonText != null && item.ReasonText.Contains(value)) ||
                (item.CorrelationId != null && item.CorrelationId.Contains(value)) ||
                (item.TraceId != null && item.TraceId.Contains(value)));
        }

        return query;
    }

    public static string DeriveEventFamily(string? eventType)
    {
        if (string.IsNullOrWhiteSpace(eventType))
        {
            return "identity";
        }

        var normalized = eventType.Trim();
        if (normalized.StartsWith("foundation.identity.auth.", StringComparison.OrdinalIgnoreCase))
        {
            return normalized.EndsWith(".accountLocked", StringComparison.OrdinalIgnoreCase) ||
                   normalized.EndsWith(".loginBlockedLocked", StringComparison.OrdinalIgnoreCase)
                ? "lockout"
                : "authentication";
        }

        if (normalized.StartsWith("foundation.identity.passwordReset.", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("foundation.identity.twoFactorReset.", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("foundation.identity.password.changed", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("foundation.identity.user.activated", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("foundation.identity.user.invited", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("foundation.identity.user.activationResent", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("foundation.identity.user.activationCancelled", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("foundation.identity.user.unlocked", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("foundation.identity.user.twoFactorReset", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("foundation.identity.user.twoFactorEnrollmentCompleted", StringComparison.OrdinalIgnoreCase))
        {
            return "account_assistance";
        }

        if (normalized.StartsWith("foundation.identity.user.", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("foundation.identity.users.", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("foundation.identity.role.", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("foundation.identity.company.", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("foundation.identity.companyBranch.", StringComparison.OrdinalIgnoreCase))
        {
            return "administration_change";
        }

        return normalized.StartsWith("foundation.identity.", StringComparison.OrdinalIgnoreCase)
            ? "identity"
            : "other";
    }

    private static FoundationIdentityAuditEventDto Map(FoundationIdentityAuditEvent item) =>
        new(
            item.Id,
            item.OccurredAtUtc,
            item.EventType,
            item.Outcome,
            item.ActorUserId,
            item.ActorUserName,
            item.ActorCompanyId,
            item.TargetType,
            item.TargetId,
            item.TargetDisplayName,
            item.ReasonCode,
            item.ReasonText,
            item.CorrelationId,
            item.TraceId,
            item.HttpAuditLogId,
            item.MetadataJson,
            item.CreatedAtUtc);

    private static Guid? TryResolveTargetGuid(string? targetType, string? targetId, string expectedType)
    {
        if (!string.Equals(targetType, expectedType, StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParse(targetId, out var parsed))
        {
            return null;
        }

        return parsed;
    }

    private static string TruncateRequired(string? value, int maxLength)
    {
        var text = string.IsNullOrWhiteSpace(value) ? "Unknown" : value.Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
