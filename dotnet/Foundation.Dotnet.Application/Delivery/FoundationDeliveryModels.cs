namespace Foundation.Dotnet.Application.Delivery;

public enum FoundationDeliveryMode
{
    File = 1,
    Smtp = 2,
    FileAndSmtp = 3,
    Gmail = 4
}

public sealed class FoundationDeliveryOptions
{
    public const string SectionName = "Foundation:Delivery";

    public bool Enabled { get; set; } = true;

    public FoundationDeliveryMode Mode { get; set; } = FoundationDeliveryMode.File;

    public bool FileDeliveryEnabled { get; set; } = true;

    public List<string> FileDeliveryAllowedEnvironments { get; set; } =
    [
        "Development",
        "Test"
    ];

    public string FileOutboxPath { get; set; } = "artifacts/foundation-delivery/outbox";

    public bool CleanupExpiredFilesOnWrite { get; set; } = true;

    public int FileOutboxListLimit { get; set; } = 50;

    public FoundationSmtpDeliveryOptions Smtp { get; set; } = new();

    public FoundationGmailDeliveryOptions Gmail { get; set; } = new();

    /// <summary>
    /// Protected deployment-owned distribution addresses keyed by opaque,
    /// code-owned aliases. Producers and durable event payloads carry only the
    /// alias; the address is resolved at terminal delivery.
    /// </summary>
    public Dictionary<string, string> DistributionAliases { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public bool UsesFileDelivery() =>
        Mode is FoundationDeliveryMode.File or FoundationDeliveryMode.FileAndSmtp;

    public bool UsesSmtpDelivery() =>
        Mode is FoundationDeliveryMode.Smtp or FoundationDeliveryMode.FileAndSmtp;
}

public sealed class FoundationGmailDeliveryOptions
{
    public string FromAddress { get; set; } = string.Empty;
    public string? FromName { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    /// <summary>Optional installation allowlist, for bounded development and acceptance delivery.</summary>
    public List<string> AllowedRecipients { get; set; } = [];
    public int TimeoutSeconds { get; set; } = 30;
}

public sealed class FoundationSmtpDeliveryOptions
{
    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 25;

    public bool UseStartTls { get; set; }

    public string FromAddress { get; set; } = string.Empty;

    public string? FromName { get; set; }

    public string? Username { get; set; }

    public string? Password { get; set; }

    public int TimeoutSeconds { get; set; } = 30;
}

public sealed class FoundationDeliveryMessage
{
    public string Recipient { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string MessageType { get; set; } = string.Empty;

    public string? TextBody { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? ExpiresAtUtc { get; set; }

    public string? ActionUrl { get; set; }

    public string? ActionLabel { get; set; }

    public string? ResetUrl
    {
        get => ActionUrl;
        set => ActionUrl = value;
    }

    public Dictionary<string, string?> Metadata { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed record FoundationDeliveryResult(
    bool Delivered,
    string DeliveryKind,
    string? MessageId = null,
    IReadOnlyList<FoundationDeliveryProviderResult>? Providers = null);

public sealed record FoundationDeliveryProviderResult(
    string DeliveryKind,
    bool Delivered,
    string? MessageId = null);

public sealed record FoundationSmtpSendRequest(
    string Host,
    int Port,
    bool UseStartTls,
    string FromAddress,
    string? FromName,
    string? Username,
    string? Password,
    string ToAddress,
    string Subject,
    string TextBody,
    string MessageType,
    int TimeoutSeconds,
    string? HtmlBody = null,
    IReadOnlyList<FoundationMailInlineResource>? InlineResources = null);

public sealed record FoundationMailInlineResource(
    string ContentId,
    string MediaType,
    ReadOnlyMemory<byte> Content);

public sealed record FoundationMailDateTimeDisplayPolicy(
    string Locale,
    string TimeZoneId,
    string TimeZoneDisplayName);

/// <summary>
/// Immutable, code-owned host branding for Foundation direct identity mail.
/// The contract is deliberately limited to presentation values; purpose copy
/// and security semantics remain Foundation-owned.
/// </summary>
public sealed record FoundationIdentityMailTemplateManifest(
    string ContractVersion,
    string ProductName,
    string LogoAlternativeText,
    FoundationMailInlineResource Logo,
    int LogoDisplayWidth,
    int LogoDisplayHeight,
    string OuterBackgroundColor,
    string CardBackgroundColor,
    string PrimaryColor,
    string AccentColor,
    string TextColor,
    string MutedTextColor,
    string FooterText,
    FoundationMailDateTimeDisplayPolicy? DateTimeDisplay = null);

public sealed record FoundationIdentityMailContent(
    string TextBody,
    string HtmlBody,
    IReadOnlyList<FoundationMailInlineResource> InlineResources);

public sealed record FoundationDeliveryOutboxMessageDto(
    string MessageId,
    string MessageType,
    string Recipient,
    string Subject,
    DateTime CreatedAtUtc,
    DateTime? ExpiresAtUtc,
    bool IsExpired,
    bool HasResetUrl,
    bool HasActionUrl = false,
    string? ActionLabel = null);

public sealed record FoundationDeliveryOutboxMessageDetailDto(
    string MessageId,
    string MessageType,
    string Recipient,
    string Subject,
    DateTime CreatedAtUtc,
    DateTime? ExpiresAtUtc,
    bool IsExpired,
    string? ResetUrl,
    IReadOnlyDictionary<string, string?> Metadata,
    string? ActionUrl = null,
    string? ActionLabel = null);

public sealed record FoundationDeliveryOutboxDownload(
    string FileName,
    string ContentType,
    byte[] Content);
