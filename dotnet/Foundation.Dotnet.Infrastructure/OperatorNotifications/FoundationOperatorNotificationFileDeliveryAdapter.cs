using System.Text.Json;
using Foundation.Dotnet.Application.OperatorNotifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.OperatorNotifications;

public sealed class FoundationOperatorNotificationFileDeliveryAdapter(
    IOptions<FoundationOperatorNotificationOptions> options,
    ILogger<FoundationOperatorNotificationFileDeliveryAdapter> logger) : IFoundationOperatorNotificationDeliveryAdapter
{
    private const int MaxSummaryLength = 500;
    private const int MaxSafeDetailKeys = 25;
    private const int MaxSafeDetailKeyLength = 100;
    private const int MaxSafeDetailValueLength = 500;
    private const int MaxRecipients = 50;
    private const int MaxFileNamePartLength = 80;
    private const string SchemaVersion = "foundation.operatorNotification.v1";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public FoundationOperatorNotificationDeliveryMode Mode => FoundationOperatorNotificationDeliveryMode.File;

    public async Task<FoundationOperatorNotificationDeliveryResult> DeliverAsync(
        FoundationOperatorNotificationDeliveryEnvelope envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        cancellationToken.ThrowIfCancellationRequested();

        var directory = NormalizeOptional(options.Value.Delivery.File.Directory);
        if (directory is null)
        {
            return Failed("Foundation operator notification File delivery directory is not configured.");
        }

        var fullDirectory = string.Empty;
        var tempPath = string.Empty;
        try
        {
            fullDirectory = Path.GetFullPath(directory);
            Directory.CreateDirectory(fullDirectory);

            var fileName = CreateFileName(envelope);
            var finalPath = Path.Combine(fullDirectory, fileName);
            tempPath = Path.Combine(fullDirectory, $"{fileName}.{Guid.NewGuid():N}.tmp");
            var document = CreateDocument(envelope, fileName);

            await using (var stream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 16 * 1024,
                useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, document, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, finalPath, overwrite: false);

            return new FoundationOperatorNotificationDeliveryResult(
                FoundationOperatorNotificationDeliveryStatus.DeliveredFile,
                Mode,
                Delivered: true,
                ArtifactPath: finalPath,
                ArtifactFileName: fileName,
                Warnings: []);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            TryDeleteTempFile(tempPath);
            logger.LogError(
                exception,
                "FoundationOperatorNotification.FileDeliveryFailed applicationId={ApplicationId} eventCode={EventCode} directory={Directory}",
                envelope.EventRecord.ApplicationId,
                envelope.EventRecord.EventCode,
                string.IsNullOrWhiteSpace(fullDirectory) ? directory : fullDirectory);

            return Failed($"Foundation operator notification File delivery failed: {exception.GetType().Name}.");
        }
    }

    private static FoundationOperatorNotificationDeliveryResult Failed(string warning) =>
        new(
            FoundationOperatorNotificationDeliveryStatus.Failed,
            FoundationOperatorNotificationDeliveryMode.File,
            Delivered: false,
            ArtifactPath: null,
            ArtifactFileName: null,
            Warnings: [warning]);

    private static OperatorNotificationFileDocument CreateDocument(
        FoundationOperatorNotificationDeliveryEnvelope envelope,
        string fileName)
    {
        var eventRecord = envelope.EventRecord;
        return new OperatorNotificationFileDocument(
            SchemaVersion,
            eventRecord.EventId,
            eventRecord.ApplicationId,
            eventRecord.EventCode,
            eventRecord.Severity.ToString(),
            eventRecord.EnvironmentName,
            eventRecord.NormalizedEnvironmentMode.ToString(),
            eventRecord.OccurredAtUtc,
            envelope.DispatchedAtUtc,
            Truncate(eventRecord.Summary, MaxSummaryLength),
            eventRecord.Source,
            envelope.DispatchStatus.ToString(),
            FoundationOperatorNotificationDeliveryMode.File.ToString(),
            envelope.DeduplicationKey,
            envelope.SuppressionKey,
            BoundedSafeDetails(eventRecord.SafeDetails),
            BoundedRecipients(envelope.Readiness.ToRecipients),
            BoundedRecipients(envelope.Readiness.CcRecipients),
            fileName);
    }

    private static string CreateFileName(FoundationOperatorNotificationDeliveryEnvelope envelope)
    {
        var eventRecord = envelope.EventRecord;
        var timestamp = envelope.DispatchedAtUtc.UtcDateTime.ToString("yyyyMMddTHHmmssfffZ");
        var applicationId = SanitizeFileNamePart(eventRecord.ApplicationId);
        var eventCode = SanitizeFileNamePart(eventRecord.EventCode);
        var eventId = eventRecord.EventId.ToString("N");

        return $"{timestamp}-{applicationId}-{eventCode}-{eventId}.operator-notification.json";
    }

    private static IReadOnlyDictionary<string, string?> BoundedSafeDetails(
        IReadOnlyDictionary<string, string?> safeDetails)
    {
        var bounded = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in safeDetails
                     .Where(pair => !string.IsNullOrWhiteSpace(pair.Key))
                     .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (bounded.Count >= MaxSafeDetailKeys)
            {
                break;
            }

            var key = Truncate(pair.Key.Trim(), MaxSafeDetailKeyLength);
            if (IsUnsafeDetailKey(key))
            {
                continue;
            }

            bounded[key] = pair.Value is null ? null : Truncate(pair.Value, MaxSafeDetailValueLength);
        }

        return bounded;
    }

    private static IReadOnlyList<string> BoundedRecipients(IReadOnlyList<string> recipients) =>
        recipients
            .Where(recipient => !string.IsNullOrWhiteSpace(recipient))
            .Select(recipient => recipient.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxRecipients)
            .ToArray();

    private static bool IsUnsafeDetailKey(string key)
    {
        var compactKey = new string(key.Where(char.IsLetterOrDigit).ToArray());
        return key.Contains("raw", StringComparison.OrdinalIgnoreCase) ||
               key.Contains("body", StringComparison.OrdinalIgnoreCase) ||
               key.Contains("candidate", StringComparison.OrdinalIgnoreCase) ||
               key.Contains("secret", StringComparison.OrdinalIgnoreCase) ||
               key.Contains("password", StringComparison.OrdinalIgnoreCase) ||
               key.Contains("token", StringComparison.OrdinalIgnoreCase) ||
               key.Contains("credential", StringComparison.OrdinalIgnoreCase) ||
               key.Contains("auth", StringComparison.OrdinalIgnoreCase) ||
               compactKey.Contains("connectionstring", StringComparison.OrdinalIgnoreCase);
    }

    private static string SanitizeFileNamePart(string value)
    {
        var normalized = NormalizeOptional(value) ?? "unknown";
        var chars = normalized
            .Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' or '.'
                ? character
                : '-')
            .ToArray();

        var safe = new string(chars).Trim('-', '.', '_');
        if (string.IsNullOrWhiteSpace(safe))
        {
            return "unknown";
        }

        return Truncate(safe, MaxFileNamePartLength);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void TryDeleteTempFile(string tempPath)
    {
        if (string.IsNullOrWhiteSpace(tempPath) || !File.Exists(tempPath))
        {
            return;
        }

        try
        {
            File.Delete(tempPath);
        }
        catch
        {
            // Best-effort cleanup only. The failed delivery result is the important signal.
        }
    }

    private sealed record OperatorNotificationFileDocument(
        string SchemaVersion,
        Guid EventId,
        string ApplicationId,
        string EventCode,
        string Severity,
        string? EnvironmentName,
        string EnvironmentMode,
        DateTimeOffset OccurredAtUtc,
        DateTimeOffset DispatchedAtUtc,
        string Summary,
        string? Source,
        string DispatchStatus,
        string DeliveryMode,
        string DedupKey,
        string SuppressionKey,
        IReadOnlyDictionary<string, string?> SafeDetails,
        IReadOnlyList<string> Recipients,
        IReadOnlyList<string> Cc,
        string ArtifactFileName);
}
