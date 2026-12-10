using System.Globalization;
using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Exceptions;
using Foundation.Dotnet.Application.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Foundation.Dotnet.Hosting.Identity;

public static class FoundationClientAuthEndpoints
{
    /// <summary>Explicit host opt-in; stock consumers have a default-deny client policy.</summary>
    public static IEndpointRouteBuilder MapFoundationClientAuthEndpoints(this IEndpointRouteBuilder app) =>
        app.MapFoundationClientAuthEndpoints(captureSignInAudit: false);

    public static IEndpointRouteBuilder MapFoundationClientAuthEndpoints(this IEndpointRouteBuilder app, bool captureSignInAudit)
    {
        var group = app.MapGroup("/api/foundation/auth/client")
            .WithTags("Foundation Client Auth")
            .WithMetadata(new FoundationAuditBodySuppressionMetadata());
        var login = group.MapPost("/login", async (LoginRequestDto request, HttpContext context,
                IFoundationClientAuthService service, CancellationToken ct) =>
            await RunAsync(context, () => service.LoginClientAsync(request, ct)))
            .WithName("FoundationClientAuthLogin").Produces<LoginResultDto>();
        var login2fa = group.MapPost("/login-2fa", async (CompleteTwoFactorLoginRequestDto request, HttpContext context,
                IFoundationClientAuthService service, CancellationToken ct) =>
            await RunAsync(context, () => service.CompleteClientTwoFactorLoginAsync(request, ct)))
            .WithName("FoundationClientAuthLogin2fa").Produces<LoginResultDto>();
        if (captureSignInAudit)
        {
            login.WithMetadata(new FoundationSignInAuditMetadata(
                [new("UserNameOrEmail", FoundationSignInAuditFieldKind.Text)], ["Password"]));
            login2fa.WithMetadata(new FoundationSignInAuditMetadata([], ["TwoFactorSessionId", "Code"]));
        }
        group.MapPost("/refresh", async (RefreshTokenRequestDto request, HttpContext context,
                IFoundationClientAuthService service, CancellationToken ct) =>
            await RunAsync(context, () => service.RefreshClientAsync(request, ct)))
            .WithName("FoundationClientAuthRefresh").Produces<TokenResultDto>();
        group.MapPost("/logout", async (RefreshTokenRequestDto request, HttpContext context,
                IFoundationClientAuthService service, CancellationToken ct) =>
        {
            Suppress(context);
            try { await service.LogoutClientAsync(request, ct); }
            catch (UnauthorizedAccessException) { return Results.Unauthorized(); }
            return Results.NoContent();
        }).WithName("FoundationClientAuthLogout");
        return app;
    }

    private static void Suppress(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (context.GetEndpoint()?.Metadata.GetMetadata<FoundationSignInAuditMetadata>() is null)
            context.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
        context.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
    }

    private static async Task<IResult> RunAsync<T>(HttpContext context, Func<Task<T>> operation)
    {
        Suppress(context);
        try { return Results.Ok(await operation()); }
        catch (UnauthorizedAccessException) { return Results.Unauthorized(); }
        catch (FoundationProblemException exception)
        {
            if (exception.StatusCode == 429 && exception.Extensions?.TryGetValue("retryAfterSeconds", out var retry) == true &&
                int.TryParse(Convert.ToString(retry, CultureInfo.InvariantCulture), out var seconds) && seconds > 0)
                context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            return Results.Problem(statusCode: exception.StatusCode, title: exception.Title,
                detail: exception.Message, type: exception.Type,
                extensions: exception.Extensions?.ToDictionary(item => item.Key, item => item.Value));
        }
    }
}
