import type { ApiClient } from "../api/apiClient";
import { ApiError } from "../api/apiErrors";
import type {
  ActivateAccountRequestDto,
  ActivateAccountResultDto,
  ConfirmEmailChangeRequestDto,
  ConfirmEmailChangeResultDto,
  ConfirmTwoFactorSetupRequestDto,
  ConfirmTwoFactorEnrollmentRequestDto,
  TwoFactorEnrollmentSetupRequestDto,
  LimitedTwoFactorSessionRequestDto,
  ConfirmTwoFactorResetRequestDto,
  ConfirmTwoFactorResetResultDto,
  CompleteTwoFactorLoginRequestDto,
  ChangePasswordRequestDto,
  ChangePasswordResultDto,
  CurrentUserTwoFactorStatusDto,
  CurrentUserDto,
  ForgotPasswordRequestDto,
  ForgotPasswordResultDto,
  ForcedPasswordChangeRequestDto,
  ForcedPasswordChangeResultDto,
  LoginRequestDto,
  LoginResultDto,
  PasswordPolicyDto,
  PasswordPolicyPreviewRequestDto,
  PublicPasswordPolicyRequestDto,
  RefreshTokenRequestDto,
  RequestTwoFactorResetRequestDto,
  RequestTwoFactorResetResultDto,
  ResetPasswordRequestDto,
  TwoFactorPolicyDto,
  TwoFactorResetSetupDto,
  TwoFactorResetSetupRequestDto,
  TwoFactorSetupDto,
  TokenResultDto,
  SessionExtensionResultDto,
  FoundationImpersonationContextDto,
  FoundationImpersonationTokenResultDto,
  FoundationImpersonationTransitionDto
} from "./authTypes";

export class AuthClient {
  constructor(private readonly apiClient: ApiClient) {}

