using Foundation.Dotnet.Application.Delivery;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.Delivery;

public sealed class FoundationFileDeliveryOutboxService(
    IOptions<FoundationDeliveryOptions> options,
    IHostEnvironment environment) : IFoundationDeliveryOutboxService
{
    private const string ContentType = "application/json";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<FoundationDeliveryOutboxMessageDto>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        var deliveryOptions = EnsureReadable();
        var outboxPath = ResolveOutboxPath(deliveryOptions);
        if (!Directory.Exists(outboxPath))
        {
            return [];
        }

        var records = await ReadRecordsAsync(outboxPath, cancellationToken);
        return records
            .OrderByDescending(record => record.Document.CreatedAtUtc)
            .Take(Math.Max(1, deliveryOptions.FileOutboxListLimit))
            .Select(record => ToListItem(record.Document))
            .ToList();
    }

    public async Task<FoundationDeliveryOutboxMessageDetailDto?> GetAsync(
        string messageId,
        CancellationToken cancellationToken = default)
    {
        var record = await FindRecordAsync(messageId, cancellationToken);
        return record is null ? null : ToDetail(record.Document);
    }

    public async Task<FoundationDeliveryOutboxDownload?> DownloadAsync(
        string messageId,
        CancellationToken cancellationToken = default)
    {
        var record = await FindRecordAsync(messageId, cancellationToken);
        if (record is null)
        {
            return null;
        }

        try
        {
            return new FoundationDeliveryOutboxDownload(
                Path.GetFileName(record.FilePath),
                ContentType,
                await File.ReadAllBytesAsync(record.FilePath, cancellationToken));
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<OutboxRecord?> FindRecordAsync(
        string messageId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(messageId))
        {
            return null;
        }

        var deliveryOptions = EnsureReadable();
        var outboxPath = ResolveOutboxPath(deliveryOptions);
        if (!Directory.Exists(outboxPath))
        {
            return null;
        }

        foreach (var record in await ReadRecordsAsync(outboxPath, cancellationToken))
        {
            if (record.Document.MessageId.Equals(messageId.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return record;
            }
        }

        return null;
    }

    private FoundationDeliveryOptions EnsureReadable()
    {
        var deliveryOptions = options.Value;
        if (!deliveryOptions.Enabled || !deliveryOptions.FileDeliveryEnabled)
        {
            throw new InvalidOperationException("Foundation file delivery is disabled.");
        }

        FoundationFileDeliveryGuards.EnsureEnvironmentAllowsFileDelivery(deliveryOptions, environment);
        return deliveryOptions;
    }

    private string ResolveOutboxPath(FoundationDeliveryOptions deliveryOptions)
    {
        var outboxPath = FoundationFileDeliveryGuards.ResolveOutboxPath(
            deliveryOptions.FileOutboxPath,
            environment);
        FoundationFileDeliveryGuards.EnsureOutboxIsOutsideWebRoot(outboxPath);
        return outboxPath;
    }

    private static async Task<IReadOnlyList<OutboxRecord>> ReadRecordsAsync(
        string outboxPath,
        CancellationToken cancellationToken)
    {
        var records = new List<OutboxRecord>();
        foreach (var filePath in Directory.EnumerateFiles(outboxPath, "*.json", SearchOption.TopDirectoryOnly))
        {
            var document = await ReadDocumentAsync(filePath, cancellationToken);
            if (document is not null && !string.IsNullOrWhiteSpace(document.MessageId))
            {
                records.Add(new OutboxRecord(filePath, document));
            }
        }

        return records;
    }

    private static async Task<FoundationDeliveryFileDocument?> ReadDocumentAsync(
        string filePath,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.Open(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            return await JsonSerializer.DeserializeAsync<FoundationDeliveryFileDocument>(
                stream,
                JsonOptions,
                cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static FoundationDeliveryOutboxMessageDto ToListItem(FoundationDeliveryFileDocument document) =>
        new(
            document.MessageId,
            document.MessageType,
            document.Recipient,
            document.Subject,
            document.CreatedAtUtc,
            document.ExpiresAtUtc,
            IsExpired(document.ExpiresAtUtc),
            !string.IsNullOrWhiteSpace(document.ResetUrl),
            !string.IsNullOrWhiteSpace(GetActionUrl(document)),
            document.ActionLabel);

    private static FoundationDeliveryOutboxMessageDetailDto ToDetail(FoundationDeliveryFileDocument document) =>
        new(
            document.MessageId,
            document.MessageType,
            document.Recipient,
            document.Subject,
            document.CreatedAtUtc,
            document.ExpiresAtUtc,
            IsExpired(document.ExpiresAtUtc),
            document.ResetUrl,
            document.Metadata,
            GetActionUrl(document),
            document.ActionLabel);

    private static bool IsExpired(DateTime? expiresAtUtc) =>
        expiresAtUtc is not null && expiresAtUtc < DateTime.UtcNow;

    private static string? GetActionUrl(FoundationDeliveryFileDocument document) =>
        string.IsNullOrWhiteSpace(document.ActionUrl) ? document.ResetUrl : document.ActionUrl;

    private sealed record OutboxRecord(
        string FilePath,
        FoundationDeliveryFileDocument Document);

    private sealed record FoundationDeliveryFileDocument(
        string MessageId,
        string MessageType,
        string Recipient,
        string Subject,
        DateTime CreatedAtUtc,
        DateTime? ExpiresAtUtc,
        string? ActionUrl,
        string? ResetUrl,
        string? ActionLabel,
        IReadOnlyDictionary<string, string?> Metadata);
}
