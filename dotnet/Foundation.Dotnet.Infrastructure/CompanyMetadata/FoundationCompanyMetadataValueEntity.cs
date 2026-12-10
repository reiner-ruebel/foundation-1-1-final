using Foundation.Dotnet.Application.CompanyMetadata;

namespace Foundation.Dotnet.Infrastructure.CompanyMetadata;

public sealed class FoundationCompanyMetadataValueEntity
{
    public Guid Id { get; set; }

    public Guid CompanyId { get; set; }

    public string AppId { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string ValueJson { get; set; } = string.Empty;

    public FoundationCompanyMetadataValueType ValueType { get; set; }

    public Guid? UpdatedByUserId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public string ConcurrencyStamp { get; set; } = Guid.NewGuid().ToString("N");
}
