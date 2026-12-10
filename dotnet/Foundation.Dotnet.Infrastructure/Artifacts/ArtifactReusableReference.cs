using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

// Scalar correlations deliberately have no cascade/restrict FKs: retained history
// must survive authorized artifact/job cleanup without making released holds eternal.
public sealed class ArtifactProducerProvenance
{
    public Guid ArtifactId { get; set; }
    public Guid ProducerOperationId { get; set; }
    public string? ProducerRunId { get; set; }
    public string ProducerIntentSha256 { get; set; } = null!;
    public ArtifactStorageKind StorageKind { get; set; }
    public string StorageIdentity { get; set; } = null!;
    public long ContentLength { get; set; }
    public string ContentSha256 { get; set; } = null!;
    public DateTime RegisteredAtUtc { get; set; }
    internal ArtifactSourceBinding Binding() => new(ArtifactId, ProducerOperationId, ProducerRunId,
        ProducerIntentSha256, StorageKind, StorageIdentity, ContentLength, ContentSha256);
}

public sealed class ArtifactConsumerReference
{
    public Guid ArtifactId { get; set; }
    public Guid ConsumerOperationId { get; set; }
    public Guid ProducerOperationId { get; set; }
    public string? ProducerRunId { get; set; }
    public string ProducerIntentSha256 { get; set; } = null!;
    public ArtifactStorageKind StorageKind { get; set; }
    public string StorageIdentity { get; set; } = null!;
    public long ContentLength { get; set; }
    public string ContentSha256 { get; set; } = null!;
    public string ConsumerIntentSha256 { get; set; } = null!;
    public int InitialLeaseAttempt { get; set; }
    public DateTime AcquiredAtUtc { get; set; }
    public DateTime? ReleasedAtUtc { get; set; }
    internal ArtifactSourceBinding Binding() => new(ArtifactId, ProducerOperationId, ProducerRunId,
        ProducerIntentSha256, StorageKind, StorageIdentity, ContentLength, ContentSha256);
}
