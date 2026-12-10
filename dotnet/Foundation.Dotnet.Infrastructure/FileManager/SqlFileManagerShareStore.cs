using System.Text.Json;
using Foundation.Dotnet.Application.FileManager;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.EntityFrameworkCore;

namespace Foundation.Dotnet.Infrastructure.FileManager;

public sealed class SqlFileManagerShareStore(FoundationDbContext db) : IFileManagerShareStore
{
    private readonly FoundationDbContext _db = db ?? throw new ArgumentNullException(nameof(db));

    public async Task AddAsync(FileManagerShareGrant grant, IReadOnlyList<FileManagerShareEvent> events, CancellationToken cancellationToken = default)
    {
        _db.FileManagerShareGrants.Add(Map(grant));
        _db.FileManagerShareEvents.AddRange(events.Select(Map));
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<FileManagerShareGrant?> FindAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await _db.FileManagerShareGrants.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return entity is null ? null : Map(entity);
    }

    public async Task UpdateAsync(FileManagerShareGrant grant, IReadOnlyList<FileManagerShareEvent> events, CancellationToken cancellationToken = default)
    {
        var entity = await _db.FileManagerShareGrants.SingleOrDefaultAsync(item => item.Id == grant.Id, cancellationToken);
        if (entity is null) return;
        Apply(grant, entity);
        _db.FileManagerShareEvents.AddRange(events.Select(Map));
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FileManagerShareGrant>> ListForCreatorAsync(string creatorSubjectKey, FileManagerLogicalResourceReference source, CancellationToken cancellationToken = default) =>
        (await _db.FileManagerShareGrants.AsNoTracking().Where(item => EquivalentSubjectKeys(creatorSubjectKey).Contains(item.GrantorSubjectKey) && item.SourceRootKey == source.RootKey).OrderByDescending(item => item.CreatedAtUtc).ToListAsync(cancellationToken))
            .Select(Map).Where(item => item.Source.Segments.SequenceEqual(source.Segments, StringComparer.Ordinal)).ToArray();

    public async Task<IReadOnlyList<FileManagerShareGrant>> ListForCreatorAsync(string creatorSubjectKey, CancellationToken cancellationToken = default) =>
        (await _db.FileManagerShareGrants.AsNoTracking().Where(item => EquivalentSubjectKeys(creatorSubjectKey).Contains(item.GrantorSubjectKey)).OrderByDescending(item => item.CreatedAtUtc).ToListAsync(cancellationToken)).Select(Map).ToArray();

    public async Task<IReadOnlyList<FileManagerShareGrant>> ListForRecipientAsync(string recipientSubjectKey, CancellationToken cancellationToken = default) =>
        (await _db.FileManagerShareGrants.AsNoTracking().Where(item => EquivalentSubjectKeys(recipientSubjectKey).Contains(item.GranteeSubjectKey)).OrderByDescending(item => item.CreatedAtUtc).ToListAsync(cancellationToken)).Select(Map).ToArray();

    public async Task<IReadOnlyList<FileManagerShareEvent>> ListEventsAsync(int take, CancellationToken cancellationToken = default) =>
        (await _db.FileManagerShareEvents.AsNoTracking().OrderByDescending(item => item.OccurredAtUtc).Take(Math.Clamp(take, 1, 200)).ToListAsync(cancellationToken)).Select(Map).ToArray();

    private static FileManagerShareGrantEntity Map(FileManagerShareGrant item) => new()
    {
        Id = item.Id, SourceRootKey = item.Source.RootKey, SourceSegmentsJson = JsonSerializer.Serialize(item.Source.Segments), SourceKind = item.SourceKind,
        GrantorSubjectKey = item.GrantorSubjectKey, GranteeSubjectKey = item.GranteeSubjectKey, SubmittedReference = item.SubmittedReference,
        Mode = item.Mode, State = item.State, CreatedAtUtc = item.CreatedAtUtc.UtcDateTime, ExpiresAtUtc = item.ExpiresAtUtc.UtcDateTime,
        ReceiptConsentGranted = item.ReceiptConsentGranted, UpdatedAtUtc = item.UpdatedAtUtc.UtcDateTime
    };

    private static FileManagerShareGrant Map(FileManagerShareGrantEntity item) => new(item.Id,
        new FileManagerLogicalResourceReference(item.SourceRootKey, JsonSerializer.Deserialize<string[]>(item.SourceSegmentsJson) ?? []), item.SourceKind,
        item.GrantorSubjectKey, item.GranteeSubjectKey, item.SubmittedReference, item.Mode, item.State,
        new DateTimeOffset(item.CreatedAtUtc, TimeSpan.Zero), new DateTimeOffset(item.ExpiresAtUtc, TimeSpan.Zero), item.ReceiptConsentGranted, new DateTimeOffset(item.UpdatedAtUtc, TimeSpan.Zero));

    private static FileManagerShareEventEntity Map(FileManagerShareEvent item) => new() { Id = item.Id, GrantId = item.GrantId, Code = item.Code, OccurredAtUtc = item.OccurredAtUtc.UtcDateTime, ActorSubjectKey = item.ActorSubjectKey };
    private static FileManagerShareEvent Map(FileManagerShareEventEntity item) => new(item.Id, item.GrantId, item.Code, new DateTimeOffset(item.OccurredAtUtc, TimeSpan.Zero), item.ActorSubjectKey);
    private static string[] EquivalentSubjectKeys(string subjectKey) => Guid.TryParse(subjectKey, out var id) && id != Guid.Empty
        ? [id.ToString("N"), id.ToString("D")]
        : [subjectKey];
    private static void Apply(FileManagerShareGrant source, FileManagerShareGrantEntity target)
    {
        target.SourceRootKey = source.Source.RootKey; target.SourceSegmentsJson = JsonSerializer.Serialize(source.Source.Segments); target.SourceKind = source.SourceKind;
        target.GrantorSubjectKey = source.GrantorSubjectKey; target.GranteeSubjectKey = source.GranteeSubjectKey; target.SubmittedReference = source.SubmittedReference;
        target.Mode = source.Mode; target.State = source.State; target.CreatedAtUtc = source.CreatedAtUtc.UtcDateTime; target.ExpiresAtUtc = source.ExpiresAtUtc.UtcDateTime;
        target.ReceiptConsentGranted = source.ReceiptConsentGranted; target.UpdatedAtUtc = source.UpdatedAtUtc.UtcDateTime;
    }
}
