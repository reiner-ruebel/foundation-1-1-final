namespace Foundation.Dotnet.Application.OperatorNotifications;

public enum FoundationOperatorEventSeverity
{
    Critical = 1,
    Limited = 2,
    Info = 3
}

public enum FoundationOperatorEnvironmentMode
{
    Development = 1,
    Sandbox = 2,
    Production = 3,
    Other = 4,
    Unknown = 5
}

public enum FoundationOperatorNotificationDeliveryMode
{
    Disabled = 0,
    NoSend = 1,
    File = 2,
    Smtp = 3,
    ApplicationMail = 4
}

public sealed class FoundationOperatorNotificationOptions
{
    public const string SectionName = "Foundation:OperatorNotifications";

    public bool Enabled { get; set; }

    public FoundationOperatorNotificationDeliveryOptions Delivery { get; set; } = new();

    public FoundationOperatorNotificationDispatchOptions Dispatch { get; set; } = new();

    public Dictionary<string, FoundationOperatorNotificationApplicationOptions> Applications { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}

public sealed class FoundationOperatorNotificationDispatchOptions
{
    public int SuppressionWindowMinutes { get; set; } = 60;
}

public sealed class FoundationOperatorNotificationDeliveryOptions
{
    public FoundationOperatorNotificationDeliveryMode Mode { get; set; } =
        FoundationOperatorNotificationDeliveryMode.Disabled;

    public string DefaultFromAddress { get; set; } = string.Empty;

    public string? DefaultFromDisplayName { get; set; }

    public FoundationOperatorNotificationSmtpOptions Smtp { get; set; } = new();

    public FoundationOperatorNotificationFileOptions File { get; set; } = new();
}

public sealed class FoundationOperatorNotificationSmtpOptions
{
    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 25;

    public bool EnableSsl { get; set; }

    public string? Username { get; set; }

    public string? Password { get; set; }
}

public sealed class FoundationOperatorNotificationFileOptions
{
    public string Directory { get; set; } = string.Empty;
}

public sealed class FoundationOperatorNotificationApplicationOptions
{
    public bool Enabled { get; set; }

    public Dictionary<string, FoundationOperatorNotificationEnvironmentOptions> Environments { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}

public sealed class FoundationOperatorNotificationEnvironmentOptions
{
    public FoundationOperatorNotificationDeliveryMode? DeliveryMode { get; set; }

    public List<string> Recipients { get; set; } = [];

    public List<string> Cc { get; set; } = [];
}

public sealed class FoundationOperatorEventManifest
{
    public string ApplicationId { get; set; } = string.Empty;

    public string ApplicationDisplayName { get; set; } = string.Empty;

    public List<FoundationOperatorEventDefinition> EventDefinitions { get; set; } = [];
}

public sealed class FoundationOperatorEventDefinition
{
    public string ApplicationId { get; set; } = string.Empty;

    public string EventCode { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public FoundationOperatorEventSeverity DefaultSeverity { get; set; } = FoundationOperatorEventSeverity.Info;

    public string? Category { get; set; }

    public string? Feature { get; set; }

    public string? Description { get; set; }

    public string? SafeSummaryTemplate { get; set; }

    public List<string> RecommendedContextKeys { get; set; } = [];

    public List<string> AllowedContextKeys { get; set; } = [];
}

public sealed class FoundationOperatorEventRequest
{
    public Guid? EventId { get; set; }

    public string ApplicationId { get; set; } = string.Empty;

    public string EventCode { get; set; } = string.Empty;

    public DateTimeOffset? OccurredAtUtc { get; set; }

    public FoundationOperatorEventSeverity? Severity { get; set; }

    public string? Source { get; set; }

    public string? EnvironmentName { get; set; }

    public string Summary { get; set; } = string.Empty;

    public Dictionary<string, string?> SafeDetails { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string? UserId { get; set; }

    public string? UserEmail { get; set; }

    public string? CompanyId { get; set; }

    public string? CompanyName { get; set; }
}

public sealed record FoundationOperatorEventRecord(
    Guid EventId,
    string ApplicationId,
    string EventCode,
    DateTimeOffset OccurredAtUtc,
    FoundationOperatorEventSeverity Severity,
    string? Source,
    string? EnvironmentName,
    FoundationOperatorEnvironmentMode NormalizedEnvironmentMode,
    string Summary,
    IReadOnlyDictionary<string, string?> SafeDetails,
    string? UserId,
    string? UserEmail,
    string? CompanyId,
    string? CompanyName);

public sealed record FoundationOperatorNotificationRecipientResolutionRequest(
    string ApplicationId,
    string? EnvironmentName,
    FoundationOperatorEventSeverity Severity,
    string? EventCode = null);

public sealed record FoundationOperatorNotificationRecipientResolution(
    bool Enabled,
    string ApplicationId,
    string? EventCode,
    FoundationOperatorEventSeverity Severity,
    string? EnvironmentName,
    FoundationOperatorEnvironmentMode EnvironmentMode,
    IReadOnlyList<string> ToRecipients,
    IReadOnlyList<string> CcRecipients,
    IReadOnlyList<string> ValidationWarnings,
    FoundationOperatorEventDefinition? MatchedManifestEventDefinition);

public sealed record FoundationOperatorNotificationReadinessRequest(
    string ApplicationId,
    string? EnvironmentName,
    FoundationOperatorEventSeverity Severity,
    string? EventCode = null);

public sealed record FoundationOperatorNotificationReadinessResult(
    string ApplicationId,
    string? EventCode,
    string? EnvironmentName,
    FoundationOperatorEnvironmentMode EnvironmentMode,
    bool OperatorNotificationsEnabled,
    bool ApplicationNotificationsEnabled,
    FoundationOperatorNotificationDeliveryMode DeliveryMode,
    bool DeliveryConfigured,
    bool RecipientsConfigured,
    bool CanDispatch,
    IReadOnlyList<string> ToRecipients,
    IReadOnlyList<string> CcRecipients,
    IReadOnlyList<string> Warnings,
    FoundationOperatorEventDefinition? MatchedManifestEventDefinition);

public enum FoundationOperatorNotificationDispatchStatus
{
    DispatchedNoSend = 1,
    SkippedDisabled = 2,
    SkippedNotReady = 3,
    SuppressedDuplicate = 4,
    UnknownEventCode = 5,
    DeliveryModeNotImplemented = 6,
    Failed = 7,
    DispatchedFile = 8,
    DispatchedApplicationMail = 9
}

public enum FoundationOperatorNotificationDeliveryStatus
{
    DeliveredFile = 1,
    NotImplemented = 2,
    Failed = 3,
    DeliveredApplicationMail = 4
}

public sealed class FoundationOperatorNotificationDispatchRequest
{
    public FoundationOperatorEventRequest Event { get; set; } = new();

