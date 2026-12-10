using Foundation.Dotnet.Application.Delivery;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.Delivery;

public sealed class FoundationFileDeliveryService(
    IOptions<FoundationDeliveryOptions> options,
    IHostEnvironment environment,
    ILogger<FoundationFileDeliveryService> logger) : IFoundationDeliveryService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public async Task<FoundationDeliveryResult> DeliverAsync(
        FoundationDeliveryMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var deliveryOptions = options.Value;
        if (!deliveryOptions.Enabled || !deliveryOptions.FileDeliveryEnabled)
        {
            throw new InvalidOperationException("Foundation file delivery is disabled.");
        }

        FoundationFileDeliveryGuards.EnsureEnvironmentAllowsFileDelivery(deliveryOptions, environment);
        var outboxPath = FoundationFileDeliveryGuards.ResolveOutboxPath(
            deliveryOptions.FileOutboxPath,
            environment);
        FoundationFileDeliveryGuards.EnsureOutboxIsOutsideWebRoot(outboxPath);
        Directory.CreateDirectory(outboxPath);

        if (deliveryOptions.CleanupExpiredFilesOnWrite)
        {
            CleanupExpiredFiles(outboxPath);
        }

        var messageId = Guid.NewGuid().ToString("N");
        var fileName = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{messageId}-{SanitizeFileName(message.MessageType)}.json";
        var filePath = Path.Combine(outboxPath, fileName);
        var document = new FoundationDeliveryFileDocument(
            messageId,
            message.MessageType,
            message.Recipient,
            message.Subject,
            message.TextBody,
            message.CreatedAtUtc,
            message.ExpiresAtUtc,
            message.ActionUrl,
            message.ResetUrl,
            message.ActionLabel,
            message.Metadata);

        await using var stream = File.Create(filePath);
        await JsonSerializer.SerializeAsync(stream, document, JsonOptions, cancellationToken);
        await stream.FlushAsync(cancellationToken);

        logger.LogInformation(
            "Foundation delivery file written. MessageType={MessageType}; MessageId={MessageId}",
            message.MessageType,
            messageId);

        return new FoundationDeliveryResult(true, "FileOutbox", messageId);
    }

    private static void CleanupExpiredFiles(string outboxPath)
    {
        foreach (var filePath in Directory.EnumerateFiles(outboxPath, "*.json", SearchOption.TopDirectoryOnly))
        {
            try
            {
                using var stream = File.OpenRead(filePath);
                using var document = JsonDocument.Parse(stream);
                if (!document.RootElement.TryGetProperty("expiresAtUtc", out var expiresAtElement) ||
                    expiresAtElement.ValueKind is JsonValueKind.Null ||
                    !expiresAtElement.TryGetDateTime(out var expiresAtUtc) ||
                    expiresAtUtc >= DateTime.UtcNow)
                {
                    continue;
                }

                File.Delete(filePath);
            }
            catch (Exception)
            {
                // Ignore malformed or locked local delivery files; cleanup is best effort.
            }
        }
    }

    private static string SanitizeFileName(string value)
    {
        var sanitized = string.IsNullOrWhiteSpace(value)
            ? "message"
            : value.Trim();

        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            sanitized = sanitized.Replace(invalid, '-');
        }

        return sanitized.Length > 64 ? sanitized[..64] : sanitized;
    }

    private sealed record FoundationDeliveryFileDocument(
        string MessageId,
        string MessageType,
        string Recipient,
        string Subject,
        string? TextBody,
        DateTime CreatedAtUtc,
        DateTime? ExpiresAtUtc,
        string? ActionUrl,
        string? ResetUrl,
        string? ActionLabel,
        IReadOnlyDictionary<string, string?> Metadata);
}
