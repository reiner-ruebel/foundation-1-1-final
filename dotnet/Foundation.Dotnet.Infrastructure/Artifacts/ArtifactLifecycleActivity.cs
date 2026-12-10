using Foundation.Dotnet.Application.Artifacts;

namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class ArtifactLifecycleActivity
{
    public Guid Id { get; set; }
    public Guid ArtifactId { get; set; }
    public Artifact? Artifact { get; set; }
    public ArtifactLifecycleAction Action { get; set; }
    public ArtifactStatus FromStatus { get; set; }
    public ArtifactStatus ToStatus { get; set; }
    public string? ActorUserId { get; set; }
    public string? OriginalActorUserId { get; set; }
    public string? EffectiveSubjectUserId { get; set; }
    public Guid? ImpersonationSessionId { get; set; }
    public DateTime? ImpersonationStartedAtUtc { get; set; }
    public string? ImpersonationStartReason { get; set; }
    public string? ImpersonationCorrelationId { get; set; }
    public string? ReasonCode { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}
