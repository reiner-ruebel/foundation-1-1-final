using Foundation.Dotnet.Application.OperationDelivery;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.OperationDelivery;

public sealed class SqlFoundationOperationDeliveryEvidenceQueryService(FoundationDbContext db)
    : IFoundationOperationDeliveryEvidenceQueryService
{
    public async Task<IReadOnlyList<FoundationOperationDeliveryEvidenceCandidate>> ListAsync(
        CancellationToken cancellationToken = default) =>
        await db.OperationDeliveryOutbox
            .AsNoTracking()
            .OrderByDescending(item => item.CreatedAtUtc)
            .Select(item => ToCandidate(item))
            .ToListAsync(cancellationToken);

    public async Task<FoundationOperationDeliveryEvidenceCandidate?> GetAsync(
        Guid outboxItemId,
        CancellationToken cancellationToken = default) =>
        await db.OperationDeliveryOutbox
            .AsNoTracking()
            .Where(item => item.Id == outboxItemId)
            .Select(item => ToCandidate(item))
            .SingleOrDefaultAsync(cancellationToken);

    private static FoundationOperationDeliveryEvidenceCandidate ToCandidate(FoundationOperationDeliveryOutboxItem item) =>
        new(
            item.Id,
            item.BackgroundJobId,
            item.ProducerKey,
            item.Preference,
            item.Channel,
            item.State,
            item.AttemptCount,
            item.CreatedAtUtc,
            item.UpdatedAtUtc,
            item.CompletedAtUtc,
            item.TemplateKey,
            item.TemplateVersion,
            item.RecipientReference);
}
