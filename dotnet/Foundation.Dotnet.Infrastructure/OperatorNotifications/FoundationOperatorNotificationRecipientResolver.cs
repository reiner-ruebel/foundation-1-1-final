using Foundation.Dotnet.Application.OperatorNotifications;
using Microsoft.Extensions.Options;

namespace Foundation.Dotnet.Infrastructure.OperatorNotifications;

public sealed class FoundationOperatorNotificationRecipientResolver(
    IOptions<FoundationOperatorNotificationOptions> options,
    IFoundationOperatorEventManifestRegistry manifestRegistry) : IFoundationOperatorNotificationRecipientResolver
{
    public FoundationOperatorNotificationRecipientResolution Resolve(
        FoundationOperatorNotificationRecipientResolutionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var applicationId = NormalizeRequired(request.ApplicationId, nameof(request.ApplicationId));
        var environmentMode = FoundationOperatorEnvironmentNormalizer.Normalize(request.EnvironmentName);
        var warnings = new List<string>();
        var notificationOptions = options.Value;
        var matchedDefinition = string.IsNullOrWhiteSpace(request.EventCode)
            ? null
            : manifestRegistry.FindDefinition(applicationId, request.EventCode);

        if (!notificationOptions.Applications.TryGetValue(applicationId, out var applicationOptions))
        {
            return EmptyResolution(
                request,
                applicationId,
                environmentMode,
                matchedDefinition,
                warnings);
        }

        applicationOptions.Environments.TryGetValue(environmentMode.ToString(), out var environmentOptions);

        var toRecipients = NormalizeRecipients(
            environmentOptions?.Recipients,
            "Recipients",
            warnings,
            alreadyIncluded: null);
        var ccRecipients = NormalizeRecipients(
            environmentOptions?.Cc,
            "Cc",
            warnings,
            alreadyIncluded: toRecipients);

        return new FoundationOperatorNotificationRecipientResolution(
            Enabled: notificationOptions.Enabled && applicationOptions.Enabled,
            ApplicationId: applicationId,
            EventCode: NormalizeOptional(request.EventCode),
            Severity: request.Severity,
            EnvironmentName: NormalizeOptional(request.EnvironmentName),
            EnvironmentMode: environmentMode,
            ToRecipients: toRecipients,
            CcRecipients: ccRecipients,
            ValidationWarnings: warnings,
            MatchedManifestEventDefinition: matchedDefinition);
    }

    private static FoundationOperatorNotificationRecipientResolution EmptyResolution(
        FoundationOperatorNotificationRecipientResolutionRequest request,
        string applicationId,
        FoundationOperatorEnvironmentMode environmentMode,
        FoundationOperatorEventDefinition? matchedDefinition,
        IReadOnlyList<string> warnings) =>
        new(
            Enabled: false,
            ApplicationId: applicationId,
            EventCode: NormalizeOptional(request.EventCode),
            Severity: request.Severity,
            EnvironmentName: NormalizeOptional(request.EnvironmentName),
            EnvironmentMode: environmentMode,
            ToRecipients: [],
            CcRecipients: [],
            ValidationWarnings: warnings,
            MatchedManifestEventDefinition: matchedDefinition);

    private static IReadOnlyList<string> NormalizeRecipients(
        IReadOnlyCollection<string>? recipients,
        string listName,
        List<string> warnings,
        IReadOnlyCollection<string>? alreadyIncluded)
    {
        if (recipients is null || recipients.Count == 0)
        {
            return [];
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (alreadyIncluded is not null)
        {
            foreach (var recipient in alreadyIncluded)
            {
                seen.Add(recipient);
            }
        }

        foreach (var configuredRecipient in recipients)
        {
            var recipient = NormalizeOptional(configuredRecipient);
            if (recipient is null)
            {
                continue;
            }

            if (!LooksLikeEmailAddress(recipient))
            {
                warnings.Add(
                    $"Foundation:OperatorNotifications {listName} entry '{recipient}' does not look like an email address.");
                continue;
            }

            if (seen.Add(recipient))
            {
                result.Add(recipient);
            }
        }

        return result;
    }

    private static bool LooksLikeEmailAddress(string value)
    {
        if (value.Any(char.IsWhiteSpace))
        {
            return false;
        }

        var atIndex = value.IndexOf('@');
        if (atIndex <= 0 || atIndex != value.LastIndexOf('@') || atIndex == value.Length - 1)
        {
            return false;
        }

        var domain = value[(atIndex + 1)..];
        return domain.Contains('.', StringComparison.Ordinal) &&
               !domain.StartsWith(".", StringComparison.Ordinal) &&
               !domain.EndsWith(".", StringComparison.Ordinal);
    }

    private static string NormalizeRequired(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Foundation operator notification {name} must not be empty.");
        }

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
