namespace Foundation.Dotnet.Application.Artifacts;

public sealed class ArtifactMetadataItemDto
{
    public string Label { get; init; } = string.Empty;

    public string Value { get; init; } = string.Empty;
}

public sealed class ArtifactActionDto
{
    public string Id { get; init; } = string.Empty;

    public string Label { get; init; } = string.Empty;

    public string Kind { get; init; } = "view";

    public bool Disabled { get; init; } = true;

    public string? Reason { get; init; }
}

public sealed class ArtifactDescriptorDto
{
    public string Id { get; init; } = string.Empty;

    public string ArtifactType { get; init; } = "unknown";

    public string Title { get; init; } = string.Empty;

    public string? Description { get; init; }

    public string Status { get; init; } = "available";

    public DateTime CreatedAtUtc { get; init; }

    public string? Producer { get; init; }

    public string ContentRef { get; init; } = string.Empty;

    public string? MimeType { get; init; }

    public long? SizeBytes { get; init; }

    public IReadOnlyList<ArtifactActionDto> Actions { get; init; } = [];

    public IReadOnlyList<ArtifactMetadataItemDto> Metadata { get; init; } = [];
}

public sealed class ArtifactListQuery
{
    public string? Group { get; set; }

    public string? RunId { get; set; }

    public string? ArtifactType { get; set; }

    public string? Status { get; set; }

    public int? Take { get; set; }
}

public sealed class ArtifactListResponse
{
    public IReadOnlyList<ArtifactDescriptorDto> Items { get; init; } = [];

    public int TotalCount { get; init; }
}

public sealed class ArtifactDetailResponse
{
    public ArtifactDescriptorDto Descriptor { get; init; } = new();
}

public sealed class ArtifactPreviewDto
{
    public string Kind { get; init; } = "text";

    public string Text { get; init; } = string.Empty;

    public string Encoding { get; init; } = "utf-8";

    public string? MimeType { get; init; }

    public long OriginalSizeBytes { get; init; }

    public long ReturnedBytes { get; init; }

    public bool Truncated { get; init; }
}

public sealed class ArtifactPreviewResponse
{
    public ArtifactDescriptorDto Descriptor { get; init; } = new();

    public ArtifactPreviewDto Preview { get; init; } = new();
}

public sealed class ArtifactImagePreviewDto
{
    public string Kind { get; init; } = "image";

    public string MimeType { get; init; } = "image/png";

    public string DataUrl { get; init; } = string.Empty;

    public long OriginalSizeBytes { get; init; }

    public long ReturnedBytes { get; init; }

    public bool Truncated { get; init; }
}

public sealed class ArtifactImagePreviewResponse
{
    public ArtifactDescriptorDto Descriptor { get; init; } = new();

    public ArtifactImagePreviewDto Preview { get; init; } = new();
}
