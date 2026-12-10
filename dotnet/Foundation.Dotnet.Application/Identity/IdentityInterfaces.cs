namespace Foundation.Dotnet.Application.Identity;

public interface ICurrentUserContext
{
    Guid? UserId { get; }

    string? UserName { get; }

    string? Email { get; }

    bool IsAuthenticated { get; }

    Guid? CurrentCompanyId { get; }

    string? CurrentCompanyName { get; }

    IReadOnlyCollection<string> Roles { get; }
}

public interface ICurrentCompanyContext
{
    Guid? CompanyId { get; }

    string? CompanyName { get; }
}

public interface IPermissionChecker
{
    Task<bool> IsGrantedAsync(
        string permissionName,
        CancellationToken cancellationToken = default);

    Task<bool> IsGrantedAsync(
        Guid userId,
        string permissionName,
        CancellationToken cancellationToken = default);
}

public interface IFoundationAuthService
{
    Task<LoginResultDto> LoginAsync(
        LoginRequestDto request,
        CancellationToken cancellationToken = default);

    Task<LoginResultDto> CompleteTwoFactorLoginAsync(
        CompleteTwoFactorLoginRequestDto request,
        CancellationToken cancellationToken = default);

    Task<TokenResultDto> RefreshAsync(
        RefreshTokenRequestDto request,
        CancellationToken cancellationToken = default);

    Task LogoutAsync(
        RefreshTokenRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ForgotPasswordResultDto> RequestPasswordResetAsync(
        ForgotPasswordRequestDto request,
        CancellationToken cancellationToken = default);

    Task ResetPasswordAsync(
        ResetPasswordRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ActivateAccountResultDto> ActivateAccountAsync(
        ActivateAccountRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ConfirmEmailChangeResultDto> ConfirmEmailChangeAsync(
        ConfirmEmailChangeRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ChangePasswordResultDto> ChangePasswordAsync(
        ChangePasswordRequestDto request,
        CancellationToken cancellationToken = default);

    Task<PasswordPolicyDto> GetCurrentPasswordPolicyAsync(
        CancellationToken cancellationToken = default);

    Task<PasswordPolicyDto> GetPasswordPolicyPreviewAsync(
        PasswordPolicyPreviewRequestDto request,
        CancellationToken cancellationToken = default);

    Task<PasswordPolicyDto> GetResetPasswordPolicyAsync(
        PublicPasswordPolicyRequestDto request,
        CancellationToken cancellationToken = default);

    Task<PasswordPolicyDto> GetActivationPasswordPolicyAsync(
        PublicPasswordPolicyRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ForcedPasswordChangeResultDto> CompleteForcedPasswordChangeAsync(
        ForcedPasswordChangeRequestDto request,
        CancellationToken cancellationToken = default);

    Task<CurrentUserDto> GetMeAsync(
        CancellationToken cancellationToken = default);

    Task<TwoFactorPolicyDto> GetTwoFactorPolicyAsync(
        CancellationToken cancellationToken = default);

    Task<CurrentUserTwoFactorStatusDto> GetCurrentUserTwoFactorStatusAsync(
        CancellationToken cancellationToken = default);

    Task<TwoFactorSetupDto> GetTwoFactorSetupAsync(
        CancellationToken cancellationToken = default);

    Task<bool> ConfirmTwoFactorSetupAsync(
        ConfirmTwoFactorSetupRequestDto request,
        CancellationToken cancellationToken = default);

    Task<TwoFactorSetupDto> GetTwoFactorEnrollmentSetupAsync(
        string sessionId,
        CancellationToken cancellationToken = default);

    Task<TokenResultDto> ConfirmTwoFactorEnrollmentAsync(
        ConfirmTwoFactorEnrollmentRequestDto request,
        CancellationToken cancellationToken = default);

    Task<RequestTwoFactorResetResultDto> RequestTwoFactorResetAsync(
        RequestTwoFactorResetRequestDto request,
        CancellationToken cancellationToken = default);

    Task<TwoFactorResetSetupDto> GetTwoFactorResetSetupAsync(
        TwoFactorResetSetupRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ConfirmTwoFactorResetResultDto> ConfirmTwoFactorResetAsync(
        ConfirmTwoFactorResetRequestDto request,
        CancellationToken cancellationToken = default);
}
