using Foundation.Dotnet.Application.Audit;

namespace Foundation.Dotnet.Application.Artifacts;

public sealed class CreateArtifactRequest
{
    public ArtifactType ArtifactType { get; set; } = ArtifactType.Other;

    public ArtifactStorageKind? StorageKind { get; set; }

    public ArtifactStatus Status { get; set; } = ArtifactStatus.Available;

    public string? Title { get; set; }

    public string? Description { get; set; }

    public string? Group { get; set; }

    public string? TagsJson { get; set; }

    public string? MimeType { get; set; }

    public string? FileName { get; set; }

    public string? StoragePath { get; set; }

    public string? ExternalUrl { get; set; }

    public string? ContentText { get; set; }

    public byte[]? ContentBytes { get; set; }

    public long? ContentLength { get; set; }

    public string? ContentHash { get; set; }

    /// <summary>Internal SHA-256 of a caller retry key; never expose the raw key.</summary>
    public string? AcquisitionKeyHash { get; set; }

    public string? RunId { get; set; }

    public Guid? JobId { get; set; }

    public Guid? ParentArtifactId { get; set; }

    public string? Producer { get; set; }

    public string? ProducerVersion { get; set; }

    public string? MetadataJson { get; set; }

    public string? RetentionCategory { get; set; }

    public DateTime? ExpiresAtUtc { get; set; }
}

public sealed class ArtifactQueryRequest
{
    public ArtifactType? ArtifactType { get; set; }

    public ArtifactStorageKind? StorageKind { get; set; }

    public ArtifactStatus? Status { get; set; }

    public string? Group { get; set; }

    public string? RunId { get; set; }

    public Guid? JobId { get; set; }

    public Guid? ParentArtifactId { get; set; }

    public string? Producer { get; set; }

    public string? ExactProducer { get; set; }

    public string? ExactTagsJson { get; set; }

    public string? MetadataContains { get; set; }

    public DateTime? CreatedFromUtc { get; set; }

    public DateTime? CreatedToUtc { get; set; }

    public string? CreatedByUserName { get; set; }

    public string? CorrelationId { get; set; }

    public string? TraceId { get; set; }

    public string? Search { get; set; }

    public int Skip { get; set; }

    public int Take { get; set; } = 50;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool CompleteResult { get; set; }
}

public sealed record ArtifactMetadataDto(
    Guid Id,
    ArtifactType ArtifactType,
    ArtifactStorageKind StorageKind,
    ArtifactStatus Status,
    string? Title,
    string? Description,
    string? Group,
    string? TagsJson,
    string? MimeType,
    string? FileName,
    string? FileExtension,
    string? StoragePath,
    string? ExternalUrl,
    long? ContentLength,
    string? ContentHash,
    string? RunId,
    Guid? JobId,
    Guid? ParentArtifactId,
    string? CorrelationId,
    string? TraceId,
    string? RequestId,
    string? Producer,
    string? ProducerVersion,
    string? MetadataJson,
    string RetentionCategory,
    DateTime? ExpiresAtUtc,
    string? CreatedByUserId,
    string? CreatedByUserName,
    string? CreatedByCompanyId,
    string? CreatedByCompanyName,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? AvailableAtUtc,
    DateTime? DeletedAtUtc,
    string? OriginalActorUserId = null,
    string? EffectiveSubjectUserId = null,
    Guid? ImpersonationSessionId = null,
    DateTime? ImpersonationStartedAtUtc = null,
    string? ImpersonationStartReason = null,
    string? ImpersonationCorrelationId = null);

public sealed record ArtifactContentResult(
    Guid ArtifactId,
    ArtifactStorageKind StorageKind,
    ArtifactType ArtifactType,
    string? FileName,
    string? MimeType,
    string? ContentText,
    byte[]? ContentBytes,
    string? ExternalUrl)
{
    public byte[] GetBytes() =>
        ContentBytes ?? System.Text.Encoding.UTF8.GetBytes(ContentText ?? string.Empty);
}

public interface IArtifactService
{
    Task<Guid> CreateAsync(
        CreateArtifactRequest request,
        CancellationToken cancellationToken = default);

    Task<ArtifactMetadataDto?> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<PagedResult<ArtifactMetadataDto>> QueryAsync(
        ArtifactQueryRequest request,
        CancellationToken cancellationToken = default);

    Task<ArtifactContentResult?> GetContentAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<bool> ArchiveAsync(
        Guid id,
        string? reason = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Lets a host apply resource-level read policy to Foundation's generic
/// artifact metadata and content endpoints. An empty policy collection keeps
/// Foundation's permission-only default; every registered policy must allow
/// an artifact before the endpoint exposes it.
/// </summary>
public interface IFoundationArtifactEndpointAccessPolicy
{
    Task<bool> CanReadAsync(
        ArtifactMetadataDto artifact,
        CancellationToken cancellationToken = default);
}

public interface IArtifactPublicationService
{
    Task<bool> PublishAsync(
        Guid artifactId,
        CancellationToken cancellationToken = default);

    Task<bool> FailProvisionalAsync(
        Guid artifactId,
        string reasonCode,
        CancellationToken cancellationToken = default);
}

public interface IArtifactProvisionalContentService
{
    Task<ArtifactContentResult?> GetCreatedContentAsync(
        Guid artifactId,
        CancellationToken cancellationToken = default);
}

public sealed record ArtifactParentChildCreateResult(
    Guid ParentArtifactId,
    Guid ChildArtifactId);

public interface IArtifactParentChildCreateService
{
    Task<ArtifactParentChildCreateResult> CreateAsync(
        CreateArtifactRequest parentRequest,
        Func<Guid, CreateArtifactRequest> childRequestFactory,
        CancellationToken cancellationToken = default);
}
