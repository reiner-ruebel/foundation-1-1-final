namespace Foundation.Dotnet.Hosting.Web;

internal sealed class FoundationWebApiOptions
{
    public const string SectionName = "Foundation:WebApi";

    public FoundationCorsOptions Cors { get; set; } = new();
    public FoundationSecurityPolicyOptions SecurityPolicy { get; set; } = new();
}