  login(request: LoginRequestDto) {
    return this.apiClient.post<LoginResultDto>("/api/foundation/auth/login", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  completeTwoFactorLogin(request: CompleteTwoFactorLoginRequestDto) {
    return this.apiClient.post<LoginResultDto>("/api/foundation/auth/login-2fa", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  getTwoFactorEnrollmentSetup(sessionId: string) {
    const request: TwoFactorEnrollmentSetupRequestDto = { twoFactorEnrollmentSessionId: sessionId };
    return this.apiClient.post<TwoFactorSetupDto>(
      "/api/foundation/auth/2fa/enrollment-setup",
      request,
      {
        auth: false,
        retryOnUnauthorized: false
      }
    );
  }

  confirmTwoFactorEnrollment(request: ConfirmTwoFactorEnrollmentRequestDto) {
    return this.apiClient.post<TokenResultDto>("/api/foundation/auth/2fa/enrollment-confirm", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  downloadLimitedSessionResource(
    endpoint: string,
    key: string,
    request: LimitedTwoFactorSessionRequestDto
  ) {
    const route = `${endpoint.replace(/\/+$/, "")}/${encodeURIComponent(key)}`;
    return this.apiClient.postDownload(route, request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  getTwoFactorPolicy() {
    return this.apiClient.get<TwoFactorPolicyDto>("/api/foundation/auth/2fa/policy");
  }

  getTwoFactorStatus() {
    return this.apiClient.get<CurrentUserTwoFactorStatusDto>("/api/foundation/auth/2fa/status");
  }

  getTwoFactorSetup() {
    return this.apiClient.get<TwoFactorSetupDto>("/api/foundation/auth/2fa/setup");
  }

  confirmTwoFactorSetup(request: ConfirmTwoFactorSetupRequestDto) {
    return this.apiClient.post<void>("/api/foundation/auth/2fa/confirm", request);
  }

  requestTwoFactorReset(request: RequestTwoFactorResetRequestDto) {
    return this.apiClient.post<RequestTwoFactorResetResultDto>("/api/foundation/auth/2fa/reset/request", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  getTwoFactorResetSetup(request: TwoFactorResetSetupRequestDto) {
    return this.apiClient.post<TwoFactorResetSetupDto>("/api/foundation/auth/2fa/reset/setup", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  confirmTwoFactorReset(request: ConfirmTwoFactorResetRequestDto) {
    return this.apiClient.post<ConfirmTwoFactorResetResultDto>("/api/foundation/auth/2fa/reset/confirm", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  forgotPassword(request: ForgotPasswordRequestDto) {
    return this.apiClient.post<ForgotPasswordResultDto>("/api/foundation/auth/forgot-password", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  resetPassword(request: ResetPasswordRequestDto) {
    return this.apiClient.post<void>("/api/foundation/auth/reset-password", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  activateAccount(request: ActivateAccountRequestDto) {
    return this.apiClient.post<ActivateAccountResultDto>("/api/foundation/auth/activate-account", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  confirmEmailChange(request: ConfirmEmailChangeRequestDto) {
    return this.apiClient.post<ConfirmEmailChangeResultDto>("/api/foundation/auth/confirm-email-change", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  changePassword(request: ChangePasswordRequestDto) {
    return this.apiClient.post<ChangePasswordResultDto>("/api/foundation/auth/change-password", request);
  }

  getCurrentPasswordPolicy() {
    return this.apiClient.get<PasswordPolicyDto>("/api/foundation/auth/password-policy");
  }

  getResetPasswordPolicy(request: PublicPasswordPolicyRequestDto) {
    return this.apiClient.post<PasswordPolicyDto>("/api/foundation/auth/reset-password/policy", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  getActivationPasswordPolicy(request: PublicPasswordPolicyRequestDto) {
    return this.apiClient.post<PasswordPolicyDto>("/api/foundation/auth/activate-account/policy", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  previewPasswordPolicy(request: PasswordPolicyPreviewRequestDto) {
    return this.apiClient.post<PasswordPolicyDto>("/api/foundation/admin/users/password-policy-preview", request);
  }

  completeForcedPasswordChange(request: ForcedPasswordChangeRequestDto) {
    return this.apiClient.post<ForcedPasswordChangeResultDto>("/api/foundation/auth/forced-password-change", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  me() {
    return this.apiClient.get<CurrentUserDto>("/api/foundation/auth/me");
  }

  createImpersonationStartTransition(request: { targetUserId: string; password: string; authenticatorCode: string }) {
    return this.apiClient.post<FoundationImpersonationTransitionDto>("/api/foundation/auth/impersonation/start-transition", request, { retryOnUnauthorized: false });
  }

  getImpersonationContext() {
    // This authoritative read can overlap a refresh or session extension.
    // Use the normal single refresh/retry, as /me does; transition mutations
    // below still disable retry and are never replayed automatically.
    return this.apiClient
      .get<FoundationImpersonationContextDto | null>("/api/foundation/auth/impersonation/context")
      .catch((error: unknown) => {
        if (error instanceof ApiError && error.status === 404) return null;
        throw error;
      });
  }

  redeemImpersonationStartTransition(transitionToken: string) {
    return this.apiClient.post<FoundationImpersonationTokenResultDto>("/api/foundation/auth/impersonation/start-redeem", { transitionToken }, { retryOnUnauthorized: false });
  }

  createImpersonationReturnTransition() {
    return this.apiClient.post<FoundationImpersonationTransitionDto>("/api/foundation/auth/impersonation/return-transition", undefined, { retryOnUnauthorized: false });
  }

  redeemImpersonationReturnTransition(transitionToken: string) {
    return this.apiClient.post<FoundationImpersonationTokenResultDto>("/api/foundation/auth/impersonation/return-redeem", { transitionToken }, { retryOnUnauthorized: false });
  }

  extendSession() {
    return this.apiClient.post<SessionExtensionResultDto>("/api/foundation/auth/session/extend", undefined, {
      retryOnUnauthorized: false
    });
  }

  refresh(request: RefreshTokenRequestDto) {
    return this.apiClient.post<TokenResultDto>("/api/foundation/auth/refresh", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }

  logout(request: RefreshTokenRequestDto) {
    return this.apiClient.post<void>("/api/foundation/auth/logout", request, {
      auth: false,
      retryOnUnauthorized: false
    });
  }
}
