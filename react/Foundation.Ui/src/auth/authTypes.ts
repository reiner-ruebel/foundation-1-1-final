export type LoginRequestDto = {
  userNameOrEmail?: string | null;
  password?: string | null;
};

export type CompleteTwoFactorLoginRequestDto = {
  twoFactorSessionId?: string | null;
  code?: string | null;
};

export type ConfirmTwoFactorEnrollmentRequestDto = {
  twoFactorEnrollmentSessionId?: string | null;
  code?: string | null;
};

export type TwoFactorEnrollmentSetupRequestDto = {
  twoFactorEnrollmentSessionId?: string | null;
};

export type LimitedTwoFactorSessionRequestDto = {
  twoFactorSessionId?: string | null;
  twoFactorEnrollmentSessionId?: string | null;
};

export type RequestTwoFactorResetRequestDto = {
  twoFactorSessionId?: string | null;
  publicBaseUrl?: string | null;
  returnPath?: string | null;
};

export type RequestTwoFactorResetResultDto = {
  accepted: boolean;
  message?: string | null;
};

export type TwoFactorResetSetupRequestDto = {
  userId?: string | null;
  resetValue?: string | null;
};

export type TwoFactorResetSetupDto = {
  sharedKey?: string | null;
  authenticatorUri?: string | null;
  twoFactorResetSetupSessionId?: string | null;
  twoFactorCountdownSeconds?: number | null;
};

export type ConfirmTwoFactorResetRequestDto = {
  twoFactorResetSetupSessionId?: string | null;
  code?: string | null;
};

export type ConfirmTwoFactorResetResultDto = {
  succeeded: boolean;
  message?: string | null;
};

export type RefreshTokenRequestDto = {
  refreshToken?: string | null;
};

export type ForgotPasswordRequestDto = {
  userNameOrEmail?: string | null;
  publicBaseUrl?: string | null;
  returnPath?: string | null;
};

export type ForgotPasswordResultDto = {
  accepted: boolean;
  message?: string | null;
};

export type ResetPasswordRequestDto = {
  userId?: string | null;
  token?: string | null;
  newPassword?: string | null;
};

export type ActivateAccountRequestDto = {
  userId?: string | null;
  activationValue?: string | null;
  newPassword?: string | null;
};

export type ActivateAccountResultDto = {
  succeeded: boolean;
  message?: string | null;
};

export type ConfirmEmailChangeRequestDto = {
  userId: string;
  token: string;
};

export type ConfirmEmailChangeResultDto = {
  succeeded: boolean;
  message?: string | null;
};

export type ChangePasswordRequestDto = {
  currentPassword?: string | null;
  newPassword?: string | null;
};

export type ChangePasswordResultDto = {
  succeeded: boolean;
  revokedSessionCount: number;
};

export type TokenResultDto = {
  accessToken: string;
  refreshToken?: string | null;
  expiresAtUtc?: string | null;
  refreshTokenExpiresAtUtc?: string | null;
  sessionExpiresAtUtc?: string | null;
  tokenType?: string | null;
};

export type SessionExtensionResultDto = {
  accessToken: string;
  expiresAtUtc?: string | null;
  refreshTokenExpiresAtUtc?: string | null;
  sessionExpiresAtUtc?: string | null;
  tokenType?: string | null;
};

export type LoginResultDto = {
  requiresTwoFactor?: boolean;
  twoFactorSessionId?: string | null;
  token?: TokenResultDto | null;
  message?: string | null;
  requiresTwoFactorEnrollment?: boolean;
  twoFactorEnrollmentSessionId?: string | null;
  twoFactorCountdownSeconds?: number | null;
  requiresPasswordChange?: boolean;
  passwordChangeSessionId?: string | null;
  passwordPolicy?: PasswordPolicyDto | null;
};

export type PasswordPolicyDto = {
  minimumLength: number;
  requireUppercase: boolean;
  requireLowercase: boolean;
  requireDigit: boolean;
  requireSpecialCharacter: boolean;
  disallowedCharacters?: string | null;
};

export type PublicPasswordPolicyRequestDto = {
  userId?: string | null;
  proof?: string | null;
};

export type PasswordPolicyPreviewRequestDto = {
  roleNames?: string[] | null;
};

export type ForcedPasswordChangeRequestDto = {
  passwordChangeSessionId?: string | null;
  newPassword?: string | null;
};

export type ForcedPasswordChangeResultDto = {
  succeeded: boolean;
  revokedSessionCount: number;
};

export type TwoFactorSetupDto = {
  sharedKey?: string | null;
  authenticatorUri?: string | null;
};

export type TwoFactorPolicyDto = {
  requireForAllUsers: boolean;
  verificationCountdownSeconds: number;
  enrollmentSessionLifetimeSeconds: number;
};

export type CurrentUserTwoFactorStatusDto = {
  isRequired: boolean;
  isEnrolled: boolean;
  policyRequiresTwoFactor: boolean;
  canSetup: boolean;
  canReset: boolean;
  canDisable: boolean;
  verificationCountdownSeconds: number;
  enrollmentSessionLifetimeSeconds: number;
};

export type ConfirmTwoFactorSetupRequestDto = {
  code?: string | null;
};

export type CurrentUserDto = {
  userId?: string | null;
  userName?: string | null;
  email?: string | null;
  displayName?: string | null;
  isAuthenticated: boolean;
  currentCompanyId?: string | null;
  currentCompanyName?: string | null;
  roles?: string[] | null;
  permissions?: string[] | null;
  permissionNames?: string[] | null;
};

export type StoredAuthSession = {
  accessToken: string;
  /** Non-secret presentation-flow marker; never an authorization authority. */
  clientAuthFlowId?: string;
  refreshToken?: string | null;
  expiresAtUtc?: string | null;
  refreshTokenExpiresAtUtc?: string | null;
  sessionExpiresAtUtc?: string | null;
  tokenType?: string | null;
  impersonationContext?: FoundationImpersonationUiContextDto | null;
};

export type FoundationImpersonationTransitionDto = {
  transitionToken: string;
  expiresAtUtc: string;
};

export type FoundationImpersonationContextDto = {
  originalActorUserId: string;
  effectiveSubjectUserId: string;
  impersonationSessionId: string;
  startedAtUtc: string;
  absoluteExpiresAtUtc: string;
  startReason: string;
  endReason?: string | null;
  correlationId?: string | null;
};

export type FoundationImpersonationUiContextDto = FoundationImpersonationContextDto & {
  originalActorLabel: string;
  effectiveSubjectLabel: string;
};

export type FoundationImpersonationTokenResultDto = {
  token: TokenResultDto;
  context: FoundationImpersonationContextDto;
};
