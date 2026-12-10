using System.Text;
using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.OperatorNotifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Foundation.Dotnet.Infrastructure.OperatorNotifications;

public sealed class FoundationOperatorNotificationApplicationMailDeliveryAdapter(
    IServiceScopeFactory serviceScopeFactory,
    ILogger<FoundationOperatorNotificationApplicationMailDeliveryAdapter> logger) : IFoundationOperatorNotificationDeliveryAdapter
{
    private const string MessageType = "foundation.operatorNotification";
    private const int MaxSubjectLength = 200;
    private const int MaxSubjectPartLength = 50;
    private const int MaxSummaryLength = 500;
    private const int MaxSafeDetailKeys = 25;
    private const int MaxSafeDetailKeyLength = 100;
    private const int MaxSafeDetailValueLength = 500;
    private const int MaxRecipients = 50;

    public FoundationOperatorNotificationDeliveryMode Mode =>
        FoundationOperatorNotificationDeliveryMode.ApplicationMail;

    public async Task<FoundationOperatorNotificationDeliveryResult> DeliverAsync(
        FoundationOperatorNotificationDeliveryEnvelope envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        cancellationToken.ThrowIfCancellationRequested();

        var recipients = Recipients(envelope.Readiness.ToRecipients, envelope.Readiness.CcRecipients);
        if (recipients.Count == 0)
        {
            return Failed("Foundation application mail delivery requires at least one recipient.");
        }

        try
        {
            using var scope = serviceScopeFactory.CreateScope();
            var deliveryService = scope.ServiceProvider.GetService<IFoundationDeliveryService>();
            if (deliveryService is null)
            {
                return Failed("Foundation application mail delivery service is not registered.");
            }

            var subject = BuildSubject(envelope);
            var textBody = BuildTextBody(envelope);
            var baseMetadata = BuildMetadata(envelope);
            var warnings = new List<string>();

            foreach (var recipient in recipients)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await deliveryService.DeliverAsync(
                    new FoundationDeliveryMessage
                    {
                        Recipient = recipient.Address,
                        Subject = subject,
                        MessageType = MessageType,
                        CreatedAtUtc = envelope.DispatchedAtUtc.UtcDateTime,
                        TextBody = textBody,
                        Metadata = MetadataForRecipient(baseMetadata, recipient)
                    },
                    cancellationToken);

                if (!result.Delivered)
                {
                    warnings.Add(
                        $"Foundation application mail delivery returned not delivered for recipient '{recipient.Address}' via '{result.DeliveryKind}'.");
                    return Failed(warnings);
                }
            }

            return new FoundationOperatorNotificationDeliveryResult(
                FoundationOperatorNotificationDeliveryStatus.DeliveredApplicationMail,
                Mode,
                Delivered: true,
                ArtifactPath: null,
                ArtifactFileName: null,
                Warnings: warnings);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(
                exception,
                "FoundationOperatorNotification.ApplicationMailDeliveryFailed applicationId={ApplicationId} eventCode={EventCode}",
                envelope.EventRecord.ApplicationId,
                envelope.EventRecord.EventCode);

            return Failed($"Foundation application mail delivery failed: {exception.GetType().Name}.");
        }
    }

    private static FoundationOperatorNotificationDeliveryResult Failed(string warning) =>
        Failed([warning]);

    private static FoundationOperatorNotificationDeliveryResult Failed(IReadOnlyList<string> warnings) =>
        new(
            FoundationOperatorNotificationDeliveryStatus.Failed,
            FoundationOperatorNotificationDeliveryMode.ApplicationMail,
            Delivered: false,
            ArtifactPath: null,
            ArtifactFileName: null,
            Warnings: warnings);

    private static string BuildSubject(FoundationOperatorNotificationDeliveryEnvelope envelope)
    {
        var eventRecord = envelope.EventRecord;
        var subject = string.Concat(
            "[",
            Truncate(eventRecord.ApplicationId, MaxSubjectPartLength),
            "][",
            eventRecord.Severity,
            "][",
            eventRecord.NormalizedEnvironmentMode,
            "] ",
            Truncate(eventRecord.EventCode, MaxSubjectLength));

        return Truncate(subject, MaxSubjectLength);
    }

    private static string BuildTextBody(FoundationOperatorNotificationDeliveryEnvelope envelope)
    {
        var eventRecord = envelope.EventRecord;
        var definition = envelope.Readiness.MatchedManifestEventDefinition;
        var safeDetails = BoundedSafeDetails(eventRecord.SafeDetails);
        var eventDisplay = string.IsNullOrWhiteSpace(definition?.DisplayName)
            ? eventRecord.EventCode
            : $"{eventRecord.EventCode} ({definition.DisplayName})";

        var builder = new StringBuilder()
            .Append("Application: ")
            .AppendLine(eventRecord.ApplicationId)
            .Append("Event: ")
            .AppendLine(eventDisplay)
            .Append("Severity: ")
            .AppendLine(eventRecord.Severity.ToString())
            .Append("Environment: ")
            .AppendLine(eventRecord.NormalizedEnvironmentMode.ToString())
            .Append("Occurred at UTC: ")
            .AppendLine(eventRecord.OccurredAtUtc.ToString("O"))
            .Append("Dispatched at UTC: ")
            .AppendLine(envelope.DispatchedAtUtc.ToString("O"))
            .Append("Event id: ")
            .AppendLine(eventRecord.EventId.ToString())
            .Append("Deduplication key: ")
            .AppendLine(envelope.DeduplicationKey)
            .Append("Suppression key: ")
            .AppendLine(envelope.SuppressionKey);

        if (!string.IsNullOrWhiteSpace(eventRecord.EnvironmentName))
        {
            builder
                .Append("Environment name: ")
                .AppendLine(eventRecord.EnvironmentName);
        }

        if (!string.IsNullOrWhiteSpace(eventRecord.Source))
        {
            builder
                .Append("Source: ")
                .AppendLine(eventRecord.Source);
        }

        builder
            .AppendLine()
            .AppendLine("Summary:")
            .AppendLine(Truncate(eventRecord.Summary, MaxSummaryLength))
            .AppendLine()
            .AppendLine("Safe details:");

        if (safeDetails.Count == 0)
        {
            builder.AppendLine("- None");
        }
        else
        {
            foreach (var pair in safeDetails)
            {
                builder
                    .Append("- ")
                    .Append(pair.Key)
                    .Append(": ")
                    .AppendLine(pair.Value ?? "(null)");
            }
        }

        builder
            .AppendLine()
            .AppendLine("Note: Raw provider payloads, full candidate lists, credentials, auth headers, tokens, app passwords, SMTP passwords, OAuth secrets, and connection strings are intentionally omitted.");

        return builder.ToString();
    }

    private static Dictionary<string, string?> BuildMetadata(
        FoundationOperatorNotificationDeliveryEnvelope envelope)
    {
        var eventRecord = envelope.EventRecord;
        var metadata = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["operatorNotification.eventId"] = eventRecord.EventId.ToString(),
            ["operatorNotification.applicationId"] = eventRecord.ApplicationId,
            ["operatorNotification.eventCode"] = eventRecord.EventCode,
            ["operatorNotification.severity"] = eventRecord.Severity.ToString(),
            ["operatorNotification.environmentMode"] = eventRecord.NormalizedEnvironmentMode.ToString(),
            ["operatorNotification.environmentName"] = eventRecord.EnvironmentName,
            ["operatorNotification.occurredAtUtc"] = eventRecord.OccurredAtUtc.ToString("O"),
            ["operatorNotification.dispatchedAtUtc"] = envelope.DispatchedAtUtc.ToString("O"),
            ["operatorNotification.dispatchStatus"] = envelope.DispatchStatus.ToString(),
            ["operatorNotification.suppressionKey"] = envelope.SuppressionKey,
            ["operatorNotification.deduplicationKey"] = envelope.DeduplicationKey,
            ["operatorNotification.summary"] = Truncate(eventRecord.Summary, MaxSummaryLength)
        };

        foreach (var pair in BoundedSafeDetails(eventRecord.SafeDetails))
        {
            metadata[$"operatorNotification.safeDetails.{pair.Key}"] = pair.Value;
        }

        return metadata;
    }

    private static Dictionary<string, string?> MetadataForRecipient(
        IReadOnlyDictionary<string, string?> baseMetadata,
        MailRecipient recipient)
    {
        var metadata = new Dictionary<string, string?>(baseMetadata, StringComparer.OrdinalIgnoreCase)
        {
            ["operatorNotification.recipientRole"] = recipient.Role
        };
        return metadata;
    }

    private static IReadOnlyList<MailRecipient> Recipients(
        IReadOnlyList<string> toRecipients,
        IReadOnlyList<string> ccRecipients)
    {
        var recipients = new List<MailRecipient>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        AddRecipients(toRecipients, "To");
        AddRecipients(ccRecipients, "Cc");

        return recipients;

        void AddRecipients(IReadOnlyList<string> values, string role)
        {
            foreach (var value in values)
            {
                if (recipients.Count >= MaxRecipients)
                {
                    return;
                }

                var recipient = NormalizeOptional(value);
                if (recipient is not null && seen.Add(recipient))
                {
                    recipients.Add(new MailRecipient(recipient, role));
                }
            }
        }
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

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record MailRecipient(string Address, string Role);
}
