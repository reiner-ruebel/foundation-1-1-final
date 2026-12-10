using Foundation.Dotnet.Application.Artifacts;
using Foundation.Dotnet.Infrastructure.MigrationRuns;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class Artifact
{
    public Guid Id { get; set; }
    public ArtifactType ArtifactType { get; set; }
    public ArtifactStorageKind StorageKind { get; set; }
    public ArtifactStatus Status { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? Group { get; set; }
    public string? TagsJson { get; set; }
    public string? MimeType { get; set; }
    public string? FileName { get; set; }
    public string? FileExtension { get; set; }
    public string? StoragePath { get; set; }
    public string? ExternalUrl { get; set; }
    public long? ContentLength { get; set; }
    public string? ContentHash { get; set; }
    public string? AcquisitionKeyHash { get; set; }
    public string? RunId { get; set; }
    public Guid? JobId { get; set; }
    public Guid? ParentArtifactId { get; set; }
    public string? CorrelationId { get; set; }
    public string? TraceId { get; set; }
    public string? RequestId { get; set; }
    public string? Producer { get; set; }
    public string? ProducerVersion { get; set; }
    public string? MetadataJson { get; set; }
    public string RetentionCategory { get; set; } = "Operational";
    public DateTime? ExpiresAtUtc { get; set; }
    public string? CreatedByUserId { get; set; }
    public string? CreatedByUserName { get; set; }
    public string? CreatedByCompanyId { get; set; }
    public string? CreatedByCompanyName { get; set; }
    public string? OriginalActorUserId { get; set; }
    public string? EffectiveSubjectUserId { get; set; }
    public Guid? ImpersonationSessionId { get; set; }
    public DateTime? ImpersonationStartedAtUtc { get; set; }
    public string? ImpersonationStartReason { get; set; }
    public string? ImpersonationCorrelationId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public DateTime? AvailableAtUtc { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public ArtifactContent? Content { get; set; }
    public List<ArtifactLifecycleActivity> LifecycleActivities { get; set; } = [];
    public MigrationRunArtifactAssociation? MigrationRunArtifactAssociation { get; set; }
}
