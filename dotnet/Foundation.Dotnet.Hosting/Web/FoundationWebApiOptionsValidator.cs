using Microsoft.Extensions.Options;
using System.Net;

namespace Foundation.Dotnet.Hosting.Web;

internal sealed class FoundationWebApiOptionsValidator : IValidateOptions<FoundationWebApiOptions>
{
    public ValidateOptionsResult Validate(string? name, FoundationWebApiOptions options)
    {
        var errors = new List<string>();
        var policy = options.SecurityPolicy;

        ValidatePolicyMode(policy, errors);
        ValidateCors(policy.Cors, errors);
        ValidateForwardedHeaders(policy.ForwardedHeaders, errors);

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }

    private static void ValidatePolicyMode(FoundationSecurityPolicyOptions policy, List<string> errors)
    {
        if (!Enum.IsDefined(policy.Mode))
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:Mode must be Disabled, ReportOnly, or Enforce.");
            return;
        }

        if (!Enum.IsDefined(policy.HeaderAuthority))
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:HeaderAuthority must be None, Application, StaticHost, or Edge.");
            return;
        }

        if (policy.Mode == FoundationSecurityPolicyMode.Disabled)
        {
            if (policy.HeaderAuthority != FoundationHeaderAuthority.None)
            {
                errors.Add("Foundation:WebApi:SecurityPolicy:HeaderAuthority must be None when Mode is Disabled.");
            }

            return;
        }

        if (policy.HeaderAuthority == FoundationHeaderAuthority.None)
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:HeaderAuthority must be explicit when Mode is ReportOnly or Enforce.");
        }

        if (policy.Mode == FoundationSecurityPolicyMode.Enforce &&
            !policy.ContentSecurityPolicy.Directives.Any(pair =>
                !string.IsNullOrWhiteSpace(pair.Key) &&
                pair.Value.Any(value => !string.IsNullOrWhiteSpace(value))))
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:ContentSecurityPolicy:Directives must contain a non-blank directive when Mode is Enforce.");
        }

        if (policy.Mode == FoundationSecurityPolicyMode.ReportOnly &&
            string.IsNullOrWhiteSpace(policy.ContentSecurityPolicy.ReportEndpoint) &&
            string.IsNullOrWhiteSpace(policy.ContentSecurityPolicy.ReportToGroup))
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:ContentSecurityPolicy requires a non-blank ReportEndpoint or ReportToGroup when Mode is ReportOnly.");
        }
    }

    private static void ValidateCors(FoundationSecurityPolicyCorsOptions cors, List<string> errors)
    {
        if (!Enum.IsDefined(cors.Mode))
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:Cors:Mode must be Disabled, SameOrigin, or ExplicitOrigins.");
            return;
        }

        if (cors.Mode != FoundationSecurityPolicyCorsMode.ExplicitOrigins)
        {
            return;
        }

        if (cors.AllowedOrigins.Count == 0)
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:Cors:AllowedOrigins must contain at least one origin when Mode is ExplicitOrigins.");
        }
        else
        {
            var origins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var origin in cors.AllowedOrigins)
            {
                if (!TryParseHttpsOrigin(origin, out var normalizedOrigin))
                {
                    errors.Add("Foundation:WebApi:SecurityPolicy:Cors:AllowedOrigins must contain distinct absolute HTTPS origins without wildcard hosts.");
                    continue;
                }

                if (!origins.Add(normalizedOrigin))
                {
                    errors.Add("Foundation:WebApi:SecurityPolicy:Cors:AllowedOrigins must contain distinct absolute HTTPS origins without wildcard hosts.");
                }
            }
        }

        if (cors.AllowCredentials is null)
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:Cors:AllowCredentials must be explicitly true or false when Mode is ExplicitOrigins.");
        }
    }

    private static void ValidateForwardedHeaders(FoundationForwardedHeadersOptions forwardedHeaders, List<string> errors)
    {
        if (!Enum.IsDefined(forwardedHeaders.Mode))
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:ForwardedHeaders:Mode must be Disabled or XForwarded.");
            return;
        }

        if (forwardedHeaders.Mode != FoundationForwardedHeadersMode.XForwarded)
        {
            return;
        }

        var validProxies = forwardedHeaders.KnownProxies.Count(value => IPAddress.TryParse(value, out _));
        var validNetworks = forwardedHeaders.KnownNetworks.Count(IsValidCidr);
        if (validProxies + validNetworks == 0)
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:ForwardedHeaders requires at least one valid KnownProxies IP address or KnownNetworks CIDR network when Mode is XForwarded.");
        }

        if (validProxies != forwardedHeaders.KnownProxies.Count)
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:ForwardedHeaders:KnownProxies must contain valid IP addresses.");
        }

        if (validNetworks != forwardedHeaders.KnownNetworks.Count)
        {
            errors.Add("Foundation:WebApi:SecurityPolicy:ForwardedHeaders:KnownNetworks must contain valid CIDR networks.");
        }
    }

    private static bool TryParseHttpsOrigin(string value, out string normalizedOrigin)
    {
        normalizedOrigin = string.Empty;
        if (string.IsNullOrWhiteSpace(value) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            uri.Host.Contains('*') ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            (uri.AbsolutePath != "/" && uri.AbsolutePath.Length != 0))
        {
            return false;
        }

        normalizedOrigin = uri.GetLeftPart(UriPartial.Authority);
        return true;
    }

    private static bool IsValidCidr(string value)
    {
        var parts = value.Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var address) || !int.TryParse(parts[1], out var prefixLength))
        {
            return false;
        }

        var maximumPrefixLength = address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
        return prefixLength >= 0 && prefixLength <= maximumPrefixLength;
    }
}
