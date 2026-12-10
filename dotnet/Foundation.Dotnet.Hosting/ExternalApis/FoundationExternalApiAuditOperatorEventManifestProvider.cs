using Foundation.Dotnet.Application.OperatorNotifications;

namespace Foundation.Dotnet.Hosting.ExternalApis;

internal sealed class FoundationExternalApiAuditOperatorEventManifestProvider
    : IFoundationOperatorEventManifestProvider
{
    internal const string ApplicationId = "Foundation";
    internal const string PermanentGapEventCode = "ExternalApis.AuditEvidencePermanentGap";

    public FoundationOperatorEventManifest GetManifest() =>
        new()
        {
            ApplicationId = ApplicationId,
            ApplicationDisplayName = "Foundation",
            EventDefinitions =
            [
                new FoundationOperatorEventDefinition
                {
                    EventCode = PermanentGapEventCode,
                    DisplayName = "Outbound audit evidence permanent gap",
                    DefaultSeverity = FoundationOperatorEventSeverity.Limited,
                    Category = "System operations",
                    Feature = "ExternalApis",
                    Description = "A redacted outbound HTTP attempt could not be restored to the dedicated audit store within its bounded retry policy.",
                    SafeSummaryTemplate = "Outbound API audit evidence reached a permanent gap.",
                    RecommendedContextKeys =
                    [
                        "debtId",
                        "auditAttemptId",
                        "logicalCallId",
                        "providerName",
                        "endpointName",
                        "attemptOrdinal",
                        "debtAttemptCount",
                        "debtMaximumAttempts",
                        "failureCode"
                    ],
                    AllowedContextKeys =
                    [
                        "debtId",
                        "auditAttemptId",
                        "logicalCallId",
                        "providerName",
                        "endpointName",
                        "attemptOrdinal",
                        "debtAttemptCount",
                        "debtMaximumAttempts",
                        "failureCode"
                    ]
                }
            ]
        };
}
