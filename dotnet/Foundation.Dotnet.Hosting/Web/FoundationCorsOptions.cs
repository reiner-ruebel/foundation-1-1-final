namespace Foundation.Dotnet.Hosting.Web;

internal sealed class FoundationCorsOptions
{
    public string PolicyName { get; set; } = "DefaultCors";
    public bool AllowAnyOrigin { get; set; }
    public List<string> AllowedOrigins { get; set; } = [];
}
