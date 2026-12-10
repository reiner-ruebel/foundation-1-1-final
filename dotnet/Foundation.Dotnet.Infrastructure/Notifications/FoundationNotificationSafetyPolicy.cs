using Foundation.Dotnet.Application.Notifications;
using System.Text.RegularExpressions;

namespace Foundation.Dotnet.Infrastructure.Notifications;

/// <summary>
/// The sole durable-input boundary for authenticated notifications. The
/// contract intentionally admits only structured identifiers and registered,
/// code-defined descriptors. It has no free-form string admission path that
/// could turn this generic state store into a message or link store.
/// </summary>
internal static partial class FoundationNotificationSafetyPolicy
{
    internal const int MaxSubjectKeyLength = 128;
    internal const int MaxProducerKeyLength = 128;
    internal const int MaxTypeKeyLength = 128;
    internal const int MaxIdempotencyKeyLength = 128;
    internal const int MaxDestinationKeyLength = 128;
    internal const int MaxDestinationReferenceLength = 128;

    public static ValidatedPublishRequest ValidatePublishRequest(
        FoundationNotificationPublishRequest request,
        DateTime nowUtc,
        IFoundationNotificationDescriptorRegistry descriptorRegistry)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(descriptorRegistry);

        if (request.RecipientSubjectKey is null ||
            request.IdempotencyKey is null ||
            request.DestinationReference is null ||
            request.Descriptor is null ||
            !descriptorRegistry.IsRegistered(request.Descriptor))
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "Notification values must be structured, non-content-bearing values from a registered code-defined descriptor.");
        }

        var recipientSubjectKey = request.RecipientSubjectKey.ToStorageKey();
        var producerKey = request.Descriptor.ProducerKey;
        var typeKey = request.Descriptor.TypeKey;
        var idempotencyKey = request.IdempotencyKey.ToStorageKey();
        var destinationKey = request.Descriptor.DestinationKey;
        var destinationReference = request.DestinationReference.ToStorageKey();

        if (request.ExpiresAtUtc.Kind != DateTimeKind.Utc || request.ExpiresAtUtc <= nowUtc)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request.ExpiresAtUtc),
                "Notification expiry must be a required future UTC timestamp.");
        }

        return new ValidatedPublishRequest(
            recipientSubjectKey,
            producerKey,
            typeKey,
            idempotencyKey,
            destinationKey,
            destinationReference,
            request.ExpiresAtUtc);
    }

    public static bool IsValidRecipientSubjectKey(FoundationNotificationSubjectKey? value) =>
        value is not null && value.UserId != Guid.Empty;

    public static bool IsSafeApplicationPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            value.Length > 512 ||
            value.Any(char.IsControl) ||
            value.Contains('\\') ||
            value.Contains('?') ||
            value.Contains('#') ||
            value.Contains('%') ||
            !value.StartsWith("/app/", StringComparison.Ordinal) ||
            value.StartsWith("//", StringComparison.Ordinal) ||
            value.Contains(":", StringComparison.Ordinal))
        {
            return false;
        }

        var segments = value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length >= 2 &&
               segments.All(segment =>
                   segment is not "." and not ".." &&
                   PathSegmentPattern().IsMatch(segment));
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_-]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex PathSegmentPattern();

    internal sealed record ValidatedPublishRequest(
        string RecipientSubjectKey,
        string ProducerKey,
        string TypeKey,
        string IdempotencyKey,
        string DestinationKey,
        string DestinationReference,
        DateTime ExpiresAtUtc);
}
