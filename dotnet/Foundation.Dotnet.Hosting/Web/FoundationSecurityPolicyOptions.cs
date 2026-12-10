namespace Foundation.Dotnet.Hosting.Web;

internal enum FoundationSecurityPolicyMode
{
    Disabled,
    ReportOnly,
    Enforce
}

internal enum FoundationHeaderAuthority
{
    None,
    Application,
    StaticHost,
    Edge
}

internal enum FoundationSecurityPolicyCorsMode
{
    Disabled,
    SameOrigin,
    ExplicitOrigins
}

internal enum FoundationForwardedHeadersMode
{
    Disabled,
    XForwarded
}

internal sealed class FoundationSecurityPolicyOptions
{
    public FoundationSecurityPolicyMode Mode { get; set; } = FoundationSecurityPolicyMode.Disabled;
    public FoundationHeaderAuthority HeaderAuthority { get; set; } = FoundationHeaderAuthority.None;
    public FoundationContentSecurityPolicyOptions ContentSecurityPolicy { get; set; } = new();
    public FoundationResponseHeadersOptions ResponseHeaders { get; set; } = new();
    public FoundationSecurityPolicyCorsOptions Cors { get; set; } = new();
    public FoundationForwardedHeadersOptions ForwardedHeaders { get; set; } = new();
}

internal sealed class FoundationContentSecurityPolicyOptions
{
    public Dictionary<string, List<string>> Directives { get; set; } = [];
    public string? ReportEndpoint { get; set; }
    public string? ReportToGroup { get; set; }
}

internal sealed class FoundationResponseHeadersOptions
{
    public string? XContentTypeOptions { get; set; }
    public string? ReferrerPolicy { get; set; }
    public Dictionary<string, List<string>> PermissionsPolicy { get; set; } = [];
    public string? StrictTransportSecurity { get; set; }
}

internal sealed class FoundationSecurityPolicyCorsOptions
{
    public FoundationSecurityPolicyCorsMode Mode { get; set; } = FoundationSecurityPolicyCorsMode.Disabled;
    public List<string> AllowedOrigins { get; set; } = [];
    public bool? AllowCredentials { get; set; }
}

internal sealed class FoundationForwardedHeadersOptions
{
    public FoundationForwardedHeadersMode Mode { get; set; } = FoundationForwardedHeadersMode.Disabled;
    public List<string> KnownProxies { get; set; } = [];
    public List<string> KnownNetworks { get; set; } = [];
}
