using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class ArtifactPurgeReceipt
{
    public Guid Id { get; set; }
    public Guid ArtifactId { get; set; }
    public Guid RequestId { get; set; }
    public ArtifactStorageKind StorageKind { get; set; }
    public string ArtifactType { get; set; } = string.Empty;
    public Guid? JobId { get; set; }
    public string? Producer { get; set; }
    public string RetentionCategory { get; set; } = string.Empty;
    public string? ContentHash { get; set; }
    public string? ActorUserId { get; set; }
    public string PolicyCode { get; set; } = string.Empty;
    public string ReasonCode { get; set; } = string.Empty;
    public bool ManualRetentionOverride { get; set; }
    public DateTime EligibleAtUtc { get; set; }
    public DateTime DeletedAtUtc { get; set; }
    public DateTime PurgedAtUtc { get; set; }
    public bool PhysicalCleanupCompleted { get; set; }
    public DateTime? PhysicalCleanupCompletedAtUtc { get; set; }
}
