namespace Foundation.Dotnet.Infrastructure.Artifacts;

public sealed class ArtifactContent
{
    public Guid Id { get; set; }
    public Guid ArtifactId { get; set; }
    public Artifact? Artifact { get; set; }
    public string? ContentText { get; set; }
    public byte[]? ContentBytes { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
