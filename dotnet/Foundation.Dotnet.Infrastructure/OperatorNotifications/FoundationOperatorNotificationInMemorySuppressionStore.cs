using System.Collections.Concurrent;
using Foundation.Dotnet.Application.OperatorNotifications;

namespace Foundation.Dotnet.Infrastructure.OperatorNotifications;

public sealed class FoundationOperatorNotificationInMemorySuppressionStore : IFoundationOperatorNotificationSuppressionStore
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> suppressedUntilByKey = new(StringComparer.Ordinal);

    public FoundationOperatorNotificationSuppressionResult CheckAndRecord(
        FoundationOperatorNotificationSuppressionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var suppressionKey = BuildSuppressionKey(request);
        if (request.SuppressionWindow <= TimeSpan.Zero)
        {
            return new FoundationOperatorNotificationSuppressionResult(
                Suppressed: false,
                SuppressionKey: suppressionKey,
                SuppressedUntilUtc: null);
        }

        var now = request.OccurredAtUtc;
        var nextSuppressedUntilUtc = now.Add(request.SuppressionWindow);

        RemoveExpiredEntries(now);

        while (true)
        {
            if (suppressedUntilByKey.TryGetValue(suppressionKey, out var existingSuppressedUntilUtc))
            {
                if (existingSuppressedUntilUtc > now)
                {
                    return new FoundationOperatorNotificationSuppressionResult(
                        Suppressed: true,
                        SuppressionKey: suppressionKey,
                        SuppressedUntilUtc: existingSuppressedUntilUtc);
                }

                if (suppressedUntilByKey.TryUpdate(
                        suppressionKey,
                        nextSuppressedUntilUtc,
                        existingSuppressedUntilUtc))
                {
                    return new FoundationOperatorNotificationSuppressionResult(
                        Suppressed: false,
                        SuppressionKey: suppressionKey,
                        SuppressedUntilUtc: nextSuppressedUntilUtc);
                }

                continue;
            }

            if (suppressedUntilByKey.TryAdd(suppressionKey, nextSuppressedUntilUtc))
            {
                return new FoundationOperatorNotificationSuppressionResult(
                    Suppressed: false,
                    SuppressionKey: suppressionKey,
                    SuppressedUntilUtc: nextSuppressedUntilUtc);
            }
        }
    }

    private void RemoveExpiredEntries(DateTimeOffset now)
    {
        foreach (var entry in suppressedUntilByKey)
        {
            if (entry.Value <= now)
            {
                // Another caller may have renewed this bucket since enumeration.
                suppressedUntilByKey.TryRemove(entry);
            }
        }
    }

    private static string BuildSuppressionKey(FoundationOperatorNotificationSuppressionRequest request) =>
        string.Join(
            "|",
            NormalizeKeyPart(request.ApplicationId),
            NormalizeKeyPart(request.EventCode),
            request.EnvironmentMode.ToString().ToUpperInvariant(),
            NormalizeKeyPart(request.DeduplicationKey));

    private static string NormalizeKeyPart(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? "DEFAULT"
            : string.Join(" ", value.Trim().ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
