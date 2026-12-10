namespace Foundation.Dotnet.Infrastructure.UiPreferences;

public sealed class FoundationUiPreferenceEntity
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string Scope { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string ValueJson { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
