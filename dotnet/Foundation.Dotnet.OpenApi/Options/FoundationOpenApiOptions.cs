namespace Foundation.Dotnet.OpenApi.Options;

internal sealed class FoundationOpenApiOptions
{
    public const string SectionName = "Foundation:OpenApi";

    public bool Enabled { get; set; } = true;
    public bool EnableSwaggerUi { get; set; } = true;
    public bool AllowProductionSwagger { get; set; }
    public string DocumentName { get; set; } = "v1";
    public string Title { get; set; } = "API";
    public string Version { get; set; } = "v1";
}
