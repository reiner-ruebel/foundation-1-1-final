using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.CompanyMetadata;
using Foundation.Dotnet.Application.Exceptions;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Application.OpenApi;
using Foundation.Dotnet.Infrastructure.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Foundation.Dotnet.Hosting.Identity;

public static class FoundationIdentityWebApplicationExtensions
{
    public static async Task SeedFoundationIdentityAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        await using var scope = services.CreateAsyncScope();
        var seeder = scope.ServiceProvider.GetRequiredService<FoundationIdentitySeeder>();
        await seeder.SeedAsync(cancellationToken);
    }

    public static IEndpointRouteBuilder MapFoundationAuthEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/foundation/auth")
            .WithTags("Foundation Auth")
            .WithDescription("Foundation API authentication endpoints.");

        group.MapPost(
                "/login",
                async Task<IResult> (
                    LoginRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    // A successful forced-change response contains an opaque session id. Keep both
                    // sides of every login exchange out of HTTP audit storage, like the 2FA path.
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
                    try
                    {
                        return Results.Ok(await service.LoginAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToSignInProblem(exception);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Unauthorized();
                    }
                })
            .WithName("FoundationAuthLogin")
            .WithSummary("Starts username/password login. Returns a 2FA session when two-factor login is required.")
            .Produces<LoginResultDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(423)
            .Produces<FoundationAuthAbuseProblemDetails>(
                StatusCodes.Status429TooManyRequests,
                contentType: "application/problem+json")
            .WithMetadata(new FoundationOpenApiResponseHeaderAttribute(
                StatusCodes.Status429TooManyRequests,
                "Retry-After",
                "Whole seconds until an ordinary retry is allowed.",
                type: "integer",
                format: "int32",
                required: true));

        group.MapPost(
                "/login-2fa",
                async Task<IResult> (
                    CompleteTwoFactorLoginRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
                    try
                    {
                        return Results.Ok(await service.CompleteTwoFactorLoginAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToSignInProblem(exception);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Unauthorized();
                    }
                })
            .WithName("FoundationAuthLogin2fa")
            .WithSummary("Completes a two-factor login and either issues access/refresh tokens or returns a password-change-only session.")
            .Produces<LoginResultDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces<FoundationAuthAbuseProblemDetails>(
                StatusCodes.Status429TooManyRequests,
                contentType: "application/problem+json")
            .WithMetadata(new FoundationOpenApiResponseHeaderAttribute(
                StatusCodes.Status429TooManyRequests,
                "Retry-After",
                "Whole seconds until an ordinary retry is allowed.",
                type: "integer",
                format: "int32",
                required: true));

        group.MapPost(
                "/2fa/reset/request",
                async Task<IResult> (
                    RequestTwoFactorResetRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    try
                    {
                        return Results.Ok(await service.RequestTwoFactorResetAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .WithName("FoundationAuth2faResetRequest")
            .WithSummary("Requests a reset-authenticator delivery using a limited two-factor verification session without returning reset material.");

        group.MapPost(
                "/2fa/reset/setup",
                async Task<IResult> (
                    TwoFactorResetSetupRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
                    try
                    {
                        return Results.Ok(await service.GetTwoFactorResetSetupAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .WithName("FoundationAuth2faResetSetup")
            .WithSummary("Returns authenticator setup material for a valid reset-authenticator link without returning reset material.");

        group.MapPost(
                "/2fa/reset/confirm",
                async Task<IResult> (
                    ConfirmTwoFactorResetRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    try
                    {
                        return Results.Ok(await service.ConfirmTwoFactorResetAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Unauthorized();
                    }
                })
            .WithName("FoundationAuth2faResetConfirm")
            .WithSummary("Confirms a reset authenticator setup code and requires the user to sign in again.");

        group.MapPost(
                "/refresh",
                async Task<IResult> (
                    RefreshTokenRequestDto request,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    try
                    {
                        return Results.Ok(await service.RefreshAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Unauthorized();
                    }
                })
            .WithName("FoundationAuthRefresh")
            .WithSummary("Rotates a refresh token and returns a new access/refresh token pair.");

        group.MapPost(
                "/session/extend",
                async Task<IResult> (
                    HttpContext httpContext,
                    FoundationJwtTokenService tokenService,
                    ICurrentExecutionContext executionContext,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
                    var subject = httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ??
                                  httpContext.User.FindFirst("sub")?.Value;
                    var sessionIdClaim = httpContext.User.FindFirst(FoundationJwtTokenService.SessionIdClaimType)?.Value;
                    var sessionExpiryClaim = httpContext.User.FindFirst(FoundationJwtTokenService.SessionExpiresAtClaimType)?.Value;
                    if (!Guid.TryParse(subject, out var userId) ||
                        !Guid.TryParse(sessionIdClaim, out var sessionId) ||
                        !DateTime.TryParse(
                            sessionExpiryClaim,
                            System.Globalization.CultureInfo.InvariantCulture,
                            System.Globalization.DateTimeStyles.RoundtripKind,
                            out var sessionExpiresAtUtc))
                    {
                        return Results.Unauthorized();
                    }

                    try
                    {
                        return Results.Ok(await tokenService.ExtendSessionAsync(
                            userId,
                            sessionId,
                            sessionExpiresAtUtc,
                            executionContext.RemoteIpAddress,
                            executionContext.UserAgent,
                            cancellationToken));
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Unauthorized();
                    }
                })
            .RequireAuthorization()
            .WithName("FoundationAuthSessionExtend")
            .WithSummary("Extends the current authenticated inactivity session and returns replacement access metadata without a refresh token.")
            .Produces<SessionExtensionResultDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPost(
                "/logout",
                async Task<NoContent> (
                    RefreshTokenRequestDto request,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    await service.LogoutAsync(request, cancellationToken);
                    return TypedResults.NoContent();
                })
            .WithName("FoundationAuthLogout")
            .WithSummary("Revokes a refresh token.");

        group.MapPost(
                "/forgot-password",
                async Task<IResult> (
                    ForgotPasswordRequestDto request,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    try
                    {
                        return Results.Ok(await service.RequestPasswordResetAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .WithName("FoundationAuthForgotPassword")
            .WithSummary("Requests a password reset using generic non-enumerating response behavior. Reset links are delivered only through configured delivery sinks and are not returned by the API.")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost(
                "/reset-password",
                async Task<IResult> (
                    ResetPasswordRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    try
                    {
                        await service.ResetPasswordAsync(request, cancellationToken);
                        return Results.NoContent();
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .WithName("FoundationAuthResetPassword")
            .WithSummary("Consumes a delivered password-reset token and sets a new password without returning the token or reset URL.")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost(
                "/reset-password/policy",
                async Task<IResult> (
                    PublicPasswordPolicyRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    try
                    {
                        return Results.Ok(await service.GetResetPasswordPolicyAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .WithName("FoundationAuthResetPasswordPolicy")
            .WithSummary("Returns the applicable local password policy only for a valid reset proof.")
            .Produces<PasswordPolicyDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost(
                "/activate-account",
                async Task<IResult> (
                    ActivateAccountRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    try
                    {
                        return Results.Ok(await service.ActivateAccountAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .WithName("FoundationAuthActivateAccount")
            .WithSummary("Consumes a delivered account-activation value and sets the first password without returning activation material or signing in.")
            .Produces<ActivateAccountResultDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost(
                "/confirm-email-change",
                async Task<IResult> (
                    ConfirmEmailChangeRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    try
                    {
                        return Results.Ok(await service.ConfirmEmailChangeAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .WithName("FoundationAuthConfirmEmailChange")
            .WithSummary("Confirms a replacement email address without signing in or returning proof material.")
            .Produces<ConfirmEmailChangeResultDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost(
                "/activate-account/policy",
                async Task<IResult> (
                    PublicPasswordPolicyRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    try
                    {
                        return Results.Ok(await service.GetActivationPasswordPolicyAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .WithName("FoundationAuthActivationPasswordPolicy")
            .WithSummary("Returns the applicable local password policy only for a valid activation proof.")
            .Produces<PasswordPolicyDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPost(
                "/change-password",
                async Task<IResult> (
                    ChangePasswordRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    try
                    {
                        return Results.Ok(await service.ChangePasswordAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Unauthorized();
                    }
                })
            .RequireAuthorization()
            .DisallowFoundationImpersonation()
            .WithName("FoundationAuthChangePassword")
            .WithSummary("Changes the current authenticated user's password after verifying the current password and revokes active refresh tokens.")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet(
                "/password-policy",
                async Task<Ok<PasswordPolicyDto>> (
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.GetCurrentPasswordPolicyAsync(cancellationToken)))
            .RequireAuthorization()
            .DisallowFoundationImpersonation()
            .WithName("FoundationAuthPasswordPolicy")
            .WithSummary("Returns the authenticated user's effective local password policy.");

        group.MapPost(
                "/forced-password-change",
                async Task<IResult> (
                    ForcedPasswordChangeRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
                    try
                    {
                        return Results.Ok(await service.CompleteForcedPasswordChangeAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Unauthorized();
                    }
                })
            .WithName("FoundationAuthForcedPasswordChange")
            .WithSummary("Consumes a short-lived password-change-only session and changes the password without issuing normal access.")
            .Produces<ForcedPasswordChangeResultDto>()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapGet(
                "/me",
                async Task<Ok<CurrentUserDto>> (
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.GetMeAsync(cancellationToken)))
            .RequireAuthorization()
            .WithName("FoundationAuthMe")
            .WithSummary("Returns the current authenticated Foundation identity context.");

        group.MapGet(
                "/2fa/policy",
                async Task<Ok<TwoFactorPolicyDto>> (
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.GetTwoFactorPolicyAsync(cancellationToken)))
            .RequireAuthorization()
            .DisallowFoundationImpersonation()
            .WithName("FoundationAuth2faPolicy")
            .WithSummary("Returns the effective authenticator 2FA policy for the current Portal session.");

        group.MapGet(
                "/2fa/status",
                async Task<Ok<CurrentUserTwoFactorStatusDto>> (
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.GetCurrentUserTwoFactorStatusAsync(cancellationToken)))
            .RequireAuthorization()
            .DisallowFoundationImpersonation()
            .WithName("FoundationAuth2faStatus")
            .WithSummary("Returns the current authenticated user's authenticator 2FA enrollment status.");

        group.MapGet(
                "/2fa/setup",
                async Task<IResult> (
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
                    try
                    {
                        return Results.Ok(await service.GetTwoFactorSetupAsync(cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .RequireAuthorization()
            .DisallowFoundationImpersonation()
            .WithName("FoundationAuth2faSetup")
            .WithSummary("Returns authenticator setup material only when the current user is in an allowed not-enrolled setup state.")
            .Produces<TwoFactorSetupDto>()
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost(
                "/2fa/confirm",
                async Task<IResult> (
                    ConfirmTwoFactorSetupRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    try
                    {
                        return await service.ConfirmTwoFactorSetupAsync(request, cancellationToken)
                            ? Results.NoContent()
                            : Results.Unauthorized();
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .RequireAuthorization()
            .DisallowFoundationImpersonation()
            .WithName("FoundationAuth2faConfirm")
            .WithSummary("Confirms the first authenticator code and enables 2FA for the current user.");

        group.MapPost(
                "/2fa/enrollment-setup",
                async Task<IResult> (
                    TwoFactorEnrollmentSetupRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
                    try
                    {
                        return Results.Ok(await service.GetTwoFactorEnrollmentSetupAsync(
                            request.TwoFactorEnrollmentSessionId,
                            cancellationToken));
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Unauthorized();
                    }
                })
            .WithName("FoundationAuth2faEnrollmentSetup")
            .WithSummary("Returns authenticator setup material for a limited first-login 2FA enrollment session using a suppressed request body.")
            .Produces<TwoFactorSetupDto>()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapGet(
                "/2fa/enrollment-setup/{sessionId}",
                async Task<IResult> (
                    string sessionId,
                    HttpContext httpContext,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
                    await Task.CompletedTask;
                    return Results.Problem(
                        detail: "Use the POST two-factor enrollment setup endpoint.",
                        statusCode: StatusCodes.Status410Gone,
                        title: "Two-factor enrollment setup route retired",
                        type: "https://foundation.dotnet/problems/two-factor-enrollment-setup-route-retired");
                })
            .WithName("FoundationAuth2faEnrollmentSetupLegacyGet")
            .WithSummary("Retired legacy first-login 2FA enrollment setup route.")
            .ProducesProblem(StatusCodes.Status410Gone)
            .ExcludeFromDescription();

        group.MapPost(
                "/2fa/enrollment-confirm",
                async Task<IResult> (
                    ConfirmTwoFactorEnrollmentRequestDto request,
                    HttpContext httpContext,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                {
                    httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
                    try
                    {
                        return Results.Ok(await service.ConfirmTwoFactorEnrollmentAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Unauthorized();
                    }
                })
            .WithName("FoundationAuth2faEnrollmentConfirm")
            .WithSummary("Confirms the first authenticator code for a limited 2FA enrollment session and issues tokens.");

        return app;
    }

    public static IEndpointRouteBuilder MapFoundationImpersonationEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/foundation/auth/impersonation")
            .WithTags("Foundation Impersonation")
            .WithDescription("Host-authorized one-time impersonation transition and return endpoints.")
            .WithMetadata(new FoundationAuditBodySuppressionMetadata())
            .RequireAuthorization();

        group.MapGet(
                "/context",
                (HttpContext httpContext) =>
                {
                    SuppressImpersonationAuditBodies(httpContext);
                    return Results.Json(
                        httpContext.RequestServices.GetRequiredService<ICurrentImpersonationContext>().Current);
                })
            .WithName("FoundationImpersonationContext")
            .WithSummary("Returns the bounded signed impersonation context for the current authenticated session, or null.")
            .Produces<FoundationImpersonationContextDto?>();

        group.MapPost(
                "/start-transition",
                async Task<IResult> (
                    FoundationCreateImpersonationTransitionRequest request,
                    HttpContext httpContext,
                    IFoundationImpersonationService service,
                    CancellationToken cancellationToken) =>
                {
                    SuppressImpersonationAuditBodies(httpContext);
                    try
                    {
                        return Results.Ok(await service.CreateStartTransitionAsync(request, cancellationToken));
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Forbid();
                    }
                })
            .WithName("FoundationImpersonationStartTransition")
            .DisallowFoundationImpersonation()
            .WithSummary("Verifies a target-bound step-up and issues a one-time 60-second start transition.")
            .Produces<FoundationImpersonationTransitionResult>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost(
                "/start-redeem",
                async Task<IResult> (
                    FoundationRedeemImpersonationTransitionRequest request,
                    HttpContext httpContext,
                    IFoundationImpersonationService service,
                    CancellationToken cancellationToken) =>
                {
                    SuppressImpersonationAuditBodies(httpContext);
                    try
                    {
                        return Results.Ok(await service.RedeemStartTransitionAsync(request, cancellationToken));
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Forbid();
                    }
                })
            .WithName("FoundationImpersonationStartRedeem")
            .DisallowFoundationImpersonation()
            .WithSummary("Consumes a bound start transition once and returns an effective-subject session.")
            .Produces<FoundationImpersonationTokenResult>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost(
                "/return-transition",
                async Task<IResult> (
                    HttpContext httpContext,
                    IFoundationImpersonationService service,
                    CancellationToken cancellationToken) =>
                {
                    SuppressImpersonationAuditBodies(httpContext);
                    try
                    {
                        return Results.Ok(await service.CreateReturnTransitionAsync(cancellationToken));
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Forbid();
                    }
                })
            .WithName("FoundationImpersonationReturnTransition")
            .WithSummary("Issues a one-time 60-second return transition for the current impersonated session.")
            .Produces<FoundationImpersonationTransitionResult>()
            .Produces(StatusCodes.Status403Forbidden);

        group.MapPost(
                "/return-redeem",
                async Task<IResult> (
                    FoundationRedeemImpersonationTransitionRequest request,
                    HttpContext httpContext,
                    IFoundationImpersonationService service,
                    CancellationToken cancellationToken) =>
                {
                    SuppressImpersonationAuditBodies(httpContext);
                    try
                    {
                        return Results.Ok(await service.RedeemReturnTransitionAsync(request, cancellationToken));
                    }
                    catch (UnauthorizedAccessException)
                    {
                        return Results.Forbid();
                    }
                })
            .WithName("FoundationImpersonationReturnRedeem")
            .WithSummary("Consumes a bound return transition once, revokes impersonation, and issues a new actor session.")
            .Produces<FoundationImpersonationTokenResult>()
            .Produces(StatusCodes.Status403Forbidden);

        return app;
    }

    public static IEndpointRouteBuilder MapFoundationAdminEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/foundation/admin")
            .WithTags("Foundation Admin")
            .WithDescription("Foundation internal identity/admin endpoints.")
            .RequireAuthorization()
            .DisallowFoundationImpersonation();

        group.MapGet(
                "/users",
                async Task<Ok<PagedResult<FoundationUserDto>>> (
                    [AsParameters] UserListQuery filter,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.ListUsersAsync(filter.ToApplicationFilter(), cancellationToken)))
            .WithName("FoundationAdminUsersList")
            .RequirePermission(FoundationPermissionNames.UsersView)
            .WithSummary("Lists Foundation users.");

        group.MapGet(
                "/users/{id:guid}",
                async Task<Results<Ok<FoundationUserDto>, NotFound>> (
                    Guid id,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.GetUserAsync(id, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .WithName("FoundationAdminUsersGet")
            .RequirePermission(FoundationPermissionNames.UsersView)
            .WithSummary("Gets a Foundation user.");

        group.MapPost(
                "/users",
                async Task<Created<FoundationUserDto>> (
                    CreateFoundationUserRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.CreateUserAsync(request, cancellationToken);
                    return TypedResults.Created($"/api/foundation/admin/users/{result.Id}", result);
                })
            .RequirePermission(FoundationPermissionNames.UsersCreate)
            .WithName("FoundationAdminUsersCreate")
            .WithSummary("Creates a Foundation user.");

        group.MapPost(
                "/users/password-policy-preview",
                async Task<Ok<PasswordPolicyDto>> (
                    PasswordPolicyPreviewRequestDto request,
                    IFoundationAuthService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.GetPasswordPolicyPreviewAsync(request, cancellationToken)))
            .RequirePermission(FoundationPermissionNames.UsersCreate)
            .WithName("FoundationAdminUsersPasswordPolicyPreview")
            .WithSummary("Resolves the local password policy for proposed user roles without creating a user.");

        group.MapPost(
                "/users/invite",
                async Task<Created<InviteFoundationUserResultDto>> (
                    InviteFoundationUserRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.InviteUserAsync(request, cancellationToken);
                    return TypedResults.Created($"/api/foundation/admin/users/{result.User.Id}", result);
                })
            .RequirePermission(FoundationPermissionNames.UsersInvite)
            .WithName("FoundationAdminUsersInvite")
            .WithSummary("Creates a pending invited Foundation user and delivers activation material without returning the activation value or URL.");

        group.MapPut(
                "/users/{id:guid}",
                async Task<Results<Ok<FoundationUserDto>, NotFound>> (
                    Guid id,
                    HttpRequest httpRequest,
                    IFoundationIdentityAdminService service,
                    IOptions<JsonOptions> jsonOptions,
                    CancellationToken cancellationToken) =>
                {
                    var request = await ReadUpdateUserRequestAsync(
                        httpRequest,
                        jsonOptions.Value.SerializerOptions,
                        cancellationToken);
                    var result = await service.UpdateUserAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersUpdate)
            .Accepts<UpdateFoundationUserRequest>("application/json")
            .WithName("FoundationAdminUsersUpdate")
            .WithSummary("Updates a Foundation user.");

        group.MapPost("/users/{id:guid}/soft-delete", SoftDeleteUser)
            .RequirePermission(FoundationPermissionNames.UsersDisable)
            .WithName("FoundationAdminUsersSoftDelete")
            .WithSummary("Soft-deletes a Foundation user.");

        group.MapPost("/users/{id:guid}/restore", RestoreUser)
            .RequirePermission(FoundationPermissionNames.UsersRestore)
            .WithName("FoundationAdminUsersRestore")
            .WithSummary("Restores a soft-deleted Foundation user.");

        group.MapPost(
                "/users/{id:guid}/unlock",
                async Task<Results<Ok<FoundationUserDto>, NotFound>> (
                    Guid id,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.UnlockUserAsync(id, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersUnlock)
            .WithName("FoundationAdminUsersUnlock")
            .WithSummary("Unlocks a Foundation user and resets failed-access count without changing unrelated account state.");

        group.MapPost(
                "/users/{id:guid}/first-activation",
                async Task<Results<Ok<ResendActivationResultDto>, NotFound>> (
                    Guid id,
                    ResendActivationRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.SendFirstActivationAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersInvite)
            .RequirePermission(FoundationPermissionNames.UsersUpdate)
            .WithName("FoundationAdminUsersFirstActivation")
            .WithSummary("Starts first activation for an eligible existing imported account without returning activation material.");

        group.MapPost(
                "/users/{id:guid}/resend-activation",
                async Task<Results<Ok<ResendActivationResultDto>, NotFound>> (
                    Guid id,
                    ResendActivationRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ResendActivationAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersInvite)
            .WithName("FoundationAdminUsersResendActivation")
            .WithSummary("Resends activation material for a pending invited Foundation user without returning the activation value or URL.");

        group.MapPost(
                "/users/{id:guid}/resend-email-confirmation",
                async Task<Results<Ok<ResendEmailChangeConfirmationResultDto>, NotFound>> (
                    Guid id,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ResendEmailChangeConfirmationAsync(id, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersUpdate)
            .WithName("FoundationAdminUsersResendEmailConfirmation")
            .WithSummary("Resends confirmation to an existing user's pending replacement email without returning the proof.");

        group.MapPost(
                "/users/{id:guid}/cancel-invitation",
                async Task<Results<Ok<CancelInvitationResultDto>, NotFound>> (
                    Guid id,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.CancelInvitationAsync(id, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequireAnyPermission(
                FoundationPermissionNames.UsersInvite,
                FoundationPermissionNames.UsersDisable)
            .WithName("FoundationAdminUsersCancelInvitation")
            .WithSummary("Cancels activation for a pending invited Foundation user.");

        group.MapPost(
                "/users/{id:guid}/roles",
                async Task<Results<Ok<FoundationUserDto>, NotFound>> (
                    Guid id,
                    SetUserRolesRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.SetUserRolesAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersAssignRoles)
            .WithName("FoundationAdminUsersRoles")
            .WithSummary("Replaces a user's roles.");

        group.MapPost(
                "/users/{id:guid}/companies",
                async Task<Results<Ok<FoundationUserDto>, NotFound>> (
                    Guid id,
                    SetUserCompaniesRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.SetUserCompaniesAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersAssignCompanies)
            .WithName("FoundationAdminUsersCompanies")
            .WithSummary("Replaces a user's company assignments.");

        group.MapGet(
                "/users/{id:guid}/permissions",
                async Task<Results<Ok<FoundationUserPermissionDetailDto>, NotFound>> (
                    Guid id,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.GetUserPermissionDetailsAsync(id, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersView)
            .WithName("FoundationAdminUsersPermissionDetails")
            .WithSummary("Gets one user's effective permission detail and direct override editability.");

        group.MapPost(
                "/users/{id:guid}/permissions",
                async Task<Results<Ok<FoundationUserDto>, NotFound>> (
                    Guid id,
                    SetUserPermissionsRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.SetUserPermissionsAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersAssignPermissions)
            .WithName("FoundationAdminUsersPermissions")
            .WithSummary("Replaces a user's permission overrides.");

        group.MapPost(
                "/users/{id:guid}/permissions/reset",
                async Task<Results<Ok<ResetUserPermissionsResultDto>, NotFound>> (
                    Guid id,
                    ResetUserPermissionsRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ResetUserPermissionsAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersAssignPermissions)
            .WithName("FoundationAdminUsersPermissionsReset")
            .WithSummary("Removes a user's direct permission overrides without changing roles or account state.");

        group.MapPost(
                "/users/{id:guid}/2fa/reset",
                async Task<Results<NoContent, NotFound>> (
                    Guid id,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                    await service.ResetUserTwoFactorAsync(id, cancellationToken)
                        ? TypedResults.NoContent()
                        : TypedResults.NotFound())
            .RequirePermission(FoundationPermissionNames.UsersResetTwoFactor)
            .WithName("FoundationAdminUsers2faReset")
            .WithSummary("Resets authenticator 2FA for a Foundation user.");

        group.MapPost(
                "/users/{id:guid}/2fa/require",
                async Task<Results<Ok<FoundationUserDto>, NotFound>> (
                    Guid id,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.RequireUserTwoFactorAsync(id, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.UsersRequireTwoFactor)
            .WithName("FoundationAdminUsers2faRequire")
            .WithSummary("Marks one eligible Foundation user as required to enroll authenticator 2FA.");

        group.MapPost(
                "/users/2fa/require-all",
                async Task<Ok<RequireTwoFactorForUsersResultDto>> (
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.RequireTwoFactorForAllUsersAsync(cancellationToken)))
            .RequirePermission(FoundationPermissionNames.UsersRequireTwoFactorAll)
            .WithName("FoundationAdminUsers2faRequireAll")
            .WithSummary("Marks all active non-deleted Foundation users as required to enroll authenticator 2FA and returns aggregate counts only.");

        group.MapGet(
                "/roles",
                async Task<Ok<PagedResult<FoundationRoleDto>>> (
                    [AsParameters] RoleListFilter filter,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.ListRolesAsync(filter, cancellationToken)))
            .WithName("FoundationAdminRolesList")
            .RequirePermission(FoundationPermissionNames.RolesView)
            .WithSummary("Lists Foundation roles.");

        group.MapGet(
                "/roles/{id:guid}",
                async Task<Results<Ok<FoundationRoleDto>, NotFound>> (
                    Guid id,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.GetRoleAsync(id, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .WithName("FoundationAdminRolesGet")
            .RequirePermission(FoundationPermissionNames.RolesView)
            .WithSummary("Gets a Foundation role.");

        group.MapPost(
                "/roles",
                async Task<Created<FoundationRoleDto>> (
                    CreateFoundationRoleRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.CreateRoleAsync(request, cancellationToken);
                    return TypedResults.Created($"/api/foundation/admin/roles/{result.Id}", result);
                })
            .RequirePermission(FoundationPermissionNames.RolesManage)
            .WithName("FoundationAdminRolesCreate")
            .WithSummary("Creates a Foundation role.");

        group.MapPut(
                "/roles/{id:guid}",
                async Task<Results<Ok<FoundationRoleDto>, NotFound>> (
                    Guid id,
                    UpdateFoundationRoleRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.UpdateRoleAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.RolesManage)
            .WithName("FoundationAdminRolesUpdate")
            .WithSummary("Updates a Foundation role.");

        group.MapPost("/roles/{id:guid}/soft-delete", SoftDeleteRole)
            .RequirePermission(FoundationPermissionNames.RolesManage)
            .WithName("FoundationAdminRolesSoftDelete")
            .WithSummary("Soft-deletes a Foundation role.");

        group.MapPost("/roles/{id:guid}/restore", RestoreRole)
            .RequirePermission(FoundationPermissionNames.RolesManage)
            .WithName("FoundationAdminRolesRestore")
            .WithSummary("Restores a soft-deleted Foundation role.");

        group.MapPost(
                "/roles/{id:guid}/permissions",
                async Task<Results<Ok<FoundationRoleDto>, NotFound>> (
                    Guid id,
                    SetRolePermissionsRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.SetRolePermissionsAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.RolesManage)
            .WithName("FoundationAdminRolesPermissions")
            .WithSummary("Replaces a role's permissions.");

        group.MapGet(
                "/companies",
                async Task<Ok<PagedResult<FoundationCompanyDto>>> (
                    [AsParameters] CompanyListFilter filter,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.ListCompaniesAsync(filter, cancellationToken)))
            .WithName("FoundationAdminCompaniesList")
            .RequirePermission(FoundationPermissionNames.CompaniesView)
            .WithSummary("Lists Foundation companies.");

        group.MapGet(
                "/companies/tree",
                async Task<Ok<IReadOnlyList<FoundationCompanyTreeNodeDto>>> (
                    [AsParameters] CompanyTreeFilter filter,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.ListCompanyTreeAsync(filter, cancellationToken)))
            .WithName("FoundationAdminCompaniesTree")
            .RequirePermission(FoundationPermissionNames.CompaniesView)
            .WithSummary("Lists Foundation companies as a hierarchy.");

        group.MapGet(
                "/companies/{id:guid}",
                async Task<Results<Ok<FoundationCompanyDto>, NotFound>> (
                    Guid id,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.GetCompanyAsync(id, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .WithName("FoundationAdminCompaniesGet")
            .RequirePermission(FoundationPermissionNames.CompaniesView)
            .WithSummary("Gets a Foundation company.");

        group.MapGet(
                "/companies/{id:guid}/branch-lifecycle-preview",
                async Task<Results<Ok<FoundationCompanyBranchLifecyclePreviewDto>, NotFound>> (
                    Guid id,
                    [AsParameters] FoundationCompanyBranchLifecyclePreviewFilter filter,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.PreviewCompanyBranchLifecycleAsync(
                        id,
                        filter.Operation,
                        cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .WithName("FoundationAdminCompaniesBranchLifecyclePreview")
            .RequirePermission(FoundationPermissionNames.CompaniesView)
            .WithSummary("Previews a Company or Group branch archive or restore operation.")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet(
                "/company-metadata/definitions",
                async Task<Ok<IReadOnlyList<FoundationCompanyMetadataDefinitionDto>>> (
                    string appId,
                    IFoundationCompanyMetadataService service,
                    CancellationToken cancellationToken) =>
                {
                    var definitions = await service.GetDefinitionsAsync(appId, cancellationToken);
                    IReadOnlyList<FoundationCompanyMetadataDefinitionDto> result = definitions
                        .Select(MapCompanyMetadataDefinition)
                        .ToList();
                    return TypedResults.Ok(result);
                })
            .WithName("FoundationAdminCompanyMetadataDefinitions")
            .RequirePermission(FoundationPermissionNames.CompaniesView)
            .WithSummary("Lists registered Foundation company metadata definitions for one app.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet(
                "/companies/{companyId:guid}/metadata",
                async Task<Results<Ok<IReadOnlyList<FoundationResolvedCompanyMetadataDto>>, NotFound>> (
                    Guid companyId,
                    string appId,
                    IFoundationCompanyMetadataService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ResolveCompanyMetadataAsync(companyId, appId, cancellationToken);
                    IReadOnlyList<FoundationResolvedCompanyMetadataDto>? mapped = result?
                        .Select(MapResolvedCompanyMetadata)
                        .ToList();
                    return result is null
                        ? TypedResults.NotFound()
                        : TypedResults.Ok(mapped!);
                })
            .WithName("FoundationAdminCompanyMetadataList")
            .RequirePermission(FoundationPermissionNames.CompaniesView)
            .WithSummary("Lists resolved Foundation company metadata values for one company and app.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet(
                "/company-metadata/value",
                async Task<Results<Ok<FoundationResolvedCompanyMetadataDto>, NotFound>> (
                    Guid companyId,
                    string appId,
                    string key,
                    IFoundationCompanyMetadataService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ResolveCompanyMetadataValueAsync(
                        companyId,
                        appId,
                        key,
                        cancellationToken);
                    return result is null
                        ? TypedResults.NotFound()
                        : TypedResults.Ok(MapResolvedCompanyMetadata(result));
                })
            .WithName("FoundationAdminCompanyMetadataValueGet")
            .RequirePermission(FoundationPermissionNames.CompaniesView)
            .WithSummary("Gets one resolved Foundation company metadata value.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPut(
                "/company-metadata/value",
                async Task<Results<Ok<FoundationResolvedCompanyMetadataDto>, NotFound>> (
                    FoundationCompanyMetadataValueUpdateRequest request,
                    IFoundationCompanyMetadataService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.SetCompanyMetadataValueAsync(request, cancellationToken);
                    return result is null
                        ? TypedResults.NotFound()
                        : TypedResults.Ok(MapResolvedCompanyMetadata(result));
                })
            .WithName("FoundationAdminCompanyMetadataValuePut")
            .RequirePermission(FoundationPermissionNames.CompaniesManage)
            .WithSummary("Creates or updates one Foundation company metadata value.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapDelete(
                "/company-metadata/value",
                async Task<Results<Ok<FoundationResolvedCompanyMetadataDto>, NotFound>> (
                    Guid companyId,
                    string appId,
                    string key,
                    string? concurrencyStamp,
                    IFoundationCompanyMetadataService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ClearCompanyMetadataValueAsync(
                        companyId,
                        appId,
                        key,
                        concurrencyStamp,
                        cancellationToken);
                    return result is null
                        ? TypedResults.NotFound()
                        : TypedResults.Ok(MapResolvedCompanyMetadata(result));
                })
            .WithName("FoundationAdminCompanyMetadataValueDelete")
            .RequirePermission(FoundationPermissionNames.CompaniesManage)
            .WithSummary("Clears one explicit Foundation company metadata value.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost(
                "/companies",
                async Task<Created<FoundationCompanyDto>> (
                    CreateFoundationCompanyRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.CreateCompanyAsync(request, cancellationToken);
                    return TypedResults.Created($"/api/foundation/admin/companies/{result.Id}", result);
                })
            .RequirePermission(FoundationPermissionNames.CompaniesManage)
            .WithName("FoundationAdminCompaniesCreate")
            .WithSummary("Creates a Foundation company.");

        group.MapPut(
                "/companies/{id:guid}",
                async Task<Results<Ok<FoundationCompanyDto>, NotFound>> (
                    Guid id,
                    UpdateFoundationCompanyRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.UpdateCompanyAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.CompaniesManage)
            .WithName("FoundationAdminCompaniesUpdate")
            .WithSummary("Updates a Foundation company.");

        group.MapPost(
                "/companies/{id:guid}/parent",
                async Task<Results<Ok<FoundationCompanyDto>, NotFound>> (
                    Guid id,
                    SetFoundationCompanyParentRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.SetCompanyParentAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.CompaniesManage)
            .WithName("FoundationAdminCompaniesParent")
            .WithSummary("Moves a Foundation company to a parent company or root.");

        group.MapPost(
                "/companies/{id:guid}/kind",
                async Task<Results<Ok<FoundationCompanyDto>, NotFound>> (
                    Guid id,
                    SetFoundationCompanyKindRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.SetCompanyKindAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.CompaniesManage)
            .WithName("FoundationAdminCompaniesKind")
            .WithSummary("Classifies a Foundation company hierarchy node as a Company or Group.");

        group.MapPost(
                "/companies/{id:guid}/branch-archive",
                async Task<Results<Ok<FoundationCompanyBranchLifecycleResultDto>, NotFound>> (
                    Guid id,
                    FoundationCompanyBranchLifecycleRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.ArchiveCompanyBranchAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.CompaniesManage)
            .WithName("FoundationAdminCompaniesBranchArchive")
            .WithSummary("Atomically archives a Company or Group branch after preview validation.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost(
                "/companies/{id:guid}/branch-restore",
                async Task<Results<Ok<FoundationCompanyBranchLifecycleResultDto>, NotFound>> (
                    Guid id,
                    FoundationCompanyBranchLifecycleRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    var result = await service.RestoreCompanyBranchAsync(id, request, cancellationToken);
                    return result is null ? TypedResults.NotFound() : TypedResults.Ok(result);
                })
            .RequirePermission(FoundationPermissionNames.CompaniesManage)
            .WithName("FoundationAdminCompaniesBranchRestore")
            .WithSummary("Atomically restores a soft-deleted Company or Group branch after preview validation.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/companies/{id:guid}/soft-delete", SoftDeleteCompany)
            .RequirePermission(FoundationPermissionNames.CompaniesManage)
            .WithName("FoundationAdminCompaniesSoftDelete")
            .WithSummary("Soft-deletes a Foundation company.");

        group.MapPost("/companies/{id:guid}/restore", RestoreCompany)
            .RequirePermission(FoundationPermissionNames.CompaniesManage)
            .WithName("FoundationAdminCompaniesRestore")
            .WithSummary("Restores a soft-deleted Foundation company.");

        group.MapPost(
                "/permissions/effective-query",
                async Task<IResult> (
                    FoundationEffectivePermissionQueryRequest request,
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                {
                    try
                    {
                        return Results.Ok(await service.QueryEffectivePermissionsAsync(request, cancellationToken));
                    }
                    catch (FoundationProblemException exception)
                    {
                        return ToProblem(exception);
                    }
                })
            .WithName("FoundationAdminPermissionsEffectiveQuery")
            .RequirePermission(FoundationPermissionNames.PermissionsView)
            .WithSummary("Queries users and roles that effectively hold one or more Foundation permissions.")
            .Produces<FoundationEffectivePermissionQueryResultDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet(
                "/permissions",
                async Task<Ok<IReadOnlyList<FoundationPermissionDto>>> (
                    IFoundationIdentityAdminService service,
                    CancellationToken cancellationToken) =>
                    TypedResults.Ok(await service.ListPermissionsAsync(cancellationToken)))
            .WithName("FoundationAdminPermissionsList")
            .RequireAnyPermission(
                FoundationPermissionNames.PermissionsView,
                FoundationPermissionNames.RolesManage,
                FoundationPermissionNames.IdentityView,
                FoundationPermissionNames.IdentityManage)
            .WithSummary("Lists Foundation permissions.");

        return app;
    }

    private static async Task<UpdateFoundationUserRequest> ReadUpdateUserRequestAsync(
        HttpRequest httpRequest,
        JsonSerializerOptions jsonOptions,
        CancellationToken cancellationToken)
    {
        using var document = await JsonDocument.ParseAsync(httpRequest.Body, cancellationToken: cancellationToken);

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new FoundationProblemException(
                StatusCodes.Status400BadRequest,
                "Validation failed",
                "The update-user request body must be a JSON object.",
                "https://foundation.dotnet/problems/validation-error");
        }

        if (HasJsonProperty(document.RootElement, "defaultCompanyId"))
        {
            throw new FoundationProblemException(
                StatusCodes.Status400BadRequest,
                "Validation failed",
                "Company assignment and default company changes must use the company assignment endpoint.",
                "https://foundation.dotnet/problems/validation-error");
        }

        return document.RootElement.Deserialize<UpdateFoundationUserRequest>(jsonOptions) ?? new UpdateFoundationUserRequest();
    }

    private static bool HasJsonProperty(JsonElement element, string propertyName)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<Results<NoContent, NotFound>> SoftDeleteUser(
        Guid id,
        IFoundationIdentityAdminService service,
        CancellationToken cancellationToken) =>
        await service.SoftDeleteUserAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> RestoreUser(
        Guid id,
        IFoundationIdentityAdminService service,
        CancellationToken cancellationToken) =>
        await service.RestoreUserAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> SoftDeleteRole(
        Guid id,
        IFoundationIdentityAdminService service,
        CancellationToken cancellationToken) =>
        await service.SoftDeleteRoleAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> RestoreRole(
        Guid id,
        IFoundationIdentityAdminService service,
        CancellationToken cancellationToken) =>
        await service.RestoreRoleAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> SoftDeleteCompany(
        Guid id,
        IFoundationIdentityAdminService service,
        CancellationToken cancellationToken) =>
        await service.SoftDeleteCompanyAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> RestoreCompany(
        Guid id,
        IFoundationIdentityAdminService service,
        CancellationToken cancellationToken) =>
        await service.RestoreCompanyAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static FoundationCompanyMetadataDefinitionDto MapCompanyMetadataDefinition(
        FoundationCompanyMetadataDefinition definition) =>
        new(
            definition.AppId,
            definition.Key,
            definition.Namespace,
            definition.Category,
            definition.DisplayName,
            definition.Description,
            definition.ValueType,
            definition.IsSensitive ? null : definition.DefaultValueJson,
            definition.AllowedValues.ToList(),
            definition.MinimumInteger,
            definition.MaximumInteger,
            definition.MinimumDecimal,
            definition.MaximumDecimal,
            definition.DecimalScale,
            definition.IsRequired,
            definition.IsSensitive,
            definition.IsVisibleInAdmin,
            definition.IsEditableInAdmin,
            definition.SortOrder,
            definition.SchemaVersion);

    private static FoundationResolvedCompanyMetadataDto MapResolvedCompanyMetadata(
        FoundationResolvedCompanyMetadata resolved)
    {
        var sensitive = resolved.Definition.IsSensitive;
        return new FoundationResolvedCompanyMetadataDto(
            MapCompanyMetadataDefinition(resolved.Definition),
            resolved.CompanyId,
            sensitive ? null : resolved.EffectiveValueJson,
            resolved.Source,
            resolved.HasExplicitValue,
            sensitive ? null : resolved.ExplicitValueJson,
            resolved.ExplicitValueId,
            resolved.UpdatedByUserId,
            resolved.CreatedAtUtc,
            resolved.UpdatedAtUtc,
            resolved.ConcurrencyStamp,
            resolved.IsAvailable);
    }

    private sealed class UserListQuery
    {
        public string? Search { get; init; }

        public Guid? CompanyId { get; init; }

        public string? Role { get; init; }

        public bool? IsActive { get; init; }

        public bool? IncludeDeleted { get; init; }

        public FoundationUserLifecycleStatus? LifecycleStatus { get; init; }

        public string? Status { get; init; }

        public bool? TwoFactorEnabled { get; init; }

        public bool? TwoFactorRequired { get; init; }

        public bool? EmailConfirmed { get; init; }

        public bool? Locked { get; init; }

        [Microsoft.AspNetCore.Mvc.FromQuery]
        public string[]? PermissionNames { get; init; }

        public FoundationPermissionMatchMode? PermissionMatchMode { get; init; }

        public int? Skip { get; init; }

        public int? Take { get; init; }

        public UserListFilter ToApplicationFilter() =>
            new()
            {
                Search = Search,
                CompanyId = CompanyId,
                Role = Role,
                IsActive = IsActive,
                IncludeDeleted = IncludeDeleted,
                LifecycleStatus = LifecycleStatus,
                Status = Status,
                TwoFactorEnabled = TwoFactorEnabled,
                TwoFactorRequired = TwoFactorRequired,
                EmailConfirmed = EmailConfirmed,
                Locked = Locked,
                PermissionNames = PermissionNames ?? [],
                PermissionMatchMode = PermissionMatchMode,
                Skip = Skip,
                Take = Take
            };
    }

    private static void SuppressImpersonationAuditBodies(HttpContext httpContext)
    {
        httpContext.Items[FoundationAuditContextItems.SuppressRequestBody] = true;
        httpContext.Items[FoundationAuditContextItems.SuppressResponseBody] = true;
    }

    private static IResult ToProblem(FoundationProblemException exception) =>
        new FoundationProblemResult(exception, includeRetryAfter: false);

    private static IResult ToSignInProblem(FoundationProblemException exception) =>
        new FoundationProblemResult(exception, includeRetryAfter: true);

    private sealed class FoundationProblemResult(
        FoundationProblemException exception,
        bool includeRetryAfter) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            if (includeRetryAfter &&
                exception.StatusCode == StatusCodes.Status429TooManyRequests &&
                exception.Extensions?.TryGetValue("retryAfterSeconds", out var retryAfterValue) == true &&
                int.TryParse(Convert.ToString(retryAfterValue, System.Globalization.CultureInfo.InvariantCulture), out var retryAfterSeconds) &&
                retryAfterSeconds > 0)
            {
                httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            await Results.Problem(
                detail: exception.Message,
                statusCode: exception.StatusCode,
                title: exception.Title,
                type: exception.Type,
                extensions: exception.Extensions?.ToDictionary(
                    item => item.Key,
                    item => item.Value)).ExecuteAsync(httpContext);
        }
    }
}
