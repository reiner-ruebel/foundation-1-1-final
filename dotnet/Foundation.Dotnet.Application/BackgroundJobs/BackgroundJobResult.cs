namespace Foundation.Dotnet.Application.BackgroundJobs;

public sealed class BackgroundJobResult
{
    public Guid? ResultArtifactId { get; init; }

    public string? ResultArtifactType { get; init; }

    public string? ResultSummaryJson { get; init; }
}