    public string? DeduplicationKey { get; set; }
}

public sealed record FoundationOperatorNotificationDispatchResult(
    FoundationOperatorNotificationDispatchStatus Status,
    FoundationOperatorEventRecord? EventRecord,
    string? ApplicationId,
    string? EventCode,
    FoundationOperatorEventSeverity? EffectiveSeverity,
    string? EnvironmentName,
    FoundationOperatorEnvironmentMode EnvironmentMode,
    FoundationOperatorNotificationDeliveryMode DeliveryMode,
    bool Suppressed,
    string SuppressionKey,
    DateTimeOffset? SuppressedUntilUtc,
    TimeSpan SuppressionWindow,
    IReadOnlyList<string> Warnings,
    FoundationOperatorNotificationReadinessResult? Readiness)
{
    public FoundationOperatorNotificationDeliveryResult? Delivery { get; init; }
}

public sealed record FoundationOperatorNotificationDeliveryEnvelope(
    FoundationOperatorEventRecord EventRecord,
    FoundationOperatorNotificationReadinessResult Readiness,
    FoundationOperatorNotificationDispatchStatus DispatchStatus,
    string SuppressionKey,
    string DeduplicationKey,
    DateTimeOffset DispatchedAtUtc);

public sealed record FoundationOperatorNotificationDeliveryResult(
    FoundationOperatorNotificationDeliveryStatus Status,
    FoundationOperatorNotificationDeliveryMode Mode,
    bool Delivered,
    string? ArtifactPath,
    string? ArtifactFileName,
    IReadOnlyList<string> Warnings);

public sealed record FoundationOperatorNotificationSuppressionRequest(
    string ApplicationId,
    string EventCode,
    FoundationOperatorEnvironmentMode EnvironmentMode,
    string DeduplicationKey,
    DateTimeOffset OccurredAtUtc,
    TimeSpan SuppressionWindow);

public sealed record FoundationOperatorNotificationSuppressionResult(
    bool Suppressed,
    string SuppressionKey,
    DateTimeOffset? SuppressedUntilUtc);

public interface IFoundationOperatorEventManifestProvider
{
    FoundationOperatorEventManifest GetManifest();
}

public interface IFoundationOperatorEventManifestRegistry
{
    IReadOnlyList<FoundationOperatorEventManifest> GetManifests();

    FoundationOperatorEventManifest? FindManifest(string applicationId);

    IReadOnlyList<FoundationOperatorEventDefinition> GetDefinitions(string applicationId);

    FoundationOperatorEventDefinition? FindDefinition(string applicationId, string eventCode);
}

public interface IFoundationOperatorNotificationRecipientResolver
{
    FoundationOperatorNotificationRecipientResolution Resolve(
        FoundationOperatorNotificationRecipientResolutionRequest request);
}

public interface IFoundationOperatorNotificationReadinessEvaluator
{
    FoundationOperatorNotificationReadinessResult Evaluate(
        FoundationOperatorNotificationReadinessRequest request);
}

public interface IFoundationOperatorNotificationDispatcher
{
    Task<FoundationOperatorNotificationDispatchResult> DispatchAsync(
        FoundationOperatorNotificationDispatchRequest request,
        CancellationToken cancellationToken = default);
}

public interface IFoundationOperatorNotificationDeliveryAdapter
{
    FoundationOperatorNotificationDeliveryMode Mode { get; }

    Task<FoundationOperatorNotificationDeliveryResult> DeliverAsync(
        FoundationOperatorNotificationDeliveryEnvelope envelope,
        CancellationToken cancellationToken = default);
}

public interface IFoundationOperatorNotificationSuppressionStore
{
    FoundationOperatorNotificationSuppressionResult CheckAndRecord(
        FoundationOperatorNotificationSuppressionRequest request);
}
