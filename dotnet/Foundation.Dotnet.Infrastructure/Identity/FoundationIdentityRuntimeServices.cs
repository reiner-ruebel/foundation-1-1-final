using Foundation.Dotnet.Application.Audit;
using Foundation.Dotnet.Application.Delivery;
using Foundation.Dotnet.Application.Exceptions;
using Foundation.Dotnet.Application.Identity;
using Foundation.Dotnet.Infrastructure.Persistence.Sql.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Foundation.Dotnet.Infrastructure.Identity;

public sealed partial class FoundationAuthService(
    UserManager<FoundationUser> userManager,
    FoundationDbContext db,
    FoundationJwtTokenService tokenService,
    IFoundationDeliveryService deliveryService,
    FoundationTwoFactorSessionStore twoFactorSessions,
    FoundationPasswordChangeSessionStore passwordChangeSessions,
    IFoundationAuthAbuseGuard authAbuseGuard,
    ICurrentUserContext currentUser,
    ICurrentExecutionContext executionContext,
    IFoundationIdentityAuditEventWriter auditWriter,
    IHttpContextAccessor httpContextAccessor,
    IOptions<FoundationIdentityOptions> options,
    IHostEnvironment environment,
    IFoundationAuthAbuseEvidenceService? authAbuseEvidence = null) : IFoundationAuthService, IFoundationClientAuthService,
    IFoundationReusableClientRefreshService
{
    private const string PasswordResetRequestedEventType = "foundation.identity.passwordReset.requested";
    private const string PasswordResetCompletedEventType = "foundation.identity.passwordReset.completed";
    private const string AccountActivatedEventType = "foundation.identity.user.activated";
    private const string PasswordChangedEventType = "foundation.identity.password.changed";
    private const string ForcedPasswordChangedEventType = "foundation.identity.password.forcedChangeCompleted";
    private const string TwoFactorEnrollmentCompletedEventType = "foundation.identity.user.twoFactorEnrollmentCompleted";
    private const string TwoFactorResetRequestedEventType = "foundation.identity.twoFactorReset.requested";
    private const string TwoFactorResetCompletedEventType = "foundation.identity.twoFactorReset.completed";
    private const string LoginSucceededEventType = "foundation.identity.auth.loginSucceeded";
    private const string LoginFailedEventType = "foundation.identity.auth.loginFailed";
    private const string TwoFactorFailedEventType = "foundation.identity.auth.twoFactorFailed";
    private const string AccountLockedEventType = "foundation.identity.auth.accountLocked";
    private const string LoginBlockedLockedEventType = "foundation.identity.auth.loginBlockedLocked";
    private const string AuthenticationEventFamily = "authentication";
    private const string LockoutEventFamily = "lockout";
    private const string UserTargetType = "User";
    private const string AuthenticationAttemptTargetType = "AuthenticationAttempt";
    private const string PasswordResetMessageType = "foundation.identity.passwordReset";
    private const string TwoFactorResetMessageType = "foundation.identity.twoFactorReset";
    private const string ActivationTokenPurpose = "FoundationAccountActivation";
    private const string TwoFactorResetTokenPurpose = "FoundationTwoFactorAuthenticatorReset";
    private const int LockedOutProblemStatusCode = 423;
    private const string LockedOutProblemTitle = "Account temporarily locked";
    private const string LockedOutProblemDetail = "This account is temporarily locked after too many failed sign-in attempts. Wait and try again later, or contact an administrator.";
    private const string LockedOutProblemType = "https://foundation.dotnet/problems/account-locked";
    private const string ActivationCompletedMessage = "Your account has been activated. Sign in with your new password.";
    private const string GenericForgotPasswordMessage = "If the account is eligible, password reset instructions have been sent.";
    private const string GenericTwoFactorResetRequestMessage = "If the account is eligible, reset instructions have been sent by email.";
    private const string TwoFactorResetCompletedMessage = "Your authenticator has been reset. Sign in again with the new authenticator.";
    private static readonly JsonSerializerOptions AuditMetadataJsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IFoundationAuthAbuseEvidenceService authAbuseEvidenceService =
        authAbuseEvidence ?? NullFoundationAuthAbuseEvidenceService.Instance;

    public Task<LoginResultDto> LoginAsync(LoginRequestDto request, CancellationToken cancellationToken = default) =>
        LoginInternalAsync(request, false, cancellationToken);

    public Task<LoginResultDto> LoginClientAsync(LoginRequestDto request, CancellationToken cancellationToken = default) =>
        LoginInternalAsync(request, true, cancellationToken);

    private async Task<LoginResultDto> LoginInternalAsync(
        LoginRequestDto request, bool clientLogin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (clientLogin && !options.Value.Jwt.ClientGrantsEnabled)
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");

        var normalizedUserKey = NormalizeUserKey(request.UserNameOrEmail);
        var user = await FindUserAsync(request.UserNameOrEmail, cancellationToken);
        var guardUserKey = user?.Id.ToString() ?? normalizedUserKey;
        await ThrowIfAuthAbuseBlockedAsync(
            guardUserKey,
            FoundationAuthAbusePhase.PasswordLogin,
            knownUser: user is not null,
            cancellationToken);

        if (user is null)
        {
            await RecordAuthAbuseFailureAsync(
                guardUserKey,
                FoundationAuthAbusePhase.PasswordLogin,
                knownUser: false,
                cancellationToken);
            await WriteLoginFailedAsync(
                null,
                knownUser: false,
                "unknownOrInvalid",
                authPhase: "password",
                authFlow: "password",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid user name or password.");
        }

        if (!await CanSignInAsync(user))
        {
            await RecordAuthAbuseFailureAsync(
                guardUserKey,
                FoundationAuthAbusePhase.PasswordLogin,
                knownUser: true,
                cancellationToken);
            await WriteLoginFailedAsync(
                user,
                knownUser: true,
                "disabledOrNotEligible",
                authPhase: "password",
                authFlow: "password",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid user name or password.");
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            await RecordAuthAbuseFailureAsync(
                guardUserKey,
                FoundationAuthAbusePhase.PasswordLogin,
                knownUser: true,
                cancellationToken);
            await WriteLoginFailedAsync(
                user,
                knownUser: true,
                "locked",
                authPhase: "password",
                authFlow: "password",
                cancellationToken);
            await WriteLoginBlockedLockedAsync(user, cancellationToken);
            throw new FoundationProblemException(
                LockedOutProblemStatusCode,
                LockedOutProblemTitle,
                LockedOutProblemDetail,
                LockedOutProblemType);
        }

        var passwordValid = await userManager.CheckPasswordAsync(user, request.Password);
        if (!passwordValid)
        {
            var wasLocked = await userManager.IsLockedOutAsync(user);
            if (await userManager.GetLockoutEnabledAsync(user))
            {
                await userManager.AccessFailedAsync(user);
            }

            await RecordAuthAbuseFailureAsync(
                guardUserKey,
                FoundationAuthAbusePhase.PasswordLogin,
                knownUser: true,
                cancellationToken);
            await WriteLoginFailedAsync(
                user,
                knownUser: true,
                "badPassword",
                authPhase: "password",
                authFlow: "password",
                cancellationToken);

            if (!wasLocked && await userManager.IsLockedOutAsync(user))
            {
                await WriteAccountLockedAsync(user, cancellationToken);
            }

            throw new UnauthorizedAccessException("Invalid user name or password.");
        }

        await userManager.ResetAccessFailedCountAsync(user);
        await RecordAuthAbuseSuccessAsync(
            guardUserKey,
            FoundationAuthAbusePhase.PasswordLogin,
            knownUser: true,
            cancellationToken);

        if (clientLogin)
        {
            if (!string.Equals(options.Value.TwoFactor.TotpHashMode, "Sha512", StringComparison.OrdinalIgnoreCase) ||
                !await tokenService.IsClientEligibleAsync(user.Id, cancellationToken))
                throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
            if (!user.TwoFactorEnabled)
                return new LoginResultDto(false, null, null,
                    "Complete required authenticator setup before API sign-in.", RequiresTwoFactorEnrollment: true);
        }
        if (clientLogin || RequiresTwoFactorVerification(user))
        {
            var sessionId = clientLogin
                ? twoFactorSessions.CreateClientVerification(user.Id, options.Value.TwoFactor.TwoFactorSessionLifetimeMinutes)
                : twoFactorSessions.CreateVerification(user.Id, options.Value.TwoFactor.TwoFactorSessionLifetimeMinutes);
            return new LoginResultDto(
                true,
                sessionId,
                null,
                "Two-factor authentication is required.",
                TwoFactorCountdownSeconds: ResolveVerificationCountdownSeconds());
        }

        if (await RequiresPasswordChangeAsync(user, cancellationToken))
        {
            return await CreateForcedPasswordChangeResultAsync(user, cancellationToken);
        }

        if (RequiresTwoFactorEnrollment(user))
        {
            var sessionId = twoFactorSessions.CreateEnrollment(
                user.Id,
                ResolveEnrollmentSessionLifetimeSeconds());
            return new LoginResultDto(
                false,
                null,
                null,
                "Two-factor enrollment is required.",
                RequiresTwoFactorEnrollment: true,
                TwoFactorEnrollmentSessionId: sessionId,
                TwoFactorCountdownSeconds: ResolveEnrollmentSessionLifetimeSeconds());
        }

        var token = await tokenService.IssueAsync(
            user,
            executionContext.RemoteIpAddress,
            executionContext.UserAgent,
            cancellationToken);

        await WriteLoginSucceededAsync(user, "passwordOnly", cancellationToken);

        return new LoginResultDto(false, null, token);
    }

    public Task<LoginResultDto> CompleteTwoFactorLoginAsync(CompleteTwoFactorLoginRequestDto request,
        CancellationToken cancellationToken = default) => CompleteTwoFactorInternalAsync(request, false, cancellationToken);

    public Task<LoginResultDto> CompleteClientTwoFactorLoginAsync(CompleteTwoFactorLoginRequestDto request,
        CancellationToken cancellationToken = default) => CompleteTwoFactorInternalAsync(request, true, cancellationToken);

    private async Task<LoginResultDto> CompleteTwoFactorInternalAsync(
        CompleteTwoFactorLoginRequestDto request, bool clientLogin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (clientLogin && !options.Value.Jwt.ClientGrantsEnabled)
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
        bool GetVerification(string id, out Guid userId) => clientLogin
            ? twoFactorSessions.TryGetClientVerification(id, out userId)
            : twoFactorSessions.TryGetVerification(id, out userId);
        bool ConsumeVerification(string id, out Guid userId) => clientLogin
            ? twoFactorSessions.TryConsumeClientVerification(id, out userId)
            : twoFactorSessions.TryConsumeVerification(id, out userId);
        if (clientLogin && !string.Equals(options.Value.TwoFactor.TotpHashMode, "Sha512", StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");

        var hasVerificationSession = GetVerification(request.TwoFactorSessionId, out var sessionUserId);
        var guardUserKey = hasVerificationSession
            ? sessionUserId.ToString()
            : request.TwoFactorSessionId;

        await ThrowIfAuthAbuseBlockedAsync(
            guardUserKey,
            FoundationAuthAbusePhase.TwoFactorLogin,
            knownUser: hasVerificationSession,
            cancellationToken);

        if (!GetVerification(request.TwoFactorSessionId, out var userId))
        {
            await RecordAuthAbuseFailureAsync(
                request.TwoFactorSessionId,
                FoundationAuthAbusePhase.TwoFactorLogin,
                knownUser: false,
                cancellationToken);
            await WriteTwoFactorFailedAsync(
                null,
                knownUser: false,
                "invalidOrExpiredSession",
                authFlow: "login",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid or expired two-factor session.");
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !await CanSignInAsync(user))
        {
            ConsumeVerification(request.TwoFactorSessionId, out _);
            await RecordAuthAbuseFailureAsync(
                userId.ToString(),
                FoundationAuthAbusePhase.TwoFactorLogin,
                knownUser: false,
                cancellationToken);
            await WriteTwoFactorFailedAsync(
                user,
                knownUser: user is not null,
                "invalidOrExpiredSession",
                authFlow: "login",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid two-factor session.");
        }

        var code = NormalizeTwoFactorCode(request.Code);
        var valid = !clientLogin && IsDevelopmentBypassAllowed() &&
                    string.Equals(code, options.Value.TwoFactor.DevelopmentBypassCode, StringComparison.Ordinal);

        if (!valid && user.TwoFactorEnabled)
        {
            valid = await userManager.VerifyTwoFactorTokenAsync(
                user,
                TokenOptions.DefaultAuthenticatorProvider,
                code);
        }

        if (!valid)
        {
            await RecordAuthAbuseFailureAsync(
                user.Id.ToString(),
                FoundationAuthAbusePhase.TwoFactorLogin,
                knownUser: true,
                cancellationToken);
            await WriteTwoFactorFailedAsync(
                user,
                knownUser: true,
                "invalidCode",
                authFlow: "login",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid two-factor code.");
        }

        if (!ConsumeVerification(request.TwoFactorSessionId, out var consumedUserId) ||
            consumedUserId != user.Id)
        {
            await RecordAuthAbuseFailureAsync(
                user.Id.ToString(),
                FoundationAuthAbusePhase.TwoFactorLogin,
                knownUser: true,
                cancellationToken);
            await WriteTwoFactorFailedAsync(
                user,
                knownUser: true,
                "invalidOrExpiredSession",
                authFlow: "login",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid or expired two-factor session.");
        }

        await RecordAuthAbuseSuccessAsync(
            user.Id.ToString(),
            FoundationAuthAbusePhase.TwoFactorLogin,
            knownUser: true,
            cancellationToken);

        if (await RequiresPasswordChangeAsync(user, cancellationToken))
        {
            return await CreateForcedPasswordChangeResultAsync(user, cancellationToken);
        }

        var token = clientLogin
            ? await tokenService.IssueClientAsync(user, executionContext.RemoteIpAddress, executionContext.UserAgent, cancellationToken)
            : await tokenService.IssueAsync(user, executionContext.RemoteIpAddress, executionContext.UserAgent, cancellationToken);

        await WriteLoginSucceededAsync(user, "twoFactorCompleted", cancellationToken);

        return new LoginResultDto(false, null, token);
    }

    public Task<TokenResultDto> RefreshAsync(
        RefreshTokenRequestDto request,
        CancellationToken cancellationToken = default) =>
        tokenService.RefreshAsync(
            request.RefreshToken,
            executionContext.RemoteIpAddress,
            executionContext.UserAgent,
            cancellationToken);

    public Task<TokenResultDto> RefreshClientAsync(RefreshTokenRequestDto request,
        CancellationToken cancellationToken = default) =>
        tokenService.RefreshClientAsync(request.RefreshToken, executionContext.RemoteIpAddress,
            executionContext.UserAgent, cancellationToken);

    public Task<TokenResultDto> RefreshReusableClientAsync(RefreshTokenRequestDto request,
        CancellationToken cancellationToken = default) =>
        tokenService.RefreshReusableClientAsync(request.RefreshToken, executionContext.RemoteIpAddress,
            executionContext.UserAgent, cancellationToken);

    public Task LogoutAsync(
        RefreshTokenRequestDto request,
        CancellationToken cancellationToken = default) =>
        tokenService.RevokeAsync(
            request.RefreshToken,
            executionContext.RemoteIpAddress,
            FoundationJwtTokenService.LogoutReason,
            cancellationToken);

    // Draining remains possible with issuance disabled, but only for client grants.
    public Task LogoutClientAsync(RefreshTokenRequestDto request, CancellationToken cancellationToken = default) =>
        tokenService.RevokeClientAsync(request.RefreshToken, executionContext.RemoteIpAddress,
            FoundationJwtTokenService.LogoutReason, cancellationToken);

    public async Task<ForgotPasswordResultDto> RequestPasswordResetAsync(
        ForgotPasswordRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!options.Value.PasswordRecovery.Enabled)
        {
            await WriteAuditAsync(
                PasswordResetRequestedEventType,
                "User",
                targetId: null,
                targetDisplayName: null,
                new { Delivered = false, Reason = "password-recovery-disabled" },
                cancellationToken);
            return GenericForgotPasswordResult();
        }

        var user = await FindUserAsync(request.UserNameOrEmail, cancellationToken);
        if (user is null || !IsPasswordResetEligible(user))
        {
            await WriteAuditAsync(
                PasswordResetRequestedEventType,
                "User",
                targetId: null,
                targetDisplayName: null,
                new { Delivered = false, Reason = "not-eligible-or-missing" },
                cancellationToken);
            return GenericForgotPasswordResult();
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var expiresAtUtc = DateTime.UtcNow.AddMinutes(
            Math.Max(1, options.Value.PasswordRecovery.ResetTokenLifetimeMinutes));
        var resetUrl = BuildResetUrl(request, user, token);
        var deliveryResult = await deliveryService.DeliverAsync(
            new FoundationDeliveryMessage
            {
                Recipient = user.Email ?? user.UserName ?? user.Id.ToString(),
                Subject = "Reset your password",
                MessageType = PasswordResetMessageType,
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = expiresAtUtc,
                ResetUrl = resetUrl,
                Metadata =
                {
                    ["userId"] = user.Id.ToString(),
                    ["expiresAtUtc"] = expiresAtUtc.ToString("O")
                }
            },
            cancellationToken);

        await WriteAuditAsync(
            PasswordResetRequestedEventType,
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                Delivered = deliveryResult.Delivered,
                deliveryResult.DeliveryKind,
                ExpiresAtUtc = expiresAtUtc
            },
            cancellationToken);

        return GenericForgotPasswordResult();
    }

    public async Task ResetPasswordAsync(
        ResetPasswordRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsurePasswordRecoveryEnabled();

        // The public reset proof establishes which policy is applicable. Do not
        // reveal a stronger-role policy before that opaque proof is valid.
        var user = await ResolveResetProofUserAsync(
            new PublicPasswordPolicyRequestDto
            {
                UserId = request.UserId,
                Proof = request.Token
            },
            cancellationToken);

        FoundationPasswordPolicy.ThrowIfInvalid(
            request.NewPassword,
            await IsAdminUserAsync(user.Id, cancellationToken),
            options.Value.Password);

        var resetResult = await userManager.ResetPasswordAsync(
            user,
            NormalizeResetToken(request.Token),
            request.NewPassword);
        if (!resetResult.Succeeded)
        {
            if (resetResult.Errors.Any(error =>
                    error.Code.Contains("InvalidToken", StringComparison.OrdinalIgnoreCase) ||
                    error.Description.Contains("invalid token", StringComparison.OrdinalIgnoreCase)))
            {
                throw InvalidResetTokenProblem();
            }

            ThrowIdentityResultAsProblem(resetResult);
        }

        ThrowIdentityResultAsProblem(await userManager.UpdateSecurityStampAsync(user));
        await MarkPasswordPolicyConfirmedAsync(user, cancellationToken);
        user.UpdatedAtUtc = DateTime.UtcNow;
        ThrowIdentityResultAsProblem(await userManager.UpdateAsync(user));
        var revokedCount = await tokenService.RevokeAllRefreshTokensForUserAsync(
            user.Id,
            FoundationJwtTokenService.PasswordResetReason,
            cancellationToken);

        await WriteAuditAsync(
            PasswordResetCompletedEventType,
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new { RevokedSessionCount = revokedCount },
            cancellationToken);
    }

    public async Task<ActivateAccountResultDto> ActivateAccountAsync(
        ActivateAccountRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureActivationEnabled();

        var normalizedUserKey = NormalizeUserKey(request.UserId);
        await ThrowIfAuthAbuseBlockedAsync(
            normalizedUserKey,
            FoundationAuthAbusePhase.AccountActivation,
            knownUser: false,
            cancellationToken);

        if (!Guid.TryParse(request.UserId, out var userId))
        {
            await RecordActivationFailureAsync(normalizedUserKey, knownUser: false, cancellationToken);
            throw InvalidActivationProblem();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        var now = DateTime.UtcNow;
        if (user is null ||
            !IsPendingInvitation(user) ||
            user.ActivationExpiresAtUtc is null ||
            user.ActivationExpiresAtUtc <= now)
        {
            await RecordActivationFailureAsync(normalizedUserKey, knownUser: user is not null, cancellationToken);
            throw InvalidActivationProblem();
        }

        var token = NormalizeActivationValue(request.ActivationValue);
        var tokenValid = await userManager.VerifyUserTokenAsync(
            user,
            FoundationActivationTokenProvider.ProviderName,
            ActivationTokenPurpose,
            token);
        if (!tokenValid)
        {
            await RecordActivationFailureAsync(normalizedUserKey, knownUser: true, cancellationToken);
            throw InvalidActivationProblem();
        }

        FoundationPasswordPolicy.ThrowIfInvalid(
            request.NewPassword,
            await IsAdminUserAsync(user.Id, cancellationToken),
            options.Value.Password);

        var passwordResult = await userManager.AddPasswordAsync(user, request.NewPassword);
        ThrowIdentityResultAsProblem(passwordResult);

        user.EmailConfirmed = true;
        user.IsActive = true;
        user.ClearPendingCredentialProof();
        user.InvitationAcceptedAtUtc = now;
        user.ActivationRevokedAtUtc = null;
        user.PasswordChangeRequired = false;
        user.PasswordPolicyConfirmedAtUtc = now;
        user.NormalAccessTokenVersion = NewNormalAccessTokenVersion();
        user.UpdatedAtUtc = now;
        ThrowIdentityResultAsProblem(await userManager.UpdateAsync(user));
        ThrowIdentityResultAsProblem(await userManager.UpdateSecurityStampAsync(user));
        var revokedCount = await tokenService.RevokeAllRefreshTokensForUserAsync(
            user.Id,
            FoundationJwtTokenService.AccountActivationReason,
            cancellationToken);

        await RecordAuthAbuseSuccessAsync(
            normalizedUserKey,
            FoundationAuthAbusePhase.AccountActivation,
            knownUser: true,
            cancellationToken);

        await WriteAuditAsync(
            AccountActivatedEventType,
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new { RevokedSessionCount = revokedCount },
            cancellationToken);

        return new ActivateAccountResultDto(true, ActivationCompletedMessage);
    }

    public async Task<ChangePasswordResultDto> ChangePasswordAsync(
        ChangePasswordRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await GetRequiredCurrentUserAsync(cancellationToken);
        FoundationPasswordPolicy.ThrowIfInvalid(
            request.NewPassword,
            await IsAdminUserAsync(user.Id, cancellationToken),
            options.Value.Password);

        var changeResult = await userManager.ChangePasswordAsync(
            user,
            request.CurrentPassword,
            request.NewPassword);

        if (!changeResult.Succeeded)
        {
            if (changeResult.Errors.Any(error =>
                    error.Code.Contains("PasswordMismatch", StringComparison.OrdinalIgnoreCase)))
            {
                throw new FoundationProblemException(
                    StatusCodes.Status400BadRequest,
                    "Validation failed",
                    "The current password is not valid.",
                    "https://foundation.dotnet/problems/validation-error");
            }

            ThrowIdentityResultAsProblem(changeResult);
        }

        ThrowIdentityResultAsProblem(await userManager.UpdateSecurityStampAsync(user));
        await MarkPasswordPolicyConfirmedAsync(user, cancellationToken);
        user.UpdatedAtUtc = DateTime.UtcNow;
        ThrowIdentityResultAsProblem(await userManager.UpdateAsync(user));
        var revokedCount = await tokenService.RevokeAllRefreshTokensForUserAsync(
            user.Id,
            FoundationJwtTokenService.PasswordChangedReason,
            cancellationToken);

        await WriteAuditAsync(
            PasswordChangedEventType,
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new { RevokedSessionCount = revokedCount },
            cancellationToken);

        return new ChangePasswordResultDto(true, revokedCount);
    }

    public async Task<PasswordPolicyDto> GetCurrentPasswordPolicyAsync(
        CancellationToken cancellationToken = default)
    {
        var user = await GetRequiredCurrentUserAsync(cancellationToken);
        return await ResolvePasswordPolicyAsync(user.Id, cancellationToken);
    }

    public Task<PasswordPolicyDto> GetPasswordPolicyPreviewAsync(
        PasswordPolicyPreviewRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var requiresStronger = FoundationPasswordPolicy.RequiresStrongerPolicy(
            request.RoleNames,
            options.Value.Password);
        return Task.FromResult(FoundationPasswordPolicy.Describe(requiresStronger, options.Value.Password));
    }

    public async Task<PasswordPolicyDto> GetResetPasswordPolicyAsync(
        PublicPasswordPolicyRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var user = await ResolveResetProofUserAsync(request, cancellationToken);
        return await ResolvePasswordPolicyAsync(user.Id, cancellationToken);
    }

    public async Task<PasswordPolicyDto> GetActivationPasswordPolicyAsync(
        PublicPasswordPolicyRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var user = await ResolveActivationProofUserAsync(request, cancellationToken);
        return await ResolvePasswordPolicyAsync(user.Id, cancellationToken);
    }

    public async Task<ForcedPasswordChangeResultDto> CompleteForcedPasswordChangeAsync(
        ForcedPasswordChangeRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!passwordChangeSessions.TryConsume(request.PasswordChangeSessionId, out var userId))
        {
            throw new UnauthorizedAccessException("Invalid or expired password-change session.");
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !await CanSignInAsync(user))
        {
            throw new UnauthorizedAccessException("Invalid or expired password-change session.");
        }

        FoundationPasswordPolicy.ThrowIfInvalid(
            request.NewPassword,
            await RequiresStrongerPasswordPolicyAsync(user.Id, cancellationToken),
            options.Value.Password);

        var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var resetResult = await userManager.ResetPasswordAsync(user, resetToken, request.NewPassword);
        ThrowIdentityResultAsProblem(resetResult);

        user.PasswordChangeRequired = false;
        user.PasswordPolicyConfirmedAtUtc = DateTime.UtcNow;
        user.NormalAccessTokenVersion = NewNormalAccessTokenVersion();
        user.UpdatedAtUtc = DateTime.UtcNow;
        ThrowIdentityResultAsProblem(await userManager.UpdateSecurityStampAsync(user));
        ThrowIdentityResultAsProblem(await userManager.UpdateAsync(user));
        var revokedCount = await tokenService.RevokeAllRefreshTokensForUserAsync(
            user.Id,
            FoundationJwtTokenService.PasswordChangedReason,
            cancellationToken);

        await WriteAuditAsync(
            ForcedPasswordChangedEventType,
            UserTargetType,
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new { RevokedSessionCount = revokedCount, Reason = "forcedChange" },
            cancellationToken);

        return new ForcedPasswordChangeResultDto(true, revokedCount);
    }

    public async Task<CurrentUserDto> GetMeAsync(CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            return new CurrentUserDto(null, null, null, null, false, null, null, [], []);
        }

        var user = await db.Users.AsNoTracking()
            .Where(item => item.Id == currentUser.UserId.Value)
            .FirstOrDefaultAsync(cancellationToken);
        var permissions = await GetEffectivePermissionNamesAsync(currentUser.UserId.Value, cancellationToken);

        return new CurrentUserDto(
            currentUser.UserId,
            currentUser.UserName,
            currentUser.Email,
            user?.DisplayName,
            true,
            currentUser.CurrentCompanyId,
            currentUser.CurrentCompanyName,
            currentUser.Roles.ToList(),
            permissions);
    }

    private async Task<IReadOnlyList<string>> GetEffectivePermissionNamesAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var isActiveUser = await db.Users.AsNoTracking()
            .AnyAsync(item => item.Id == userId && item.IsActive && !item.IsDeleted, cancellationToken);
        if (!isActiveUser)
        {
            return [];
        }

        var activePermissionNames = await db.Permissions.AsNoTracking()
            .Where(permission => permission.IsActive && !permission.IsDeleted)
            .Select(permission => permission.Name)
            .ToListAsync(cancellationToken);
        var activePermissionSet = activePermissionNames.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rolePermissionNames = await db.UserRoles.AsNoTracking()
            .Where(userRole => userRole.UserId == userId)
            .Join(
                db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsDeleted),
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => userRole)
            .Join(
                db.RolePermissions.AsNoTracking(),
                userRole => userRole.RoleId,
                rolePermission => rolePermission.RoleId,
                (userRole, rolePermission) => rolePermission)
            .Join(
                db.Permissions.AsNoTracking().Where(permission => permission.IsActive && !permission.IsDeleted),
                rolePermission => rolePermission.PermissionId,
                permission => permission.Id,
                (rolePermission, permission) => permission.Name)
            .ToListAsync(cancellationToken);
        var rolePermissionSet = rolePermissionNames.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var userPermissionStates = await db.UserPermissions.AsNoTracking()
            .Where(userPermission => userPermission.UserId == userId)
            .Join(
                db.Permissions.AsNoTracking().Where(permission => permission.IsActive && !permission.IsDeleted),
                userPermission => userPermission.PermissionId,
                permission => permission.Id,
                (userPermission, permission) => new
                {
                    permission.Name,
                    userPermission.State
                })
            .ToListAsync(cancellationToken);

        var userPermissionStateByName = userPermissionStates
            .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Last().State,
                StringComparer.OrdinalIgnoreCase);

        var granted = activePermissionNames
            .Where(permissionName => IsEffectivePermissionGranted(permissionName, []))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return granted;

        bool IsEffectivePermissionGranted(string permissionName, HashSet<string> visited)
        {
            if (!activePermissionSet.Contains(permissionName) ||
                !visited.Add(permissionName))
            {
                return false;
            }

            if (userPermissionStateByName.TryGetValue(permissionName, out var userState))
            {
                return userState == FoundationPermissionState.Granted;
            }

            if (rolePermissionSet.Contains(permissionName))
            {
                return true;
            }

            var compatibilityPermission = FoundationPermissionNames.GetCompatibilityPermission(permissionName);
            return compatibilityPermission is not null &&
                   IsEffectivePermissionGranted(compatibilityPermission, visited);
        }
    }

    public Task<TwoFactorPolicyDto> GetTwoFactorPolicyAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new TwoFactorPolicyDto(
            options.Value.TwoFactor.RequireTwoFactorForUsers,
            ResolveVerificationCountdownSeconds(),
            ResolveEnrollmentSessionLifetimeSeconds()));

    public async Task<CurrentUserTwoFactorStatusDto> GetCurrentUserTwoFactorStatusAsync(
        CancellationToken cancellationToken = default)
    {
        var user = await GetRequiredCurrentUserAsync(cancellationToken);
        var isRequired = IsTwoFactorRequiredForUser(user);
        var isEnrolled = IsTwoFactorEnrolledForUser(user);

        return new CurrentUserTwoFactorStatusDto(
            isRequired,
            isEnrolled,
            options.Value.TwoFactor.RequireTwoFactorForUsers,
            CanCurrentUserStartTwoFactorSetup(user),
            isEnrolled,
            false,
            ResolveVerificationCountdownSeconds(),
            ResolveEnrollmentSessionLifetimeSeconds());
    }

    public async Task<TwoFactorSetupDto> GetTwoFactorSetupAsync(CancellationToken cancellationToken = default)
    {
        var user = await GetRequiredCurrentUserAsync(cancellationToken);
        EnsureCanStartCurrentUserTwoFactorSetup(user);
        return await GetTwoFactorSetupForUserAsync(user);
    }

    public async Task<bool> ConfirmTwoFactorSetupAsync(
        ConfirmTwoFactorSetupRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var user = await GetRequiredCurrentUserAsync(cancellationToken);
        EnsureCanStartCurrentUserTwoFactorSetup(user);
        var code = NormalizeTwoFactorCode(request.Code);
        var valid = await userManager.VerifyTwoFactorTokenAsync(
            user,
            TokenOptions.DefaultAuthenticatorProvider,
            code);

        if (!valid)
        {
            return false;
        }

        await CompleteTwoFactorEnrollmentStateAsync(
            user,
            markRequired: IsTwoFactorRequiredForUser(user),
            cancellationToken);
        return true;
    }

    public async Task<TwoFactorSetupDto> GetTwoFactorEnrollmentSetupAsync(
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        if (!twoFactorSessions.TryGetEnrollment(sessionId, out var userId))
        {
            throw new UnauthorizedAccessException("Invalid or expired two-factor enrollment session.");
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !await CanSignInAsync(user) || !RequiresTwoFactorEnrollment(user))
        {
            throw new UnauthorizedAccessException("Invalid two-factor enrollment session.");
        }

        return await GetTwoFactorSetupForUserAsync(user);
    }

    public async Task<TokenResultDto> ConfirmTwoFactorEnrollmentAsync(
        ConfirmTwoFactorEnrollmentRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var hasEnrollmentSession = twoFactorSessions.TryGetEnrollment(request.TwoFactorEnrollmentSessionId, out _);
        await ThrowIfAuthAbuseBlockedAsync(
            request.TwoFactorEnrollmentSessionId,
            FoundationAuthAbusePhase.TwoFactorEnrollment,
            knownUser: hasEnrollmentSession,
            cancellationToken);

        if (!twoFactorSessions.TryGetEnrollment(request.TwoFactorEnrollmentSessionId, out var userId))
        {
            await RecordAuthAbuseFailureAsync(
                request.TwoFactorEnrollmentSessionId,
                FoundationAuthAbusePhase.TwoFactorEnrollment,
                knownUser: false,
                cancellationToken);
            await WriteTwoFactorFailedAsync(
                null,
                knownUser: false,
                "invalidOrExpiredEnrollmentSession",
                authFlow: "enrollment",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid or expired two-factor enrollment session.");
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !await CanSignInAsync(user) || !RequiresTwoFactorEnrollment(user))
        {
            await RecordAuthAbuseFailureAsync(
                userId.ToString(),
                FoundationAuthAbusePhase.TwoFactorEnrollment,
                knownUser: false,
                cancellationToken);
            await WriteTwoFactorFailedAsync(
                user,
                knownUser: user is not null,
                "notEligible",
                authFlow: "enrollment",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid two-factor enrollment session.");
        }

        var code = NormalizeTwoFactorCode(request.Code);
        var valid = await userManager.VerifyTwoFactorTokenAsync(
            user,
            TokenOptions.DefaultAuthenticatorProvider,
            code);

        if (!valid)
        {
            await RecordAuthAbuseFailureAsync(
                user.Id.ToString(),
                FoundationAuthAbusePhase.TwoFactorEnrollment,
                knownUser: true,
                cancellationToken);
            await WriteTwoFactorFailedAsync(
                user,
                knownUser: true,
                "invalidCode",
                authFlow: "enrollment",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid two-factor code.");
        }

        if (!twoFactorSessions.TryConsumeEnrollment(request.TwoFactorEnrollmentSessionId, out _))
        {
            await WriteTwoFactorFailedAsync(
                user,
                knownUser: true,
                "invalidOrExpiredEnrollmentSession",
                authFlow: "enrollment",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid or expired two-factor enrollment session.");
        }

        await CompleteTwoFactorEnrollmentStateAsync(
            user,
            markRequired: true,
            cancellationToken);
        await RecordAuthAbuseSuccessAsync(
            user.Id.ToString(),
            FoundationAuthAbusePhase.TwoFactorEnrollment,
            knownUser: true,
            cancellationToken);

        var token = await tokenService.IssueAsync(
            user,
            executionContext.RemoteIpAddress,
            executionContext.UserAgent,
            cancellationToken);

        await WriteLoginSucceededAsync(user, "enrollmentCompleted", cancellationToken);

        return token;
    }

    public async Task<RequestTwoFactorResetResultDto> RequestTwoFactorResetAsync(
        RequestTwoFactorResetRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!twoFactorSessions.TryGetVerification(request.TwoFactorSessionId, out var userId))
        {
            await WriteAuditAsync(
                TwoFactorResetRequestedEventType,
                "User",
                targetId: null,
                targetDisplayName: null,
                new { Delivered = false, Reason = "invalid-or-expired-session" },
                cancellationToken);
            return GenericTwoFactorResetRequestResult();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !await CanSignInAsync(user) || !user.TwoFactorEnabled)
        {
            await WriteAuditAsync(
                TwoFactorResetRequestedEventType,
                "User",
                targetId: null,
                targetDisplayName: null,
                new { Delivered = false, Reason = "not-eligible-or-missing" },
                cancellationToken);
            return GenericTwoFactorResetRequestResult();
        }

        var resetValue = await userManager.GenerateUserTokenAsync(
            user,
            TokenOptions.DefaultProvider,
            TwoFactorResetTokenPurpose);
        var expiresAtUtc = DateTime.UtcNow.AddMinutes(
            Math.Max(1, options.Value.PasswordRecovery.ResetTokenLifetimeMinutes));
        var resetUrl = BuildTwoFactorResetUrl(request, user, resetValue);
        var deliveryResult = await deliveryService.DeliverAsync(
            new FoundationDeliveryMessage
            {
                Recipient = user.Email ?? user.UserName ?? user.Id.ToString(),
                Subject = "Reset your Portal authenticator",
                MessageType = TwoFactorResetMessageType,
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = expiresAtUtc,
                ActionUrl = resetUrl,
                ActionLabel = "Reset authenticator",
                Metadata =
                {
                    ["userId"] = user.Id.ToString(),
                    ["expiresAtUtc"] = expiresAtUtc.ToString("O")
                }
            },
            cancellationToken);

        await WriteAuditAsync(
            TwoFactorResetRequestedEventType,
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                Delivered = deliveryResult.Delivered,
                deliveryResult.DeliveryKind,
                ExpiresAtUtc = expiresAtUtc
            },
            cancellationToken);

        return GenericTwoFactorResetRequestResult();
    }

    public async Task<TwoFactorResetSetupDto> GetTwoFactorResetSetupAsync(
        TwoFactorResetSetupRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var requestFingerprint = CreateTwoFactorResetSetupFingerprint(request.UserId, request.ResetValue);
        var resetProofExpiresAtUtc = DateTime.UtcNow.AddMinutes(
            Math.Max(1, options.Value.PasswordRecovery.ResetTokenLifetimeMinutes));

        return await twoFactorSessions.GetOrCreateResetSetupAsync(
            requestFingerprint,
            resetProofExpiresAtUtc,
            async () =>
            {
                var user = await GetValidTwoFactorResetUserAsync(
                    request.UserId,
                    request.ResetValue,
                    cancellationToken);

                ThrowTwoFactorResetSetupResultAsProblem(await userManager.ResetAuthenticatorKeyAsync(user));
                var setup = await GetTwoFactorSetupForUserAsync(user);
                var lifetimeSeconds = ResolveEnrollmentSessionLifetimeSeconds();
                var setupSessionId = twoFactorSessions.CreateResetSetup(
                    user.Id,
                    lifetimeSeconds,
                    requestFingerprint,
                    resetProofExpiresAtUtc);

                return new TwoFactorResetSetupDto(
                    setup.SharedKey,
                    setup.AuthenticatorUri,
                    setupSessionId,
                    lifetimeSeconds);
            });
    }

    public async Task<ConfirmTwoFactorResetResultDto> ConfirmTwoFactorResetAsync(
        ConfirmTwoFactorResetRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var hasResetSetupSession = twoFactorSessions.TryGetResetSetup(request.TwoFactorResetSetupSessionId, out _);
        await ThrowIfAuthAbuseBlockedAsync(
            request.TwoFactorResetSetupSessionId,
            FoundationAuthAbusePhase.TwoFactorReset,
            knownUser: hasResetSetupSession,
            cancellationToken);

        if (!twoFactorSessions.TryGetResetSetup(request.TwoFactorResetSetupSessionId, out var userId))
        {
            await RecordAuthAbuseFailureAsync(
                request.TwoFactorResetSetupSessionId,
                FoundationAuthAbusePhase.TwoFactorReset,
                knownUser: false,
                cancellationToken);
            await WriteTwoFactorFailedAsync(
                null,
                knownUser: false,
                "invalidOrExpiredResetSession",
                authFlow: "reset",
                cancellationToken);
            throw InvalidTwoFactorResetProblem();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !await CanSignInAsync(user))
        {
            await RecordAuthAbuseFailureAsync(
                userId.ToString(),
                FoundationAuthAbusePhase.TwoFactorReset,
                knownUser: false,
                cancellationToken);
            await WriteTwoFactorFailedAsync(
                user,
                knownUser: user is not null,
                "notEligible",
                authFlow: "reset",
                cancellationToken);
            throw InvalidTwoFactorResetProblem();
        }

        var code = NormalizeTwoFactorCode(request.Code);
        var valid = await userManager.VerifyTwoFactorTokenAsync(
            user,
            TokenOptions.DefaultAuthenticatorProvider,
            code);

        if (!valid)
        {
            await RecordAuthAbuseFailureAsync(
                user.Id.ToString(),
                FoundationAuthAbusePhase.TwoFactorReset,
                knownUser: true,
                cancellationToken);
            await WriteTwoFactorFailedAsync(
                user,
                knownUser: true,
                "invalidCode",
                authFlow: "reset",
                cancellationToken);
            throw new UnauthorizedAccessException("Invalid two-factor code.");
        }

        if (!twoFactorSessions.TryConsumeResetSetup(request.TwoFactorResetSetupSessionId, out _))
        {
            await WriteTwoFactorFailedAsync(
                user,
                knownUser: true,
                "invalidOrExpiredResetSession",
                authFlow: "reset",
                cancellationToken);
            throw InvalidTwoFactorResetProblem();
        }

        await CompleteTwoFactorEnrollmentStateAsync(
            user,
            markRequired: user.TwoFactorRequired,
            cancellationToken);
        var revokedCount = await tokenService.RevokeAllRefreshTokensForUserAsync(
            user.Id,
            FoundationJwtTokenService.TwoFactorResetReason,
            cancellationToken);
        await RecordAuthAbuseSuccessAsync(
            user.Id.ToString(),
            FoundationAuthAbusePhase.TwoFactorReset,
            knownUser: true,
            cancellationToken);

        await WriteAuditAsync(
            TwoFactorResetCompletedEventType,
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                RevokedSessionCount = revokedCount,
                user.TwoFactorRequired,
                user.TwoFactorEnrollmentCompletedAtUtc
            },
            cancellationToken);

        return new ConfirmTwoFactorResetResultDto(true, TwoFactorResetCompletedMessage);
    }

    private async Task<TwoFactorSetupDto> GetTwoFactorSetupForUserAsync(FoundationUser user)
    {
        var key = await userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(key))
        {
            await userManager.ResetAuthenticatorKeyAsync(user);
            key = await userManager.GetAuthenticatorKeyAsync(user);
        }

        var issuer = Uri.EscapeDataString(options.Value.Jwt.Issuer);
        var account = Uri.EscapeDataString(user.Email ?? user.UserName ?? user.Id.ToString());
        var uri = $"otpauth://totp/{issuer}:{account}?secret={key}&issuer={issuer}&digits=6";
        uri += $"&algorithm={Uri.EscapeDataString(options.Value.TwoFactor.TotpHashMode.ToUpperInvariant())}";
        uri += $"&period={Math.Max(1, options.Value.TwoFactor.TotpStepSeconds)}";
        return new TwoFactorSetupDto(key ?? string.Empty, uri);
    }

    private async Task CompleteTwoFactorEnrollmentStateAsync(
        FoundationUser user,
        bool markRequired,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        if (markRequired && !user.TwoFactorRequired)
        {
            user.TwoFactorRequired = true;
            user.TwoFactorRequiredAtUtc = now;
        }

        user.TwoFactorEnrollmentCompletedAtUtc = now;
        user.UpdatedAtUtc = now;
        ThrowIdentityResultAsProblem(await userManager.SetTwoFactorEnabledAsync(user, true));
        ThrowIdentityResultAsProblem(await userManager.UpdateSecurityStampAsync(user));
        ThrowIdentityResultAsProblem(await userManager.UpdateAsync(user));

        await WriteAuditAsync(
            TwoFactorEnrollmentCompletedEventType,
            "User",
            user.Id.ToString(),
            user.UserName ?? user.Email,
            new
            {
                user.TwoFactorRequired,
                user.TwoFactorRequiredAtUtc,
                user.TwoFactorEnrollmentCompletedAtUtc
            },
            cancellationToken);
    }

    private async Task<FoundationUser?> FindUserAsync(string userNameOrEmail, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userNameOrEmail))
        {
            return null;
        }

        var normalized = userNameOrEmail.Trim().ToUpperInvariant();
        return await db.Users.FirstOrDefaultAsync(
            user => user.NormalizedUserName == normalized || user.NormalizedEmail == normalized,
            cancellationToken);
    }

    private async Task<FoundationUser> GetRequiredCurrentUserAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is null)
        {
            throw new UnauthorizedAccessException("Authentication is required.");
        }

        var user = await userManager.FindByIdAsync(currentUser.UserId.Value.ToString());
        if (user is null || !await CanSignInAsync(user))
        {
            throw new UnauthorizedAccessException("Authentication is required.");
        }

        return user;
    }

    private Task<bool> CanSignInAsync(FoundationUser user) =>
        Task.FromResult(user.IsActive && !user.IsDeleted && user.EmailChangePendingAtUtc is null);

    private bool IsPasswordResetEligible(FoundationUser user) =>
        user.IsActive &&
        !user.IsDeleted &&
        user.EmailChangePendingAtUtc is null &&
        !string.IsNullOrWhiteSpace(user.PasswordHash);

    private static bool IsPendingInvitation(FoundationUser user) =>
        !user.IsDeleted &&
        !user.IsActive &&
        !user.EmailConfirmed &&
        user.InvitationAcceptedAtUtc is null &&
        user.ActivationRevokedAtUtc is null &&
        string.IsNullOrEmpty(user.PasswordHash) &&
        (user.InvitationSentAtUtc is not null || user.ActivationExpiresAtUtc is not null);

    private async Task ThrowIfAuthAbuseBlockedAsync(
        string? userKey,
        FoundationAuthAbusePhase phase,
        bool knownUser,
        CancellationToken cancellationToken)
    {
        var decision = authAbuseGuard.Check(executionContext.RemoteIpAddress, userKey, phase);
        await authAbuseEvidenceService.ObserveBlockedAsync(
            new FoundationAuthAbuseEvidenceObservation(
                executionContext.RemoteIpAddress,
                userKey,
                phase,
                knownUser,
                decision),
            cancellationToken);
        ThrowIfBlocked(decision);
    }

    private async Task RecordAuthAbuseFailureAsync(
        string? userKey,
        FoundationAuthAbusePhase phase,
        bool knownUser,
        CancellationToken cancellationToken)
    {
        var decision = authAbuseGuard.RecordFailure(
            executionContext.RemoteIpAddress,
            userKey,
            phase,
            knownUser);
        await authAbuseEvidenceService.ObserveFailureAsync(
            new FoundationAuthAbuseEvidenceObservation(
                executionContext.RemoteIpAddress,
                userKey,
                phase,
                knownUser,
                decision),
            cancellationToken);
    }

    private Task RecordAuthAbuseSuccessAsync(
        string? userKey,
        FoundationAuthAbusePhase phase,
        bool knownUser,
        CancellationToken cancellationToken)
    {
        authAbuseGuard.RecordSuccess(executionContext.RemoteIpAddress, userKey, phase);
        return authAbuseEvidenceService.ObserveSuccessAsync(
            new FoundationAuthAbuseEvidenceObservation(
                executionContext.RemoteIpAddress,
                userKey,
                phase,
                knownUser),
            cancellationToken);
    }

    private Task RecordActivationFailureAsync(
        string? userKey,
        bool knownUser,
        CancellationToken cancellationToken) =>
        RecordAuthAbuseFailureAsync(
            userKey,
            FoundationAuthAbusePhase.AccountActivation,
            knownUser,
            cancellationToken);

    private Task<bool> IsAdminUserAsync(Guid userId, CancellationToken cancellationToken) =>
        RequiresStrongerPasswordPolicyAsync(userId, cancellationToken);

    private async Task<bool> RequiresStrongerPasswordPolicyAsync(Guid userId, CancellationToken cancellationToken)
    {
        var roleNames = await db.UserRoles.AsNoTracking()
            .Where(userRole => userRole.UserId == userId)
            .Join(
                db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsDeleted),
                userRole => userRole.RoleId,
                role => role.Id,
                (_, role) => role.Name ?? role.NormalizedName ?? string.Empty)
            .ToListAsync(cancellationToken);

        return FoundationPasswordPolicy.RequiresStrongerPolicy(roleNames, options.Value.Password);
    }

    private async Task<PasswordPolicyDto> ResolvePasswordPolicyAsync(Guid userId, CancellationToken cancellationToken) =>
        FoundationPasswordPolicy.Describe(
            await RequiresStrongerPasswordPolicyAsync(userId, cancellationToken),
            options.Value.Password);

    private async Task<bool> RequiresPasswordChangeAsync(FoundationUser user, CancellationToken cancellationToken) =>
        user.PasswordChangeRequired ||
        (user.PasswordPolicyConfirmedAtUtc is null &&
         await RequiresStrongerPasswordPolicyAsync(user.Id, cancellationToken));

    private async Task<LoginResultDto> CreateForcedPasswordChangeResultAsync(
        FoundationUser user,
        CancellationToken cancellationToken)
    {
        var sessionId = passwordChangeSessions.Create(
            user.Id,
            options.Value.Password.ForcedChangeSessionLifetimeMinutes);
        return new LoginResultDto(
            false,
            null,
            null,
            "A password change is required before you can continue.",
            RequiresPasswordChange: true,
            PasswordChangeSessionId: sessionId,
            PasswordPolicy: await ResolvePasswordPolicyAsync(user.Id, cancellationToken));
    }

    private async Task MarkPasswordPolicyConfirmedAsync(FoundationUser user, CancellationToken cancellationToken)
    {
        user.PasswordChangeRequired = false;
        user.PasswordPolicyConfirmedAtUtc = DateTime.UtcNow;
        user.NormalAccessTokenVersion = NewNormalAccessTokenVersion();
        await Task.CompletedTask;
    }

    private async Task<FoundationUser> ResolveResetProofUserAsync(
        PublicPasswordPolicyRequestDto request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            throw InvalidResetTokenProblem();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !IsPasswordResetEligible(user))
        {
            throw InvalidResetTokenProblem();
        }

        var proofValid = await userManager.VerifyUserTokenAsync(
            user,
            TokenOptions.DefaultProvider,
            "ResetPassword",
            NormalizeResetToken(request.Proof));
        if (!proofValid)
        {
            throw InvalidResetTokenProblem();
        }

        return user;
    }

    private async Task<FoundationUser> ResolveActivationProofUserAsync(
        PublicPasswordPolicyRequestDto request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            throw InvalidActivationProblem();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null ||
            !IsPendingInvitation(user) ||
            user.ActivationExpiresAtUtc is null ||
            user.ActivationExpiresAtUtc <= DateTime.UtcNow)
        {
            throw InvalidActivationProblem();
        }

        var proofValid = await userManager.VerifyUserTokenAsync(
            user,
            FoundationActivationTokenProvider.ProviderName,
            ActivationTokenPurpose,
            NormalizeActivationValue(request.Proof));
        if (!proofValid)
        {
            throw InvalidActivationProblem();
        }

        return user;
    }

    private string BuildResetUrl(
        ForgotPasswordRequestDto request,
        FoundationUser user,
        string token)
    {
        var baseUri = ResolvePublicBaseUri(request);
        var path = ResolveResetPath(request.ReturnPath);
        var resetUri = new Uri(baseUri, path);
        var querySeparator = string.IsNullOrEmpty(resetUri.Query) ? "?" : "&";
        var query =
            $"userId={Uri.EscapeDataString(user.Id.ToString())}" +
            $"&token={Uri.EscapeDataString(token)}";

        return resetUri + querySeparator + query;
    }

    private string BuildTwoFactorResetUrl(
        RequestTwoFactorResetRequestDto request,
        FoundationUser user,
        string resetValue)
    {
        var baseUri = ResolvePublicBaseUri(
            options.Value.PasswordRecovery.PublicBaseUrl,
            request.PublicBaseUrl,
            options.Value.PasswordRecovery.AllowRequestPublicBaseUrl,
            options.Value.PasswordRecovery.AllowRequestDerivedPublicBaseUrl);
        var path = ResolveResetPath(
            request.ReturnPath,
            "/reset-authenticator",
            options.Value.PasswordRecovery.AllowRequestReturnPath);
        var resetUri = new Uri(baseUri, path);
        var querySeparator = string.IsNullOrEmpty(resetUri.Query) ? "?" : "&";
        var query =
            $"userId={Uri.EscapeDataString(user.Id.ToString())}" +
            $"&resetValue={Uri.EscapeDataString(resetValue)}";

        return resetUri + querySeparator + query;
    }

    private Uri ResolvePublicBaseUri(ForgotPasswordRequestDto request)
    {
        return ResolvePublicBaseUri(
            options.Value.PasswordRecovery.PublicBaseUrl,
            request.PublicBaseUrl,
            options.Value.PasswordRecovery.AllowRequestPublicBaseUrl,
            options.Value.PasswordRecovery.AllowRequestDerivedPublicBaseUrl);
    }

    private Uri ResolvePublicBaseUri(
        string? configuredPublicBaseUrl,
        string? requestedPublicBaseUrl,
        bool allowRequestPublicBaseUrl,
        bool allowRequestDerivedPublicBaseUrl)
    {
        var candidates = new List<string?>();
        candidates.Add(configuredPublicBaseUrl);
        if (allowRequestPublicBaseUrl)
        {
            candidates.Add(requestedPublicBaseUrl);
        }

        if (allowRequestDerivedPublicBaseUrl)
        {
            var httpRequest = httpContextAccessor.HttpContext?.Request;
            if (httpRequest?.Host.HasValue == true)
            {
                candidates.Add($"{httpRequest.Scheme}://{httpRequest.Host.Value}");
            }
        }

        foreach (var candidate in candidates)
        {
            var uri = TryCreateSafePublicBaseUri(candidate);
            if (uri is not null)
            {
                return uri;
            }
        }

        throw new InvalidOperationException(
            "A safe public base URL is required for Foundation password reset delivery.");
    }

    private Uri? TryCreateSafePublicBaseUri(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            !string.IsNullOrWhiteSpace(uri.UserInfo) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return null;
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !IsDevelopmentOrTestEnvironment())
        {
            return null;
        }

        var builder = new UriBuilder(uri)
        {
            Path = "/",
            Query = string.Empty,
            Fragment = string.Empty
        };

        return builder.Uri;
    }

    private string ResolveResetPath(string? requestedReturnPath)
    {
        if (options.Value.PasswordRecovery.AllowRequestReturnPath &&
            IsSafeRelativePath(requestedReturnPath))
        {
            return requestedReturnPath!.Trim();
        }

        return IsSafeRelativePath(options.Value.PasswordRecovery.PublicResetPasswordPath)
            ? options.Value.PasswordRecovery.PublicResetPasswordPath.Trim()
            : "/reset-password";
    }

    private static string ResolveResetPath(
        string? requestedReturnPath,
        string fallbackPath,
        bool allowRequestReturnPath)
    {
        if (allowRequestReturnPath &&
            IsSafeRelativePath(requestedReturnPath))
        {
            return requestedReturnPath!.Trim();
        }

        return IsSafeRelativePath(fallbackPath)
            ? fallbackPath.Trim()
            : "/reset-authenticator";
    }

    private static bool IsSafeRelativePath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var path = value.Trim();
        return path.StartsWith("/", StringComparison.Ordinal) &&
               !path.StartsWith("//", StringComparison.Ordinal) &&
               !path.Contains('\\', StringComparison.Ordinal) &&
               !path.Contains("://", StringComparison.Ordinal) &&
               !path.Contains("?", StringComparison.Ordinal) &&
               !path.Contains("#", StringComparison.Ordinal) &&
               path.All(character => !char.IsControl(character));
    }

    private bool IsDevelopmentOrTestEnvironment() =>
        environment.IsDevelopment() ||
        environment.EnvironmentName.Equals("Test", StringComparison.OrdinalIgnoreCase);

    private void EnsurePasswordRecoveryEnabled()
    {
        if (options.Value.PasswordRecovery.Enabled)
        {
            return;
        }

        throw new FoundationProblemException(
            StatusCodes.Status404NotFound,
            "Password recovery disabled",
            "Password recovery is not enabled.",
            "https://foundation.dotnet/problems/password-recovery-disabled");
    }

    private void EnsureActivationEnabled()
    {
        if (options.Value.Activation.Enabled)
        {
            return;
        }

        throw new FoundationProblemException(
            StatusCodes.Status404NotFound,
            "Account activation disabled",
            "Account activation is not enabled.",
            "https://foundation.dotnet/problems/account-activation-disabled");
    }

    private static string NormalizeResetToken(string? token) =>
        string.IsNullOrWhiteSpace(token)
            ? string.Empty
            : Uri.UnescapeDataString(token.Trim());

    private static string NormalizeActivationValue(string? token) =>
        string.IsNullOrWhiteSpace(token)
            ? string.Empty
            : Uri.UnescapeDataString(token.Trim());

    private static string CreateTwoFactorResetSetupFingerprint(string userId, string resetValue)
    {
        var normalizedContext = $"{userId.Trim().ToUpperInvariant()}\n{NormalizeResetToken(resetValue)}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedContext)));
    }

    private static ForgotPasswordResultDto GenericForgotPasswordResult() =>
        new(true, GenericForgotPasswordMessage);

    private static RequestTwoFactorResetResultDto GenericTwoFactorResetRequestResult() =>
        new(true, GenericTwoFactorResetRequestMessage);

    private static FoundationProblemException InvalidResetTokenProblem() =>
        new(
            StatusCodes.Status400BadRequest,
            "Invalid password reset token",
            "The password reset token is invalid or expired.",
            "https://foundation.dotnet/problems/invalid-password-reset-token");

    private static FoundationProblemException InvalidTwoFactorResetProblem() =>
        new(
            StatusCodes.Status400BadRequest,
            "Invalid two-factor reset",
            "The two-factor reset link is invalid or expired.",
            "https://foundation.dotnet/problems/invalid-two-factor-reset");

    internal static void ThrowTwoFactorResetSetupResultAsProblem(IdentityResult result)
    {
        if (!result.Succeeded && result.Errors.Any(error =>
                string.Equals(error.Code, "ConcurrencyFailure", StringComparison.OrdinalIgnoreCase)))
        {
            throw new FoundationProblemException(
                StatusCodes.Status409Conflict,
                "Authenticator reset already started",
                "This authenticator reset link is already being used. Continue in the first reset page or request a new link.",
                "https://foundation.dotnet/problems/two-factor-reset-already-started");
        }

        ThrowIdentityResultAsProblem(result);
    }

    private static FoundationProblemException InvalidActivationProblem() =>
        new(
            StatusCodes.Status400BadRequest,
            "Invalid account activation value",
            "The account activation value is invalid or expired.",
            "https://foundation.dotnet/problems/invalid-account-activation-value");

    private static void ThrowIdentityResultAsProblem(IdentityResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        var errors = result.Errors
            .Select(error => error.Description)
            .Where(description => !string.IsNullOrWhiteSpace(description))
            .ToArray();

        throw new FoundationProblemException(
            StatusCodes.Status400BadRequest,
            "Validation failed",
            errors.Length == 0
                ? "The request contains invalid identity data."
                : string.Join("; ", errors),
            "https://foundation.dotnet/problems/validation-error",
            new Dictionary<string, object?>
            {
                ["errors"] = errors
            });
    }

    private async Task<FoundationUser> GetValidTwoFactorResetUserAsync(
        string userIdValue,
        string resetValue,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(userIdValue, out var userId))
        {
            throw InvalidTwoFactorResetProblem();
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !await CanSignInAsync(user) || !user.TwoFactorEnabled)
        {
            throw InvalidTwoFactorResetProblem();
        }

        var valid = await userManager.VerifyUserTokenAsync(
            user,
            TokenOptions.DefaultProvider,
            TwoFactorResetTokenPurpose,
            NormalizeResetToken(resetValue));
        if (!valid)
        {
            throw InvalidTwoFactorResetProblem();
        }

        return user;
    }

    private Task WriteAuditAsync(
        string eventType,
        string targetType,
        string? targetId,
        string? targetDisplayName,
        object? metadata,
        CancellationToken cancellationToken) =>
        auditWriter.WriteAsync(
            new FoundationIdentityAuditEventWriteModel
            {
                EventType = eventType,
                Outcome = "Success",
                TargetType = targetType,
                TargetId = targetId,
                TargetDisplayName = targetDisplayName,
                MetadataJson = metadata is null
                    ? null
                    : JsonSerializer.Serialize(metadata, AuditMetadataJsonOptions)
            },
            cancellationToken);

    private Task WriteLoginSucceededAsync(
        FoundationUser user,
        string authFlow,
        CancellationToken cancellationToken) =>
        auditWriter.WriteAsync(
            new FoundationIdentityAuditEventWriteModel
            {
                EventType = LoginSucceededEventType,
                Outcome = "Success",
                EventFamily = AuthenticationEventFamily,
                KnownUser = true,
                AuthPhase = "complete",
                AuthFlow = authFlow,
                TargetType = UserTargetType,
                TargetId = user.Id.ToString(),
                TargetDisplayName = GetAuditDisplayName(user),
                TargetUserId = user.Id,
                CompanyId = user.DefaultCompanyId,
                MetadataJson = SerializeAuditMetadata(new
                {
                    KnownUser = true,
                    AuthPhase = "complete",
                    AuthFlow = authFlow
                })
            },
            cancellationToken);

    private Task WriteLoginFailedAsync(
        FoundationUser? user,
        bool knownUser,
        string failureReasonBucket,
        string authPhase,
        string authFlow,
        CancellationToken cancellationToken)
    {
        var canLinkUser = knownUser && user is not null;
        return auditWriter.WriteAsync(
            new FoundationIdentityAuditEventWriteModel
            {
                EventType = LoginFailedEventType,
                Outcome = "Failure",
                EventFamily = AuthenticationEventFamily,
                KnownUser = canLinkUser,
                FailureReasonBucket = failureReasonBucket,
                AuthPhase = authPhase,
                AuthFlow = authFlow,
                TargetType = canLinkUser ? UserTargetType : AuthenticationAttemptTargetType,
                TargetId = canLinkUser ? user!.Id.ToString() : null,
                TargetDisplayName = canLinkUser ? GetAuditDisplayName(user!) : null,
                TargetUserId = canLinkUser ? user!.Id : null,
                CompanyId = canLinkUser ? user!.DefaultCompanyId : null,
                ReasonCode = failureReasonBucket,
                MetadataJson = SerializeAuditMetadata(new
                {
                    KnownUser = canLinkUser,
                    FailureReasonBucket = failureReasonBucket,
                    AuthPhase = authPhase,
                    AuthFlow = authFlow
                })
            },
            cancellationToken);
    }

    private Task WriteLoginBlockedLockedAsync(
        FoundationUser user,
        CancellationToken cancellationToken) =>
        auditWriter.WriteAsync(
            new FoundationIdentityAuditEventWriteModel
            {
                EventType = LoginBlockedLockedEventType,
                Outcome = "Blocked",
                EventFamily = LockoutEventFamily,
                KnownUser = true,
                FailureReasonBucket = "locked",
                AuthPhase = "password",
                AuthFlow = "password",
                TargetType = UserTargetType,
                TargetId = user.Id.ToString(),
                TargetDisplayName = GetAuditDisplayName(user),
                TargetUserId = user.Id,
                CompanyId = user.DefaultCompanyId,
                ReasonCode = "locked",
                MetadataJson = SerializeAuditMetadata(new
                {
                    KnownUser = true,
                    FailureReasonBucket = "locked",
                    AuthPhase = "password",
                    AuthFlow = "password"
                })
            },
            cancellationToken);

    private async Task WriteAccountLockedAsync(
        FoundationUser user,
        CancellationToken cancellationToken)
    {
        var lockoutEnd = await userManager.GetLockoutEndDateAsync(user);
        var accessFailedCount = await userManager.GetAccessFailedCountAsync(user);
        await auditWriter.WriteAsync(
            new FoundationIdentityAuditEventWriteModel
            {
                EventType = AccountLockedEventType,
                Outcome = "Locked",
                EventFamily = LockoutEventFamily,
                KnownUser = true,
                FailureReasonBucket = "tooManyFailedAttempts",
                AuthPhase = "password",
                AuthFlow = "password",
                TargetType = UserTargetType,
                TargetId = user.Id.ToString(),
                TargetDisplayName = GetAuditDisplayName(user),
                TargetUserId = user.Id,
                CompanyId = user.DefaultCompanyId,
                ReasonCode = "tooManyFailedAttempts",
                MetadataJson = SerializeAuditMetadata(new
                {
                    KnownUser = true,
                    FailureReasonBucket = "tooManyFailedAttempts",
                    AuthPhase = "password",
                    AuthFlow = "password",
                    LockoutEndUtc = lockoutEnd?.UtcDateTime,
                    AccessFailedCount = accessFailedCount
                })
            },
            cancellationToken);
    }

    private Task WriteTwoFactorFailedAsync(
        FoundationUser? user,
        bool knownUser,
        string failureReasonBucket,
        string authFlow,
        CancellationToken cancellationToken)
    {
        var canLinkUser = knownUser && user is not null;
        return auditWriter.WriteAsync(
            new FoundationIdentityAuditEventWriteModel
            {
                EventType = TwoFactorFailedEventType,
                Outcome = "Failure",
                EventFamily = AuthenticationEventFamily,
                KnownUser = canLinkUser,
                FailureReasonBucket = failureReasonBucket,
                AuthPhase = "twoFactor",
                AuthFlow = authFlow,
                TargetType = canLinkUser ? UserTargetType : AuthenticationAttemptTargetType,
                TargetId = canLinkUser ? user!.Id.ToString() : null,
                TargetDisplayName = canLinkUser ? GetAuditDisplayName(user!) : null,
                TargetUserId = canLinkUser ? user!.Id : null,
                CompanyId = canLinkUser ? user!.DefaultCompanyId : null,
                ReasonCode = failureReasonBucket,
                MetadataJson = SerializeAuditMetadata(new
                {
                    KnownUser = canLinkUser,
                    FailureReasonBucket = failureReasonBucket,
                    AuthPhase = "twoFactor",
                    AuthFlow = authFlow
                })
            },
            cancellationToken);
    }

    private static string? GetAuditDisplayName(FoundationUser user) =>
        user.UserName ?? user.Email;

    private static string SerializeAuditMetadata(object metadata) =>
        JsonSerializer.Serialize(metadata, AuditMetadataJsonOptions);

    private bool RequiresTwoFactorVerification(FoundationUser user) =>
        IsTwoFactorEnrolledForUser(user);

    private bool IsTwoFactorEnrolledForUser(FoundationUser user) =>
        user.TwoFactorEnabled && !IsSeedAdminTwoFactorBypassed(user);

    private bool RequiresTwoFactorEnrollment(FoundationUser user) =>
        !user.TwoFactorEnabled && IsTwoFactorRequiredForUser(user);

    private bool IsTwoFactorRequiredForUser(FoundationUser user) =>
        (user.TwoFactorRequired || options.Value.TwoFactor.RequireTwoFactorForUsers) &&
        !IsSeedAdminTwoFactorBypassed(user);

    private bool CanCurrentUserStartTwoFactorSetup(FoundationUser user) =>
        RequiresTwoFactorEnrollment(user) ||
        (!user.TwoFactorEnabled &&
         options.Value.TwoFactor.AllowOptionalCurrentUserSetup &&
         !IsSeedAdminTwoFactorBypassed(user));

    private void EnsureCanStartCurrentUserTwoFactorSetup(FoundationUser user)
    {
        if (CanCurrentUserStartTwoFactorSetup(user))
        {
            return;
        }

        var detail = IsTwoFactorEnrolledForUser(user)
            ? "Authenticator setup is already complete. Use reset authenticator to re-enroll."
            : "Authenticator setup is not available for this account.";

        throw new FoundationProblemException(
            StatusCodes.Status409Conflict,
            "Two-factor setup unavailable",
            detail,
            "https://foundation.dotnet/problems/two-factor-setup-unavailable");
    }

    private bool IsSeedAdminTwoFactorBypassed(FoundationUser user) =>
        options.Value.TwoFactor.BypassForSeedAdmin &&
        string.Equals(user.UserName, options.Value.Seed.AdminUserName, StringComparison.OrdinalIgnoreCase);

    private int ResolveEnrollmentSessionLifetimeSeconds() =>
        Math.Max(1, options.Value.TwoFactor.EnrollmentSessionLifetimeSeconds);

    private int ResolveVerificationCountdownSeconds() =>
        Math.Max(1, options.Value.TwoFactor.VerificationCountdownSeconds);

    private static string NormalizeTwoFactorCode(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : value.Replace(" ", string.Empty, StringComparison.Ordinal);

    private bool IsDevelopmentBypassAllowed()
    {
        if (!options.Value.TwoFactor.AllowDevelopmentBypass)
        {
            return false;
        }

        return environment.IsDevelopment() ||
               environment.IsStaging() ||
               environment.EnvironmentName.Equals("Test", StringComparison.OrdinalIgnoreCase) ||
               options.Value.TwoFactor.AllowProductionBypass;
    }

    private static string? NormalizeUserKey(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    private static string NewNormalAccessTokenVersion() => Guid.NewGuid().ToString("N");

    private static void ThrowIfBlocked(FoundationAuthAbuseDecision decision)
    {
        if (!decision.IsBlocked)
        {
            return;
        }

        throw new FoundationProblemException(
            StatusCodes.Status429TooManyRequests,
            "Too many authentication attempts",
            "Too many authentication attempts. Try again later.",
            "https://foundation.dotnet/problems/auth-abuse-throttled",
            new Dictionary<string, object?>
            {
                ["retryAfterSeconds"] = decision.RetryAfterSeconds
            });
    }
}

public sealed partial class FoundationJwtTokenService(
    FoundationDbContext db,
    UserManager<FoundationUser> userManager,
    IOptions<FoundationIdentityOptions> options,
    ILogger<FoundationJwtTokenService> logger,
    IHttpContextAccessor httpContextAccessor,
    IFoundationImpersonationHostPolicy impersonationHostPolicy,
    FoundationPasswordChangeGate? passwordChangeGate = null,
    IFoundationImpersonationLifecycleNotifier? impersonationLifecycleNotifier = null,
    IFoundationClientGrantPolicy? clientGrantPolicy = null,
    TimeProvider? timeProvider = null)
{
    // EF's in-memory test provider does not support conditional ExecuteUpdate.
    // Keep its fallback bounded: production relational stores use the compare-
    // and-set below, which is also safe across application instances.
    private static readonly SemaphoreSlim NonRelationalSessionExtensionGate = new(1, 1);

    public const string NormalAccessTokenVersionClaimType = "foundation_normal_access_version";
    public const string SessionIdClaimType = "foundation_session_id";
    public const string SessionExpiresAtClaimType = "foundation_session_expires_at";
    public const string LogoutReason = "Logout";
    public const string ReplacedReason = "Replaced";
    public const string ExpiredReason = "Expired";
    public const string ReuseDetectedReason = "RefreshTokenReuseDetected";
    public const string ReuseCascadeRevokedReason = "ReuseCascadeRevoked";
    public const string AdminRevokedReason = "AdminRevoked";
    public const string PasswordResetReason = "PasswordReset";
    public const string PasswordChangedReason = "PasswordChanged";
    public const string AccountActivationReason = "AccountActivation";
    public const string TwoFactorResetReason = "TwoFactorReset";
    public const string PasswordChangeRequiredReason = "PasswordChangeRequired";
    public const string ImpersonationStartedReason = "ImpersonationStarted";
    public const string ImpersonationReturnedReason = "ImpersonationReturned";

    public Task<TokenResultDto> IssueAsync(
        FoundationUser user, string? remoteIpAddress, string? userAgent,
        CancellationToken cancellationToken = default) =>
        IssueForPurposeAsync(user, FoundationTokenPurposes.Interactive, remoteIpAddress, userAgent, cancellationToken);

    public async Task<TokenResultDto> IssueImpersonatedAsync(
        FoundationUser effectiveUser,
        FoundationImpersonationSession impersonation,
        string? remoteIpAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        await RequireCurrentIssuableIdentityAsync(effectiveUser, cancellationToken);
        var now = UtcNow;
        if (impersonation.EndedAtUtc is not null || impersonation.AbsoluteExpiresAtUtc <= now)
        {
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
        }

        var roles = await userManager.GetRolesAsync(effectiveUser);
        var sessionExpires = MinExpiry(
            now.AddMinutes(ResolveSessionLifetimeMinutes(roles)),
            impersonation.AbsoluteExpiresAtUtc);
        var accessExpires = MinExpiry(
            now.AddMinutes(Math.Max(1, options.Value.Jwt.AccessTokenLifetimeMinutes)),
            sessionExpires);
        var refreshToken = CreateRefreshToken();
        var session = new FoundationRefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = effectiveUser.Id,
            TokenHash = HashToken(refreshToken),
            CreatedAtUtc = now,
            ExpiresAtUtc = sessionExpires,
            CreatedByIp = remoteIpAddress,
            UserAgent = userAgent,
            ImpersonationSessionId = impersonation.Id
        };
        session.GrantRootId = session.Id;
        db.RefreshTokens.Add(session);
        impersonation.EffectiveSessionId = session.Id;
        await db.SaveChangesAsync(cancellationToken);

        var accessToken = await CreateAccessTokenAsync(
            effectiveUser,
            session.Id,
            accessExpires,
            sessionExpires,
            cancellationToken,
            impersonation);
        return new TokenResultDto(accessToken, refreshToken, accessExpires, sessionExpires, SessionExpiresAtUtc: sessionExpires);
    }

    public Task<TokenResultDto> RefreshAsync(
        string refreshToken, string? remoteIpAddress, string? userAgent,
        CancellationToken cancellationToken = default) =>
        RefreshForPurposeAsync(refreshToken, FoundationTokenPurposes.Interactive, remoteIpAddress, userAgent, cancellationToken);

    public async Task<SessionExtensionResultDto> ExtendSessionAsync(
        Guid userId,
        Guid sessionId,
        DateTime expectedSessionExpiresAtUtc,
        string? remoteIpAddress,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var requiresNonRelationalFallback = !db.Database.IsRelational();
        if (requiresNonRelationalFallback)
        {
            await NonRelationalSessionExtensionGate.WaitAsync(cancellationToken);
        }

        try
        {
            var now = UtcNow;
            var expectedExpiry = expectedSessionExpiresAtUtc.ToUniversalTime();
            var session = await db.RefreshTokens
                .Include(item => item.User)
                .FirstOrDefaultAsync(
                    item => item.Id == sessionId && item.UserId == userId,
                    cancellationToken);

            if (session?.User is null || session.Purpose != FoundationTokenPurposes.Interactive ||
                !session.IsActive(now) || !await IsGrantFamilyCurrentAsync(session, cancellationToken) ||
                TreatStoredUtcAsUtc(session.ExpiresAtUtc) != expectedExpiry ||
                session.User.IsDeleted || session.User.EmailChangePendingAtUtc is not null ||
                !session.User.IsActive)
            {
                throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
            }

            if (passwordChangeGate is not null &&
                await passwordChangeGate.IsPasswordChangeRequiredAsync(session.User, cancellationToken))
            {
                throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
            }

            var impersonation = session.ImpersonationSessionId is null
                ? null
                : await GetValidImpersonationSessionAsync(
                    session.ImpersonationSessionId.Value,
                    userId,
                    sessionId,
                    cancellationToken);

            var roles = await userManager.GetRolesAsync(session.User);
            var sessionExpires = now.AddMinutes(ResolveSessionLifetimeMinutes(roles));
            if (impersonation is not null)
            {
                sessionExpires = MinExpiry(sessionExpires, impersonation.AbsoluteExpiresAtUtc);
            }
            if (db.Database.IsRelational())
            {
                var updated = await db.RefreshTokens
                    .Where(item => item.Id == sessionId &&
                                   item.UserId == userId &&
                                   item.RevokedAtUtc == null &&
                                   item.ExpiresAtUtc == expectedExpiry &&
                                   item.ExpiresAtUtc > now)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(item => item.ExpiresAtUtc, sessionExpires),
                        cancellationToken);
                if (updated != 1)
                {
                    throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
                }

                // ExecuteUpdate bypasses this scope's tracker. Keep its current
                // entity coherent for the access-token construction below, but do
                // not call SaveChanges again.
                session.ExpiresAtUtc = sessionExpires;
            }
            else
            {
                session.ExpiresAtUtc = sessionExpires;
                await db.SaveChangesAsync(cancellationToken);
            }

            var accessExpires = MinExpiry(
                now.AddMinutes(Math.Max(1, options.Value.Jwt.AccessTokenLifetimeMinutes)),
                sessionExpires);
            var accessToken = await CreateAccessTokenAsync(
                session.User,
                session.Id,
                accessExpires,
                sessionExpires,
                cancellationToken,
                impersonation);

            return new SessionExtensionResultDto(
                accessToken,
                accessExpires,
                sessionExpires,
                sessionExpires);
        }
        finally
        {
            if (requiresNonRelationalFallback)
            {
                NonRelationalSessionExtensionGate.Release();
            }
        }
    }

    public async Task<bool> IsSessionCurrentAsync(
        Guid userId,
        Guid sessionId,
        DateTime expectedSessionExpiresAtUtc,
        CancellationToken cancellationToken = default,
        string purpose = FoundationTokenPurposes.Interactive,
        Guid? clientCompanyId = null)
    {
        var now = UtcNow;
        var expectedExpiry = expectedSessionExpiresAtUtc.ToUniversalTime();
        var session = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == sessionId &&
                    item.UserId == userId &&
                    item.Purpose == purpose &&
                    item.RevokedAtUtc == null &&
                    item.ExpiresAtUtc > now &&
                    item.ExpiresAtUtc == expectedExpiry,
            cancellationToken);
        if (session is null || !await IsGrantFamilyCurrentAsync(session, cancellationToken))
        {
            return false;
        }

        if (purpose == FoundationTokenPurposes.Client)
        {
            if (!options.Value.Jwt.ClientGrantsEnabled) return false;
            var eligibility = clientGrantPolicy is null ? null :
                await clientGrantPolicy.ResolveAsync(userId, cancellationToken);
            return session.ImpersonationSessionId is null && clientCompanyId.HasValue &&
                session.ClientCompanyId == clientCompanyId && eligibility?.CompanyId == clientCompanyId;
        }
        if (session.ImpersonationSessionId is null)
        {
            return true;
        }

        try
        {
            await GetValidImpersonationSessionAsync(
                session.ImpersonationSessionId.Value,
                userId,
                sessionId,
                cancellationToken);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public async Task<bool> AreImpersonationClaimsCurrentAsync(
        ClaimsPrincipal principal,
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var refreshSession = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == sessionId && item.UserId == userId,
            cancellationToken);
        var claimSessionId = principal.FindFirstValue(FoundationImpersonationClaimTypes.ImpersonationSessionId);
        if (refreshSession?.ImpersonationSessionId is null)
        {
            return string.IsNullOrWhiteSpace(claimSessionId) &&
                !principal.HasClaim(claim =>
                    claim.Type == FoundationImpersonationClaimTypes.OriginalActorUserId ||
                    claim.Type == FoundationImpersonationClaimTypes.EffectiveSubjectUserId ||
                    claim.Type == FoundationImpersonationClaimTypes.ImpersonationStartedAt ||
                    claim.Type == FoundationImpersonationClaimTypes.ImpersonationAbsoluteExpiresAt ||
                    claim.Type == FoundationImpersonationClaimTypes.ImpersonationStartReason ||
                    claim.Type == FoundationImpersonationClaimTypes.ImpersonationCorrelationId);
        }

        if (!Guid.TryParse(claimSessionId, out var impersonationSessionId) ||
            impersonationSessionId != refreshSession.ImpersonationSessionId ||
            !Guid.TryParse(principal.FindFirstValue(FoundationImpersonationClaimTypes.OriginalActorUserId), out var actorUserId) ||
            !Guid.TryParse(principal.FindFirstValue(FoundationImpersonationClaimTypes.EffectiveSubjectUserId), out var effectiveUserId) ||
            effectiveUserId != userId ||
            !DateTime.TryParse(
                principal.FindFirstValue(FoundationImpersonationClaimTypes.ImpersonationStartedAt),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var startedAtUtc) ||
            !DateTime.TryParse(
                principal.FindFirstValue(FoundationImpersonationClaimTypes.ImpersonationAbsoluteExpiresAt),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var absoluteExpiresAtUtc) ||
            !string.Equals(
                principal.FindFirstValue(FoundationImpersonationClaimTypes.ImpersonationStartReason),
                FoundationImpersonationReasons.OperatorSupport,
                StringComparison.Ordinal))
        {
            return false;
        }

        var impersonation = await db.ImpersonationSessions.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == impersonationSessionId,
            cancellationToken);
        return impersonation is not null &&
            impersonation.ActorUserId == actorUserId &&
            impersonation.EffectiveUserId == effectiveUserId &&
            impersonation.EffectiveSessionId == sessionId &&
            impersonation.StartedAtUtc == startedAtUtc.ToUniversalTime() &&
            impersonation.AbsoluteExpiresAtUtc == absoluteExpiresAtUtc.ToUniversalTime() &&
            string.Equals(impersonation.StartReason, FoundationImpersonationReasons.OperatorSupport, StringComparison.Ordinal) &&
            string.Equals(
                impersonation.CorrelationId,
                principal.FindFirstValue(FoundationImpersonationClaimTypes.ImpersonationCorrelationId),
                StringComparison.Ordinal);
    }

    public Task RevokeAsync(
        string refreshToken,
        string? remoteIpAddress,
        string reason,
        CancellationToken cancellationToken = default) =>
        RevokeForPurposeAsync(refreshToken, remoteIpAddress, reason, null, cancellationToken);

    public Task RevokeClientAsync(string refreshToken, string? remoteIpAddress, string reason,
        CancellationToken cancellationToken = default) =>
        RevokeForPurposeAsync(refreshToken, remoteIpAddress, reason, FoundationTokenPurposes.Client, cancellationToken);

    private async Task RevokeForPurposeAsync(string refreshToken, string? remoteIpAddress, string reason,
        string? expectedPurpose, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = HashToken(refreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(item => item.TokenHash == hash, cancellationToken);
        if (token is null) return;
        if (expectedPurpose is not null && token.Purpose != expectedPurpose)
            throw new UnauthorizedAccessException("Invalid refresh token.");
        await MarkFamilyRevokedInCurrentUnitOfWorkAsync(token, UtcNow, cancellationToken);
        if (token.RevokedAtUtc is null)
        {
            token.RevokedAtUtc = UtcNow;
            token.RevokedByIp = remoteIpAddress;
            token.ReasonRevoked = reason;
        }
        if (token.ImpersonationSessionId is { } impersonationSessionId)
        {
            var impersonation = await db.ImpersonationSessions
                .SingleOrDefaultAsync(item => item.Id == impersonationSessionId, cancellationToken);
            if (impersonation?.EndedAtUtc is null)
            {
                impersonation!.EndedAtUtc = UtcNow;
                impersonation.EndReason = FoundationImpersonationReasons.LoggedOut;
                await NotifyEndedAsync(impersonation, cancellationToken);
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<int> RevokeAllRefreshTokensForUserAsync(
        Guid userId,
        string reason,
        CancellationToken cancellationToken = default) =>
        RevokeAllRefreshTokensForUserAsync(userId, reason, null, UtcNow, cancellationToken);

    public async Task RevokeSessionInCurrentUnitOfWorkAsync(
        Guid sessionId,
        string reason,
        string? remoteIpAddress,
        CancellationToken cancellationToken = default)
    {
        var session = await db.RefreshTokens.SingleOrDefaultAsync(
            item => item.Id == sessionId,
            cancellationToken);
        if (session is null || session.RevokedAtUtc is not null)
        {
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
        }

        await MarkFamilyRevokedInCurrentUnitOfWorkAsync(session, UtcNow, cancellationToken);
        session.RevokedAtUtc = UtcNow;
        session.RevokedByIp = remoteIpAddress;
        session.ReasonRevoked = reason;
    }

    /// <summary>
    /// Marks active refresh tokens as revoked without saving. Callers which are
    /// already changing roles or permissions can include this change in their
    /// existing transaction and audit write, avoiding a partial elevation.
    /// </summary>
    public async Task<int> RevokeActiveRefreshTokensInCurrentUnitOfWorkAsync(
        Guid userId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var now = UtcNow;
        await MarkUserFamiliesRevokedInCurrentUnitOfWorkAsync(userId, now, cancellationToken);
        var activeTokens = await db.RefreshTokens
            .Where(item =>
                item.UserId == userId &&
                item.RevokedAtUtc == null &&
                item.ExpiresAtUtc > now)
            .ToListAsync(cancellationToken);

        foreach (var activeToken in activeTokens)
        {
            activeToken.RevokedAtUtc = now;
            activeToken.ReasonRevoked = reason;
        }

        await EndActiveImpersonationsForUserInCurrentUnitOfWorkAsync(
            userId,
            reason,
            now,
            cancellationToken);

        return activeTokens.Count;
    }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private async Task<int> RevokeAllRefreshTokensForUserAsync(
        Guid userId,
        string reason,
        string? remoteIpAddress,
        DateTime now,
        CancellationToken cancellationToken)
    {
        await MarkUserFamiliesRevokedInCurrentUnitOfWorkAsync(userId, now, cancellationToken);
        var activeTokens = await db.RefreshTokens
            .Where(item =>
                item.UserId == userId &&
                item.RevokedAtUtc == null &&
                item.ExpiresAtUtc > now)
            .ToListAsync(cancellationToken);

        foreach (var activeToken in activeTokens)
        {
            activeToken.RevokedAtUtc = now;
            activeToken.RevokedByIp = remoteIpAddress;
            activeToken.ReasonRevoked = reason;
        }

        await EndActiveImpersonationsForUserInCurrentUnitOfWorkAsync(
            userId,
            reason,
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        return activeTokens.Count;
    }

    private async Task EndActiveImpersonationsForUserInCurrentUnitOfWorkAsync(
        Guid userId,
        string revocationReason,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var impersonations = await db.ImpersonationSessions
            .Where(item => item.EndedAtUtc == null &&
                           (item.ActorUserId == userId || item.EffectiveUserId == userId))
            .ToListAsync(cancellationToken);
        foreach (var impersonation in impersonations)
        {
            impersonation.EndedAtUtc = now;
            impersonation.EndReason = FoundationImpersonationReasons.SessionRevoked;
            await NotifyEndedInCurrentUnitOfWorkAsync(impersonation, cancellationToken);
            if (impersonation.EffectiveSessionId is not { } effectiveSessionId)
            {
                continue;
            }

            var effectiveSession = await db.RefreshTokens.SingleOrDefaultAsync(
                item => item.Id == effectiveSessionId,
                cancellationToken);
            if (effectiveSession?.RevokedAtUtc is null)
            {
                effectiveSession!.RevokedAtUtc = now;
                effectiveSession.ReasonRevoked = revocationReason;
            }
        }
    }

    private static bool IsReusedReplacedToken(FoundationRefreshToken token, DateTime now) =>
        token.RevokedAtUtc is not null &&
        token.ExpiresAtUtc > now &&
        string.Equals(token.ReasonRevoked, ReplacedReason, StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(token.ReplacedByTokenHash);

    private void MarkRefreshTokenReuseDetected(Guid userId, string? remoteIpAddress, string? userAgent)
    {
        httpContextAccessor.HttpContext?.Items.TryAdd(
            FoundationAuditContextItems.SecurityEventName,
            ReuseDetectedReason);

        logger.LogWarning(
            "Refresh token reuse detected for user {UserId}; active refresh tokens were cascade revoked. RemoteIp={RemoteIpAddress}; UserAgent={UserAgent}",
            userId,
            remoteIpAddress,
            userAgent);
    }

    private async Task<FoundationImpersonationSession> GetValidImpersonationSessionAsync(
        Guid impersonationSessionId,
        Guid effectiveUserId,
        Guid effectiveSessionId,
        CancellationToken cancellationToken)
    {
        var now = UtcNow;
        var session = await db.ImpersonationSessions.SingleOrDefaultAsync(
            item => item.Id == impersonationSessionId,
            cancellationToken);
        if (session is null ||
            session.EffectiveUserId != effectiveUserId ||
            session.EffectiveSessionId != effectiveSessionId ||
            session.EndedAtUtc is not null)
        {
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
        }

        if (session.AbsoluteExpiresAtUtc <= now)
        {
            await EndImpersonationSessionAsync(
                session,
                FoundationImpersonationReasons.Expired,
                FoundationJwtTokenService.ExpiredReason,
                now,
                cancellationToken);
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
        }

        var actor = await userManager.FindByIdAsync(session.ActorUserId.ToString("D"));
        var target = await userManager.FindByIdAsync(session.EffectiveUserId.ToString("D"));
        if (actor is null || target is null ||
            !await IsEligibleAccountAsync(actor, cancellationToken) ||
            !await IsEligibleAccountAsync(target, cancellationToken) ||
            !await impersonationHostPolicy.CanImpersonateAsync(
                await SnapshotAsync(actor),
                await SnapshotAsync(target),
                cancellationToken))
        {
            await EndImpersonationSessionAsync(
                session,
                FoundationImpersonationReasons.PolicyRevoked,
                FoundationImpersonationReasons.PolicyRevoked,
                now,
                cancellationToken);
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");
        }

        return session;
    }

    private async Task EndImpersonationSessionAsync(
        FoundationImpersonationSession session,
        string endReason,
        string refreshRevocationReason,
        DateTime now,
        CancellationToken cancellationToken)
    {
        session.EndedAtUtc = now;
        session.EndReason = endReason;
        await NotifyEndedAsync(session, cancellationToken);
        if (session.EffectiveSessionId is { } effectiveSessionId)
        {
            var effectiveRefresh = await db.RefreshTokens.SingleOrDefaultAsync(
                item => item.Id == effectiveSessionId,
                cancellationToken);
            if (effectiveRefresh?.RevokedAtUtc is null)
            {
                effectiveRefresh!.RevokedAtUtc = now;
                effectiveRefresh.ReasonRevoked = refreshRevocationReason;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private Task NotifyEndedAsync(
        FoundationImpersonationSession session,
        CancellationToken cancellationToken) =>
        (impersonationLifecycleNotifier ?? new DefaultFoundationImpersonationLifecycleNotifier())
            .EndedAsync(FoundationImpersonationService.ToContext(session), cancellationToken);

    private Task NotifyEndedInCurrentUnitOfWorkAsync(
        FoundationImpersonationSession session,
        CancellationToken cancellationToken) =>
        (impersonationLifecycleNotifier ?? new DefaultFoundationImpersonationLifecycleNotifier())
            .EndedInCurrentUnitOfWorkAsync(FoundationImpersonationService.ToContext(session), cancellationToken);

    private async Task<bool> IsEligibleAccountAsync(
        FoundationUser user,
        CancellationToken cancellationToken) =>
        user.IsActive &&
        !user.IsDeleted &&
        user.EmailConfirmed &&
        !(user.LockoutEnd is { } lockoutEnd && lockoutEnd > DateTimeOffset.UtcNow) &&
        (passwordChangeGate is null ||
         !await passwordChangeGate.IsPasswordChangeRequiredAsync(user, cancellationToken));

    private async Task<FoundationImpersonationPrincipalSnapshot> SnapshotAsync(FoundationUser user) =>
        new(
            user.Id,
            (await userManager.GetRolesAsync(user)).ToList(),
            user.IsActive,
            user.IsDeleted,
            user.EmailConfirmed,
            user.LockoutEnd is { } lockoutEnd && lockoutEnd > DateTimeOffset.UtcNow);

    private async Task<string> CreateAccessTokenAsync(
        FoundationUser user,
        Guid sessionId,
        DateTime expiresAtUtc,
        DateTime sessionExpiresAtUtc,
        CancellationToken cancellationToken,
        FoundationImpersonationSession? impersonation = null,
        string purpose = FoundationTokenPurposes.Interactive,
        Guid? clientCompanyId = null)
    {
        var signingKey = FoundationSecretResolver.Resolve(options.Value.Jwt.SigningKey);
        if (string.IsNullOrWhiteSpace(signingKey))
        {
            throw new InvalidOperationException("Foundation:Identity:Jwt:SigningKey must be configured.");
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var roles = await userManager.GetRolesAsync(user);
        var company = await db.UserCompanies
            .AsNoTracking()
            .Include(item => item.Company)
            .Where(item => item.UserId == user.Id && item.IsDefault)
            .Select(item => item.Company)
            .FirstOrDefaultAsync(cancellationToken);

        if (purpose == FoundationTokenPurposes.Client &&
            (clientCompanyId is null || company?.Id != clientCompanyId || impersonation is not null))
            throw new UnauthorizedAccessException("Authentication is not currently available for this account.");

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(TokenPurposeClaimType, purpose),
            new(ClaimTypes.Name, user.UserName ?? string.Empty),
            new("name", user.UserName ?? string.Empty),
            new(SessionIdClaimType, sessionId.ToString("D")),
            new(SessionExpiresAtClaimType, sessionExpiresAtUtc.ToUniversalTime().ToString("O"))
        };

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, user.Email));
            claims.Add(new Claim(JwtRegisteredClaimNames.Email, user.Email));
        }

        if (!string.IsNullOrWhiteSpace(user.NormalAccessTokenVersion))
        {
            claims.Add(new Claim(NormalAccessTokenVersionClaimType, user.NormalAccessTokenVersion));
        }

        if (impersonation is not null)
        {
            claims.Add(new Claim(
                FoundationImpersonationClaimTypes.OriginalActorUserId,
                impersonation.ActorUserId.ToString("D")));
            claims.Add(new Claim(
                FoundationImpersonationClaimTypes.EffectiveSubjectUserId,
                impersonation.EffectiveUserId.ToString("D")));
            claims.Add(new Claim(
                FoundationImpersonationClaimTypes.ImpersonationSessionId,
                impersonation.Id.ToString("D")));
            claims.Add(new Claim(
                FoundationImpersonationClaimTypes.ImpersonationStartedAt,
                impersonation.StartedAtUtc.ToUniversalTime().ToString("O")));
            claims.Add(new Claim(
                FoundationImpersonationClaimTypes.ImpersonationAbsoluteExpiresAt,
                impersonation.AbsoluteExpiresAtUtc.ToUniversalTime().ToString("O")));
            claims.Add(new Claim(
                FoundationImpersonationClaimTypes.ImpersonationStartReason,
                impersonation.StartReason));
            if (!string.IsNullOrWhiteSpace(impersonation.CorrelationId))
            {
                claims.Add(new Claim(
                    FoundationImpersonationClaimTypes.ImpersonationCorrelationId,
                    impersonation.CorrelationId));
            }
        }

        if (company is not null)
        {
            claims.Add(new Claim("company_id", company.Id.ToString()));
            claims.Add(new Claim("company_name", company.DisplayName ?? company.Name));
        }

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
            claims.Add(new Claim("role", role));
        }

        var token = new JwtSecurityToken(
            options.Value.Jwt.Issuer,
            purpose == FoundationTokenPurposes.Client ? ClientAudience(options.Value.Jwt.Audience) : options.Value.Jwt.Audience,
            claims,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string CreateRefreshToken() =>
        Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));

    private int ResolveSessionLifetimeMinutes(IEnumerable<string> roles)
    {
        var privilegedRoleNames = options.Value.Session.PrivilegedRoleNames;
        var hasPrivilegedRole = privilegedRoleNames.Count > 0 &&
                                roles.Any(role => privilegedRoleNames.Any(candidate =>
                                    !string.IsNullOrWhiteSpace(candidate) &&
                                    string.Equals(candidate, role, StringComparison.OrdinalIgnoreCase)));

        return Math.Max(
            1,
            hasPrivilegedRole
                ? options.Value.Session.PrivilegedLifetimeMinutes
                : options.Value.Session.UserLifetimeMinutes);
    }

    private static DateTime MinExpiry(DateTime first, DateTime second) =>
        first <= second ? first : second;

    /// <summary>
    /// Refresh-token timestamps are persisted as UTC SQL Server <c>datetime2</c>
    /// values. SQL Server materializes <c>datetime2</c> as <see cref="DateTimeKind.Unspecified"/>,
    /// although the stored ticks are already UTC. Preserve those ticks and restore
    /// their UTC semantics; converting them as local time would reject a valid
    /// signed session-expiry claim before the current-record compare-and-set.
    /// </summary>
    private static DateTime TreatStoredUtcAsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc
            ? value
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}

public sealed class FoundationTwoFactorSessionStore(TimeProvider? timeProvider = null)
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, Session> sessions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ResetSetupSlot> resetSetupSlots = new(StringComparer.Ordinal);

    public string CreateVerification(Guid userId, int lifetimeMinutes) =>
        Create(userId, UtcNow.AddMinutes(Math.Max(1, lifetimeMinutes)), FoundationTwoFactorSessionPurpose.Verification);

    public string CreateClientVerification(Guid userId, int lifetimeMinutes) =>
        Create(userId, UtcNow.AddMinutes(Math.Max(1, lifetimeMinutes)), FoundationTwoFactorSessionPurpose.ClientVerification);

    public string CreateEnrollment(Guid userId, int lifetimeSeconds) =>
        Create(userId, UtcNow.AddSeconds(Math.Max(1, lifetimeSeconds)), FoundationTwoFactorSessionPurpose.Enrollment);

    public string CreateResetSetup(
        Guid userId,
        int lifetimeSeconds,
        string? requestFingerprint = null,
        DateTime? resetProofExpiresAtUtc = null) =>
        Create(
            userId,
            UtcNow.AddSeconds(Math.Max(1, lifetimeSeconds)),
            FoundationTwoFactorSessionPurpose.ResetSetup,
            requestFingerprint,
            resetProofExpiresAtUtc);

    public async Task<TwoFactorResetSetupDto> GetOrCreateResetSetupAsync(
        string requestFingerprint,
        DateTime resetProofExpiresAtUtc,
        Func<Task<TwoFactorResetSetupDto>> setupFactory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestFingerprint);
        ArgumentNullException.ThrowIfNull(setupFactory);
        PruneExpiredResetSetups();

        while (true)
        {
            var slot = resetSetupSlots.GetOrAdd(requestFingerprint, _ => new ResetSetupSlot());
            Task<CachedResetSetup>? selectedTask = null;
            var retryWithCurrentSlot = false;

            lock (slot.Gate)
            {
                if (slot.Removed)
                {
                    retryWithCurrentSlot = true;
                }
                else
                {
                    ThrowIfResetSetupTerminal(slot);
                    if (slot.Cached is { } cachedSetup)
                    {
                        if (cachedSetup.SetupExpiresAtUtc > UtcNow)
                        {
                            return cachedSetup.Setup;
                        }

                        MarkResetSetupTerminal(slot, cachedSetup.ResetProofExpiresAtUtc);
                        throw TerminalTwoFactorResetProblem();
                    }

                    selectedTask = slot.InFlight;
                    if (selectedTask is null)
                    {
                        selectedTask = CreateCachedResetSetupAsync(
                            setupFactory,
                            resetProofExpiresAtUtc);
                        slot.InFlight = selectedTask;
                        slot.RemoveAfterUtc = null;
                    }
                }
            }

            if (retryWithCurrentSlot)
            {
                continue;
            }

            CachedResetSetup cached;
            try
            {
                cached = await selectedTask!;
            }
            catch
            {
                lock (slot.Gate)
                {
                    if (ReferenceEquals(slot.InFlight, selectedTask))
                    {
                        slot.InFlight = null;
                        slot.RemoveAfterUtc = UtcNow.AddSeconds(30);
                    }
                }
                throw;
            }

            lock (slot.Gate)
            {
                if (ReferenceEquals(slot.InFlight, selectedTask))
                {
                    slot.InFlight = null;
                }

                ThrowIfResetSetupTerminal(slot);
                if (cached.SetupExpiresAtUtc <= UtcNow)
                {
                    MarkResetSetupTerminal(slot, cached.ResetProofExpiresAtUtc);
                    throw TerminalTwoFactorResetProblem();
                }

                if (slot.Cached is null)
                {
                    slot.Cached = cached;
                    _ = MaintainResetSetupSlotLifetimeAsync(requestFingerprint, slot, cached);
                }
                return slot.Cached.Setup;
            }
        }
    }

    public bool TryGetVerification(string sessionId, out Guid userId) =>
        TryGet(sessionId, FoundationTwoFactorSessionPurpose.Verification, out userId);

    public bool TryConsumeVerification(string sessionId, out Guid userId) =>
        TryConsume(sessionId, FoundationTwoFactorSessionPurpose.Verification, out userId);

    public bool TryGetClientVerification(string sessionId, out Guid userId) =>
        TryGet(sessionId, FoundationTwoFactorSessionPurpose.ClientVerification, out userId);

    public bool TryConsumeClientVerification(string sessionId, out Guid userId) =>
        TryConsume(sessionId, FoundationTwoFactorSessionPurpose.ClientVerification, out userId);

    public bool TryGetEnrollment(string sessionId, out Guid userId) =>
        TryGet(sessionId, FoundationTwoFactorSessionPurpose.Enrollment, out userId);

    public bool TryGetLimitedSession(
        string? verificationSessionId,
        string? enrollmentSessionId,
        out Guid userId)
    {
        userId = default;
        var hasVerificationSession = !string.IsNullOrWhiteSpace(verificationSessionId);
        var hasEnrollmentSession = !string.IsNullOrWhiteSpace(enrollmentSessionId);
        if (hasVerificationSession == hasEnrollmentSession)
        {
            return false;
        }

        return hasVerificationSession
            ? TryGetVerification(verificationSessionId!, out userId)
            : TryGetEnrollment(enrollmentSessionId!, out userId);
    }

    public bool TryConsumeEnrollment(string sessionId, out Guid userId) =>
        TryConsume(sessionId, FoundationTwoFactorSessionPurpose.Enrollment, out userId);

    public bool TryGetResetSetup(string sessionId, out Guid userId) =>
        TryGet(sessionId, FoundationTwoFactorSessionPurpose.ResetSetup, out userId);

    public bool TryConsumeResetSetup(string sessionId, out Guid userId) =>
        TryConsume(sessionId, FoundationTwoFactorSessionPurpose.ResetSetup, out userId);

    internal (bool HasCachedSetup, bool IsTerminal) GetResetSetupState(string requestFingerprint)
    {
        if (!resetSetupSlots.TryGetValue(requestFingerprint, out var slot))
        {
            return (false, false);
        }

        lock (slot.Gate)
        {
            return (
                slot.Cached is not null,
                slot.TerminalExpiresAtUtc is { } terminalExpiry && terminalExpiry > UtcNow);
        }
    }

    private string Create(
        Guid userId,
        DateTime expiresAtUtc,
        FoundationTwoFactorSessionPurpose purpose,
        string? resetSetupFingerprint = null,
        DateTime? resetProofExpiresAtUtc = null)
    {
        var id = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        sessions[id] = new Session(
            userId,
            expiresAtUtc,
            purpose,
            resetSetupFingerprint,
            resetProofExpiresAtUtc);
        return id;
    }

    private bool TryGet(string sessionId, FoundationTwoFactorSessionPurpose purpose, out Guid userId)
    {
        userId = default;
        if (string.IsNullOrWhiteSpace(sessionId) || !sessions.TryGetValue(sessionId, out var session))
        {
            return false;
        }

        if (session.ExpiresAtUtc <= UtcNow)
        {
            sessions.TryRemove(sessionId, out _);
            return false;
        }

        if (session.Purpose != purpose)
        {
            return false;
        }

        userId = session.UserId;
        return true;
    }

    private bool TryConsume(string sessionId, FoundationTwoFactorSessionPurpose purpose, out Guid userId)
    {
        userId = default;
        if (!TryGet(sessionId, purpose, out var sessionUserId) ||
            !sessions.TryRemove(sessionId, out var session) ||
            session.UserId != sessionUserId ||
            session.Purpose != purpose ||
            session.ExpiresAtUtc <= UtcNow)
        {
            return false;
        }

        userId = sessionUserId;
        if (session.Purpose == FoundationTwoFactorSessionPurpose.ResetSetup &&
            !string.IsNullOrWhiteSpace(session.ResetSetupFingerprint))
        {
            MarkResetSetupTerminal(
                session.ResetSetupFingerprint,
                session.ResetProofExpiresAtUtc ?? UtcNow);
        }
        return true;
    }

    private void PruneExpiredResetSetups()
    {
        var now = UtcNow;
        foreach (var (fingerprint, slot) in resetSetupSlots)
        {
            var remove = false;
            lock (slot.Gate)
            {
                if (slot.Removed)
                {
                    continue;
                }

                if (slot.Cached is { } cached && cached.SetupExpiresAtUtc <= now)
                {
                    MarkResetSetupTerminal(slot, cached.ResetProofExpiresAtUtc);
                }

                if (slot.TerminalExpiresAtUtc is { } terminalExpiry && terminalExpiry <= now)
                {
                    slot.TerminalExpiresAtUtc = null;
                    slot.RemoveAfterUtc = now;
                }

                remove = slot.InFlight is null &&
                         slot.Cached is null &&
                         slot.TerminalExpiresAtUtc is null &&
                         slot.RemoveAfterUtc is { } removeAfterUtc &&
                         removeAfterUtc <= now;
                if (remove)
                {
                    slot.Removed = true;
                }
            }

            if (remove)
            {
                resetSetupSlots.TryRemove(
                    new KeyValuePair<string, ResetSetupSlot>(fingerprint, slot));
            }
        }
    }

    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    private async Task<CachedResetSetup> CreateCachedResetSetupAsync(
        Func<Task<TwoFactorResetSetupDto>> setupFactory,
        DateTime resetProofExpiresAtUtc)
    {
        var setup = await setupFactory();
        return new CachedResetSetup(
            setup,
            UtcNow.AddSeconds(Math.Max(1, setup.TwoFactorCountdownSeconds)),
            resetProofExpiresAtUtc);
    }

    private async Task MaintainResetSetupSlotLifetimeAsync(
        string requestFingerprint,
        ResetSetupSlot slot,
        CachedResetSetup cached)
    {
        var setupDelay = cached.SetupExpiresAtUtc - UtcNow;
        if (setupDelay > TimeSpan.Zero)
        {
            await Task.Delay(setupDelay, clock);
        }

        lock (slot.Gate)
        {
            if (!slot.Removed && ReferenceEquals(slot.Cached, cached))
            {
                MarkResetSetupTerminal(slot, cached.ResetProofExpiresAtUtc);
            }
        }

        _ = RemoveTerminalResetSetupSlotAfterExpiryAsync(
            requestFingerprint,
            slot,
            cached.ResetProofExpiresAtUtc);
    }

    private async Task RemoveTerminalResetSetupSlotAfterExpiryAsync(
        string requestFingerprint,
        ResetSetupSlot slot,
        DateTime resetProofExpiresAtUtc)
    {
        var proofDelay = resetProofExpiresAtUtc - UtcNow;
        if (proofDelay > TimeSpan.Zero)
        {
            await Task.Delay(proofDelay, clock);
        }

        var remove = false;
        lock (slot.Gate)
        {
            if (!slot.Removed &&
                slot.InFlight is null &&
                slot.Cached is null &&
                slot.TerminalExpiresAtUtc is { } terminalExpiry &&
                terminalExpiry <= UtcNow)
            {
                slot.TerminalExpiresAtUtc = null;
                slot.Removed = true;
                remove = true;
            }
        }

        if (remove)
        {
            resetSetupSlots.TryRemove(
                new KeyValuePair<string, ResetSetupSlot>(requestFingerprint, slot));
        }
    }

    private void MarkResetSetupTerminal(string requestFingerprint, DateTime expiresAtUtc)
    {
        while (true)
        {
            var slot = resetSetupSlots.GetOrAdd(requestFingerprint, _ => new ResetSetupSlot());
            lock (slot.Gate)
            {
                if (slot.Removed)
                {
                    continue;
                }

                MarkResetSetupTerminal(slot, expiresAtUtc);
                return;
            }
        }
    }

    private static void MarkResetSetupTerminal(ResetSetupSlot slot, DateTime expiresAtUtc)
    {
        slot.Cached = null;
        slot.TerminalExpiresAtUtc = slot.TerminalExpiresAtUtc is { } current && current >= expiresAtUtc
            ? current
            : expiresAtUtc;
        slot.RemoveAfterUtc = null;
    }

    private void ThrowIfResetSetupTerminal(ResetSetupSlot slot)
    {
        if (slot.TerminalExpiresAtUtc is { } expiresAtUtc && expiresAtUtc > UtcNow)
        {
            throw TerminalTwoFactorResetProblem();
        }
    }

    private static FoundationProblemException TerminalTwoFactorResetProblem() =>
        new(
            StatusCodes.Status400BadRequest,
            "Invalid two-factor reset",
            "The two-factor reset link is invalid or expired.",
            "https://foundation.dotnet/problems/invalid-two-factor-reset");

    private sealed record Session(
        Guid UserId,
        DateTime ExpiresAtUtc,
        FoundationTwoFactorSessionPurpose Purpose,
        string? ResetSetupFingerprint,
        DateTime? ResetProofExpiresAtUtc);

    private sealed record CachedResetSetup(
        TwoFactorResetSetupDto Setup,
        DateTime SetupExpiresAtUtc,
        DateTime ResetProofExpiresAtUtc);

    private sealed class ResetSetupSlot
    {
        public object Gate { get; } = new();
        public Task<CachedResetSetup>? InFlight { get; set; }
        public CachedResetSetup? Cached { get; set; }
        public DateTime? TerminalExpiresAtUtc { get; set; }
        public DateTime? RemoveAfterUtc { get; set; }
        public bool Removed { get; set; }
    }
}

public enum FoundationTwoFactorSessionPurpose
{
    Verification = 1,
    Enrollment = 2,
    ResetSetup = 3,
    ClientVerification = 4
}

/// <summary>
/// Holds a short-lived, opaque capability which can only complete a mandatory password
/// change. It intentionally cannot be used to obtain access or refresh tokens.
/// </summary>
public sealed class FoundationPasswordChangeSessionStore
{
    private readonly ConcurrentDictionary<string, Session> sessions = new(StringComparer.Ordinal);

    public string Create(Guid userId, int lifetimeMinutes)
    {
        var id = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
        sessions[id] = new Session(userId, DateTime.UtcNow.AddMinutes(Math.Max(1, lifetimeMinutes)));
        return id;
    }

    public bool TryConsume(string sessionId, out Guid userId)
    {
        userId = default;
        if (string.IsNullOrWhiteSpace(sessionId) ||
            !sessions.TryRemove(sessionId, out var session) ||
            session.ExpiresAtUtc <= DateTime.UtcNow)
        {
            return false;
        }

        userId = session.UserId;
        return true;
    }

    private sealed record Session(Guid UserId, DateTime ExpiresAtUtc);
}

public sealed class SqlPermissionChecker(
    FoundationDbContext db,
    ICurrentUserContext currentUser,
    FoundationPasswordChangeGate? passwordChangeGate = null) : IPermissionChecker
{
    public Task<bool> IsGrantedAsync(
        string permissionName,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is null)
        {
            return Task.FromResult(false);
        }

        return IsGrantedAsync(currentUser.UserId.Value, permissionName, cancellationToken);
    }

    public async Task<bool> IsGrantedAsync(
        Guid userId,
        string permissionName,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(permissionName))
        {
            return false;
        }

        if (passwordChangeGate is not null &&
            await passwordChangeGate.IsPasswordChangeRequiredAsync(userId, cancellationToken))
        {
            return false;
        }

        var permission = await db.Permissions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                item => item.Name == permissionName && item.IsActive && !item.IsDeleted,
                cancellationToken);

        if (permission is null)
        {
            var fallbackPermission = FoundationPermissionNames.GetCompatibilityPermission(permissionName);
            return fallbackPermission is not null &&
                   await IsGrantedAsync(userId, fallbackPermission, cancellationToken);
        }

        var user = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == userId && item.IsActive && !item.IsDeleted, cancellationToken);
        if (user is null)
        {
            return false;
        }

        var userOverride = await db.UserPermissions
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.PermissionId == permission.Id)
            .Select(item => (FoundationPermissionState?)item.State)
            .FirstOrDefaultAsync(cancellationToken);

        if (userOverride is FoundationPermissionState.Denied)
        {
            return false;
        }

        if (userOverride is FoundationPermissionState.Granted)
        {
            return true;
        }

        var roleGrant = await db.UserRoles
            .AsNoTracking()
            .Join(
                db.Roles.AsNoTracking().Where(role => role.IsActive && !role.IsDeleted),
                userRole => userRole.RoleId,
                role => role.Id,
                (userRole, role) => userRole)
            .Join(
                db.RolePermissions.AsNoTracking().Where(item => item.PermissionId == permission.Id),
                userRole => userRole.RoleId,
                rolePermission => rolePermission.RoleId,
                (userRole, rolePermission) => userRole)
            .AnyAsync(userRole => userRole.UserId == userId, cancellationToken);

        if (roleGrant)
        {
            return true;
        }

        var compatibilityPermission = FoundationPermissionNames.GetCompatibilityPermission(permissionName);
        return compatibilityPermission is not null &&
               await IsGrantedAsync(userId, compatibilityPermission, cancellationToken);
    }
}

