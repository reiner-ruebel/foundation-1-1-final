using Foundation.Dotnet.Application.ExternalApis;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Hosting.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Foundation.Dotnet.Hosting.ExternalApis;

public static class FoundationExternalApiWebApplicationExtensions
{
    public static IEndpointRouteBuilder MapFoundationExternalApiEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost(
                "/api/foundation/external-api/echo-target",
                async (HttpContext httpContext) =>
                {
                    using var reader = new StreamReader(httpContext.Request.Body);
                    var body = await reader.ReadToEndAsync();
                    var headers = httpContext.Request.Headers
                        .Where(header => !IsSensitiveHeader(header.Key))
                        .ToDictionary(
                            header => header.Key,
                            header => header.Value.ToArray(),
                            StringComparer.OrdinalIgnoreCase);

                    return Results.Ok(new
                    {
                        method = httpContext.Request.Method,
                        path = httpContext.Request.Path.Value,
                        queryString = httpContext.Request.QueryString.Value,
                        headers,
                        body
                    });
                })
            .AllowAnonymous()
            .WithTags("Foundation External APIs")
            .WithName("FoundationExternalApiEchoTarget")
            .WithSummary("Anonymous local echo target used to simulate a harmless external provider in development smoke tests.")
            .WithDescription("Internal/development smoke target. Do not expose this as a production external API integration.");

        var group = app
            .MapGroup("/api/foundation/external-api")
            .WithTags("Foundation External APIs")
            .WithDescription("Internal/development Foundation external API diagnostics.")
            .RequirePermission(FoundationPermissionNames.ExternalApisTest)
            .DisallowFoundationImpersonation();

        group.MapPost(
                "/echo",
                async (HttpContext httpContext) =>
                {
                    using var reader = new StreamReader(httpContext.Request.Body);
                    var body = await reader.ReadToEndAsync();
                    var headers = httpContext.Request.Headers
                        .Where(header => !IsSensitiveHeader(header.Key))
                        .ToDictionary(
                            header => header.Key,
                            header => header.Value.ToArray(),
                            StringComparer.OrdinalIgnoreCase);

                    return Results.Ok(new
                    {
                        method = httpContext.Request.Method,
                        path = httpContext.Request.Path.Value,
                        queryString = httpContext.Request.QueryString.Value,
                        headers,
                        body
                    });
                })
            .WithName("FoundationExternalApiEcho")
            .WithSummary("Echoes request metadata/body for internal external API client testing.");

        group.MapPost(
                "/test/{providerName}/{endpointName}",
                async (
                    string providerName,
                    string endpointName,
                    ExternalApiTestRequest? request,
                    IExternalApiClient client,
                    CancellationToken cancellationToken) =>
                {
                    var response = await client.SendRawAsync(
                        providerName,
                        endpointName,
                        request?.Body,
                        request?.Options,
                        cancellationToken);

                    return Results.Ok(new
                    {
                        response.ProviderName,
                        response.EndpointName,
                        response.TargetUrl,
                        response.StatusCode,
                        response.IsSuccessStatusCode,
                        durationMs = response.Duration.TotalMilliseconds,
                        response.RawBody
                    });
                })
            .WithName("FoundationExternalApiTest")
            .WithSummary("Calls a configured provider/endpoint for internal diagnostics. Does not accept arbitrary URLs.");

        return app;
    }

    private static bool IsSensitiveHeader(string header) =>
        header.Equals("Authorization", StringComparison.OrdinalIgnoreCase) ||
        header.Equals("Cookie", StringComparison.OrdinalIgnoreCase) ||
        header.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase) ||
        header.Equals("X-Api-Key", StringComparison.OrdinalIgnoreCase) ||
        header.Equals("Proxy-Authorization", StringComparison.OrdinalIgnoreCase);
}

public sealed class ExternalApiTestRequest
{
    public string? Body { get; set; }

    public ExternalApiRequestOptions? Options { get; set; }
}
