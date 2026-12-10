using Foundation.Dotnet.Application.Settings;

namespace Foundation.Dotnet.Infrastructure.Settings;

public sealed class FoundationSettingValueEntity
{
    public Guid Id { get; set; }

    public string AppId { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public FoundationSettingScope Scope { get; set; }

    public Guid? UserId { get; set; }

    public string ValueJson { get; set; } = string.Empty;

    public FoundationSettingValueType ValueType { get; set; }

    public Guid? UpdatedByUserId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