public sealed class FoundationIdentitySeeder(
    FoundationDbContext db,
    UserManager<FoundationUser> userManager,
    RoleManager<FoundationRole> roleManager,
    IOptions<FoundationIdentityOptions> options,
    ILogger<FoundationIdentitySeeder> logger,
    Foundation.Dotnet.Application.Configuration.IFoundationHostConfigurationProvenance? hostConfiguration = null)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled || !options.Value.Seed.Enabled)
        {
            return;
        }

        var nativeAdmin = await ValidateNativeAdminSeedAsync(cancellationToken);
        var nativeOperator = await ValidateNativeOperatorSeedAsync(cancellationToken);
        var testPassword = options.Value.Seed.CreateTestUser
            ? ResolveSeedPassword("TestUserPassword", options.Value.Seed.TestUserPassword) : null;
        var now = DateTime.UtcNow;
        var company = await EnsureCompanyAsync(
            nativeAdmin?.CompanyName ?? options.Value.Seed.AdminCompanyName,
            now,
            cancellationToken);
        var adminRole = await EnsureRoleAsync("Admin", "Foundation administrator.", isSystemRole: true);
        await EnsureRoleAsync("User", "Foundation user.", isSystemRole: true);
        var operatorRole = await EnsureRoleAsync("Operator", "Foundation technical operator.", isSystemRole: true);
        await EnsurePermissionsAsync(now, cancellationToken);
        await EnsureAdminRolePermissionsAsync(adminRole.Id, now, cancellationToken);
        await EnsureOperatorRolePermissionsAsync(operatorRole.Id, now, cancellationToken);

        if (nativeAdmin is not null)
        {
            await EnsureUserAsync(
                nativeAdmin.UserName,
                nativeAdmin.Email,
                nativeAdmin.Password,
                company,
                ["Admin"],
                disableTwoFactor: options.Value.TwoFactor.BypassForSeedAdmin,
                cancellationToken);
        }
        else
        {
            logger.LogWarning("Foundation seed admin user was skipped because AdminPassword is not configured.");
        }

        if (nativeOperator is not null)
        {
            var operatorCompany = await EnsureCompanyAsync(nativeOperator.CompanyName, now, cancellationToken);
            await EnsureUserAsync(
                nativeOperator.UserName,
                nativeOperator.Email,
                nativeOperator.Password,
                operatorCompany,
                ["Operator"],
                disableTwoFactor: false,
                cancellationToken);
        }

        if (options.Value.Seed.CreateTestUser)
        {
            var testCompany = await EnsureCompanyAsync(options.Value.Seed.TestUserCompanyName, now, cancellationToken);
            if (!string.IsNullOrWhiteSpace(testPassword))
            {
                await EnsureUserAsync(
                    options.Value.Seed.TestUserName,
                    options.Value.Seed.TestUserEmail,
                    testPassword,
                    testCompany,
                    ["User"],
                    disableTwoFactor: false,
                    cancellationToken);
            }
            else
            {
                logger.LogWarning("Foundation seed test user was skipped because TestUserPassword is not configured.");
            }
        }
    }

    private async Task<NativeAdminSeed?> ValidateNativeAdminSeedAsync(CancellationToken cancellationToken)
    {
        var seed = options.Value.Seed;
        var password = ResolveSeedPassword("AdminPassword", seed.AdminPassword);
        if (string.IsNullOrWhiteSpace(password))
        {
            return null;
        }

        var userName = seed.AdminUserName?.Trim();
        var email = seed.AdminEmail?.Trim();
        var companyName = seed.AdminCompanyName?.Trim();
        if (string.IsNullOrWhiteSpace(userName) ||
            string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(companyName))
        {
            throw new InvalidOperationException(
                "Foundation native Admin seed requires configured username, email, and company fields.");
        }

        var allowedUserNameCharacters = userManager.Options.User.AllowedUserNameCharacters;
        if (userName.Length > 256 ||
            email.Length > 256 ||
            companyName.Length > 256 ||
            (!string.IsNullOrEmpty(allowedUserNameCharacters) &&
             userName.Any(character => !allowedUserNameCharacters.Contains(character, StringComparison.Ordinal))) ||
            !new EmailAddressAttribute().IsValid(email))
        {
            throw new InvalidOperationException(
                "Foundation native Admin seed identity or company fields are invalid.");
        }

        FoundationPasswordPolicy.ThrowIfInvalid(password, isAdmin: true, options.Value.Password);

        var normalizedUserName = userManager.NormalizeName(userName);
        var normalizedEmail = userManager.NormalizeEmail(email);
        var matchesOperatorIdentity = seed.CreateOperator &&
            (string.Equals(normalizedUserName, userManager.NormalizeName(seed.OperatorUserName), StringComparison.Ordinal) ||
             string.Equals(normalizedEmail, userManager.NormalizeEmail(seed.OperatorEmail), StringComparison.Ordinal));
        var matchesTestIdentity = seed.CreateTestUser &&
            (string.Equals(normalizedUserName, userManager.NormalizeName(seed.TestUserName), StringComparison.Ordinal) ||
             string.Equals(normalizedEmail, userManager.NormalizeEmail(seed.TestUserEmail), StringComparison.Ordinal));
        if (matchesOperatorIdentity || matchesTestIdentity)
        {
            throw new InvalidOperationException(
                "Foundation native Admin seed must use an identity distinct from configured sibling personas.");
        }

        var matchingUsers = await db.Users
            .IgnoreQueryFilters()
            .Where(user => user.NormalizedUserName == normalizedUserName || user.NormalizedEmail == normalizedEmail)
            .ToListAsync(cancellationToken);
        var matchingCompanies = await db.Companies
            .IgnoreQueryFilters()
            .Where(company => company.Name == companyName)
            .ToListAsync(cancellationToken);
        var normalizedAdminRoleName = roleManager.NormalizeKey("Admin");
        var matchingAdminRoles = await db.Roles
            .IgnoreQueryFilters()
            .Where(role => role.NormalizedName == normalizedAdminRoleName)
            .ToListAsync(cancellationToken);

        if (matchingCompanies.Count > 1 ||
            matchingCompanies.Any(company =>
                company.IsDeleted || !company.IsActive || company.Kind != FoundationCompanyNodeKind.Company))
        {
            throw new InvalidOperationException(
                "Foundation native Admin seed company collides with an ineligible existing company.");
        }

        if (matchingAdminRoles.Count > 1 ||
            matchingAdminRoles.Any(role => !role.IsActive || role.IsDeleted || !role.IsSystemRole))
        {
            throw new InvalidOperationException(
                "Foundation native Admin seed role collides with an ineligible existing role.");
        }

        var canonicalAdminRole = matchingAdminRoles.SingleOrDefault();

        if (matchingUsers.Count == 0)
        {
            return new NativeAdminSeed(userName, email, password, companyName);
        }

        if (matchingUsers.Count != 1)
        {
            throw NativeAdminCollision();
        }

        var existing = matchingUsers[0];
        if (!string.Equals(existing.NormalizedUserName, normalizedUserName, StringComparison.Ordinal) ||
            !string.Equals(existing.NormalizedEmail, normalizedEmail, StringComparison.Ordinal) ||
            !existing.IsActive ||
            existing.IsDeleted ||
            !existing.EmailConfirmed ||
            string.IsNullOrWhiteSpace(existing.PasswordHash) ||
            (!options.Value.TwoFactor.BypassForSeedAdmin && !existing.TwoFactorEnabled) ||
            existing.PasswordChangeRequired)
        {
            throw NativeAdminCollision();
        }

        var existingRoles = await (
                from userRole in db.UserRoles
                join role in db.Roles on userRole.RoleId equals role.Id
                where userRole.UserId == existing.Id
                select new { role.Id, role.Name, role.IsActive, role.IsDeleted })
            .ToListAsync(cancellationToken);
        if (canonicalAdminRole is null ||
            existingRoles.Count != 1 ||
            existingRoles[0].Id != canonicalAdminRole.Id ||
            !existingRoles[0].IsActive ||
            existingRoles[0].IsDeleted)
        {
            throw NativeAdminCollision();
        }

        var assignments = await db.UserCompanies
            .Where(assignment => assignment.UserId == existing.Id)
            .ToListAsync(cancellationToken);
        var existingCompany = matchingCompanies.SingleOrDefault();
        if (existingCompany is null ||
            assignments.Count != 1 ||
            assignments[0].CompanyId != existingCompany.Id ||
            !assignments[0].IsDefault ||
            existing.DefaultCompanyId != existingCompany.Id)
        {
            throw NativeAdminCollision();
        }

        return new NativeAdminSeed(userName, email, password, companyName);
    }

    private static InvalidOperationException NativeAdminCollision() =>
        new("Foundation native Admin seed collides with an existing identity that is not an eligible native Admin persona.");

    private async Task<NativeOperatorSeed?> ValidateNativeOperatorSeedAsync(CancellationToken cancellationToken)
    {
        var seed = options.Value.Seed;
        if (!seed.CreateOperator)
        {
            return null;
        }

        var userName = seed.OperatorUserName?.Trim();
        var email = seed.OperatorEmail?.Trim();
        var companyName = seed.OperatorCompanyName?.Trim();
        if (string.IsNullOrWhiteSpace(userName) ||
            string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(companyName))
        {
            throw new InvalidOperationException(
                "Foundation native Operator seed requires configured username, email, and company fields.");
        }

        if (hostConfiguration is null && !IsExternalSecretReference(seed.OperatorPassword))
        {
            throw new InvalidOperationException(
                "Foundation native Operator seed requires OperatorPassword to use an external environment-secret reference.");
        }

        var password = ResolveSeedPassword("OperatorPassword", seed.OperatorPassword);
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Foundation native Operator seed requires a configured external OperatorPassword.");
        }

        FoundationPasswordPolicy.ThrowIfInvalid(password, isAdmin: false, options.Value.Password);

        var normalizedUserName = userManager.NormalizeName(userName);
        var normalizedEmail = userManager.NormalizeEmail(email);
        var matchesAdminIdentity =
            string.Equals(normalizedUserName, userManager.NormalizeName(seed.AdminUserName), StringComparison.Ordinal) ||
            string.Equals(normalizedEmail, userManager.NormalizeEmail(seed.AdminEmail), StringComparison.Ordinal);
        var matchesTestIdentity =
            string.Equals(normalizedUserName, userManager.NormalizeName(seed.TestUserName), StringComparison.Ordinal) ||
            string.Equals(normalizedEmail, userManager.NormalizeEmail(seed.TestUserEmail), StringComparison.Ordinal);
        if (matchesAdminIdentity || matchesTestIdentity)
        {
            throw new InvalidOperationException(
                "Foundation native Operator seed must use an identity distinct from the configured Admin and test identities.");
        }

        var matchingUsers = await db.Users
            .IgnoreQueryFilters()
            .Where(user => user.NormalizedUserName == normalizedUserName || user.NormalizedEmail == normalizedEmail)
            .ToListAsync(cancellationToken);
        var matchingCompanies = await db.Companies
            .IgnoreQueryFilters()
            .Where(company => company.Name == companyName)
            .ToListAsync(cancellationToken);

        if (matchingCompanies.Count > 1 ||
            matchingCompanies.Any(company =>
                company.IsDeleted || !company.IsActive || company.Kind != FoundationCompanyNodeKind.Company))
        {
            throw new InvalidOperationException(
                "Foundation native Operator seed company collides with an ineligible existing company.");
        }

        if (matchingUsers.Count == 0)
        {
            return new NativeOperatorSeed(userName, email, password, companyName);
        }

        if (matchingUsers.Count != 1)
        {
            throw NativeOperatorCollision();
        }

        var existing = matchingUsers[0];
        if (!string.Equals(existing.NormalizedUserName, normalizedUserName, StringComparison.Ordinal) ||
            !string.Equals(existing.NormalizedEmail, normalizedEmail, StringComparison.Ordinal) ||
            !existing.IsActive ||
            existing.IsDeleted ||
            !existing.EmailConfirmed ||
            string.IsNullOrWhiteSpace(existing.PasswordHash) ||
            !existing.TwoFactorEnabled ||
            existing.PasswordChangeRequired)
        {
            throw NativeOperatorCollision();
        }

        var existingRoles = await (
                from userRole in db.UserRoles
                join role in db.Roles on userRole.RoleId equals role.Id
                where userRole.UserId == existing.Id
                select new { role.Name, role.IsActive, role.IsDeleted })
            .ToListAsync(cancellationToken);
        if (existingRoles.Count != 1 ||
            !string.Equals(existingRoles[0].Name, "Operator", StringComparison.OrdinalIgnoreCase) ||
            !existingRoles[0].IsActive ||
            existingRoles[0].IsDeleted)
        {
            throw NativeOperatorCollision();
        }

        var assignments = await db.UserCompanies
            .Where(assignment => assignment.UserId == existing.Id)
            .ToListAsync(cancellationToken);
        var existingCompany = matchingCompanies.SingleOrDefault();
        if (existingCompany is null ||
            assignments.Count != 1 ||
            assignments[0].CompanyId != existingCompany.Id ||
            !assignments[0].IsDefault)
        {
            throw NativeOperatorCollision();
        }

        if (existing.DefaultCompanyId != existingCompany.Id)
        {
            throw NativeOperatorCollision();
        }

        return new NativeOperatorSeed(userName, email, password, companyName);
    }

    private static InvalidOperationException NativeOperatorCollision() =>
        new("Foundation native Operator seed collides with an existing identity that is not an eligible native Operator persona.");

    private string? ResolveSeedPassword(string field, string? value)
    {
        if (hostConfiguration is null) return FoundationSecretResolver.Resolve(value);
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!FoundationSecretResolver.TryResolveHostValue("Foundation:Identity:Seed:" + field, value, hostConfiguration, out var password))
            throw new InvalidOperationException("Foundation seed password requires matching host configuration provenance.");
        return password;
    }

    private static bool IsExternalSecretReference(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) ||
            !trimmed.StartsWith("${", StringComparison.Ordinal) ||
            !trimmed.EndsWith('}') ||
            trimmed.Length <= 3)
        {
            return false;
        }

        var name = trimmed[2..^1];
        return (char.IsLetter(name[0]) || name[0] == '_') &&
               name.All(character => char.IsLetterOrDigit(character) || character == '_');
    }

    private async Task<FoundationCompany> EnsureCompanyAsync(
        string name,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var company = await db.Companies.FirstOrDefaultAsync(item => item.Name == name, cancellationToken);
        if (company is not null)
        {
            if (string.IsNullOrWhiteSpace(company.ConcurrencyStamp))
            {
                company.ConcurrencyStamp = Guid.NewGuid().ToString("N");
                await db.SaveChangesAsync(cancellationToken);
            }

            return company;
        }

        company = new FoundationCompany
        {
            Id = Guid.NewGuid(),
            Name = name,
            DisplayName = name,
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now
        };
        db.Companies.Add(company);
        await db.SaveChangesAsync(cancellationToken);
        return company;
    }

    private async Task<FoundationRole> EnsureRoleAsync(
        string name,
        string description,
        bool isSystemRole)
    {
        var role = await roleManager.FindByNameAsync(name);
        if (role is not null)
        {
            return role;
        }

        role = new FoundationRole
        {
            Id = Guid.NewGuid(),
            Name = name,
            Description = description,
            IsSystemRole = isSystemRole,
            CreatedAtUtc = DateTime.UtcNow
        };

        var result = await roleManager.CreateAsync(role);
        ThrowIfFailed(result, $"create role {name}");
        return role;
    }

    private async Task EnsurePermissionsAsync(DateTime now, CancellationToken cancellationToken)
    {
        foreach (var definition in FoundationPermissionNames.Defaults)
        {
            if (await db.Permissions.AnyAsync(item => item.Name == definition.Name, cancellationToken))
            {
                continue;
            }

            db.Permissions.Add(new FoundationPermission
            {
                Id = Guid.NewGuid(),
                Name = definition.Name,
                DisplayName = definition.DisplayName,
                Group = definition.Group,
                Description = definition.Description,
                IsSystemPermission = true,
                CreatedAtUtc = now
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task EnsureAdminRolePermissionsAsync(
        Guid adminRoleId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var permissionIds = await db.Permissions
            .Where(item => item.IsActive && !item.IsDeleted)
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);

        var existing = await db.RolePermissions
            .Where(item => item.RoleId == adminRoleId)
            .Select(item => item.PermissionId)
            .ToListAsync(cancellationToken);

        foreach (var permissionId in permissionIds.Except(existing))
        {
            db.RolePermissions.Add(new FoundationRolePermission
            {
                RoleId = adminRoleId,
                PermissionId = permissionId,
                CreatedAtUtc = now
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task EnsureOperatorRolePermissionsAsync(
        Guid operatorRoleId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var permissionId = await db.Permissions
            .Where(item =>
                item.Name == FoundationPermissionNames.IdentityScaleSeedManage &&
                item.IsActive &&
                !item.IsDeleted)
            .Select(item => (Guid?)item.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (permissionId is null ||
            await db.RolePermissions.AnyAsync(
                item => item.RoleId == operatorRoleId && item.PermissionId == permissionId.Value,
                cancellationToken))
        {
            return;
        }

        db.RolePermissions.Add(new FoundationRolePermission
        {
            RoleId = operatorRoleId,
            PermissionId = permissionId.Value,
            CreatedAtUtc = now
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task EnsureUserAsync(
        string userName,
        string email,
        string password,
        FoundationCompany company,
        IReadOnlyList<string> roles,
        bool disableTwoFactor,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByNameAsync(userName);
        if (user is null)
        {
            FoundationPasswordPolicy.ThrowIfInvalid(
                password,
                roles.Contains("Admin", StringComparer.OrdinalIgnoreCase),
                options.Value.Password);

            user = new FoundationUser
            {
                Id = Guid.NewGuid(),
                UserName = userName,
                Email = email,
                EmailConfirmed = true,
                DisplayName = userName,
                DefaultCompanyId = company.Id,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow,
                TwoFactorEnabled = !disableTwoFactor
            };

            var result = await userManager.CreateAsync(user, password);
            ThrowIfFailed(result, $"create user {userName}");
        }

        var userRoles = await userManager.GetRolesAsync(user);
        foreach (var role in roles.Except(userRoles, StringComparer.OrdinalIgnoreCase))
        {
            var result = await userManager.AddToRoleAsync(user, role);
            ThrowIfFailed(result, $"assign role {role} to {userName}");
        }

        if (!await db.UserCompanies.AnyAsync(
                item => item.UserId == user.Id && item.CompanyId == company.Id,
                cancellationToken))
        {
            db.UserCompanies.Add(new FoundationUserCompany
            {
                UserId = user.Id,
                CompanyId = company.Id,
                IsDefault = true,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        user.DefaultCompanyId = company.Id;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void ThrowIfFailed(IdentityResult result, string action)
    {
        if (result.Succeeded)
        {
            return;
        }

        throw new InvalidOperationException(
            $"Could not {action}: {string.Join("; ", result.Errors.Select(error => error.Description))}");
    }

    private sealed record NativeAdminSeed(
        string UserName,
        string Email,
        string Password,
        string CompanyName);

    private sealed record NativeOperatorSeed(
        string UserName,
        string Email,
        string Password,
        string CompanyName);
}

public static class FoundationSecretResolver
{
    public static bool TryResolveHostValue(string key, string? value,
        Foundation.Dotnet.Application.Configuration.IFoundationHostConfigurationProvenance provenance, out string? resolved)
    {
        resolved = null;
        if (string.IsNullOrWhiteSpace(value) || value.TrimStart().StartsWith("${", StringComparison.Ordinal) ||
            value.TrimStart().StartsWith('<') || !provenance.MatchesHostValue(key, value)) return false;
        resolved = value.Trim();
        return true;
    }

    public static string? Resolve(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        var trimmed = value.Trim();
        if (trimmed.StartsWith("${", StringComparison.Ordinal) &&
            trimmed.EndsWith("}", StringComparison.Ordinal) &&
            trimmed.Length > 3)
        {
            return Environment.GetEnvironmentVariable(trimmed[2..^1]);
        }

        return trimmed;
    }
}
