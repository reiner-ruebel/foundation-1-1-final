import type { ComponentType } from "react";
import type { PermissionRequirement } from "../auth/permissionModel";
import type { FoundationTheme } from "../theme/foundationThemeTypes";
import type { FoundationDateTimeDisplayPolicy } from "../dateTime/FoundationDateTime";

export type FoundationNavItem = {
  id: string;
  label: string;
  path?: string;
  icon?: ComponentType<{ className?: string }>;
  badge?: string;
  disabled?: boolean;
  disabledReason?: string;
  soon?: boolean;
  soonLabel?: string;
  external?: boolean;
  required?: PermissionRequirement;
  children?: FoundationNavItem[];
};

export type FoundationShellVariant = "sidebar" | "top-nav" | "hybrid";
export type FoundationNavigationStyle = "sidebar" | "top";
export type FoundationLayoutDensity = "compact" | "comfortable";
export type FoundationHeaderHeight = "compact" | "comfortable";
export type FoundationContentScrollMode = "page" | "content";
export type FoundationContentWidth = "full" | "contained" | "workbench";

export type FoundationAuthImageConfig = {
  src: string;
  alt?: string;
  decorative?: boolean;
};

export type FoundationAuthLogoConfig = {
  text?: string;
  image?: FoundationAuthImageConfig;
};

export type FoundationAuthBrandConfig = {
  logo?: FoundationAuthLogoConfig;
  leadIn?: string;
  title?: string;
  supportText?: string;
};

export type FoundationAuthPageCopy = {
  title?: string;
  subtitle?: string;
};

export type FoundationAuthPagesConfig = {
  signIn?: FoundationAuthPageCopy;
  twoFactorChallenge?: FoundationAuthPageCopy;
  twoFactorEnrollment?: FoundationAuthPageCopy;
  forgotPassword?: FoundationAuthPageCopy;
  resetPassword?: FoundationAuthPageCopy;
  resetAuthenticator?: FoundationAuthPageCopy;
  activateAccount?: FoundationAuthPageCopy;
};

export type FoundationAuthFieldsConfig = {
  userNameOrEmailLabel?: string;
  passwordLabel?: string;
  authenticationCodeLabel?: string;
  newPasswordLabel?: string;
  confirmNewPasswordLabel?: string;
};

export type FoundationAuthActionsConfig = {
  signInLabel?: string;
  forgotPasswordLabel?: string;
  backToSignInLabel?: string;
  sendResetLinkLabel?: string;
  changePasswordLabel?: string;
  verifyLabel?: string;
  completeSetupLabel?: string;
  resetAuthenticatorLabel?: string;
  completeResetLabel?: string;
  activateAccountLabel?: string;
};

export type FoundationAuthRoutesConfig = {
  loginPath?: string;
  forgotPasswordPath?: string;
  resetPasswordPath?: string;
  resetAuthenticatorPath?: string;
  activateAccountPath?: string;
};

export type FoundationAuthLinkConfig = {
  label: string;
  href: string;
  title?: string;
  target?: "_self" | "_blank";
  rel?: string;
};

export type FoundationAuthFooterConfig = {
  legalText?: string;
  links?: FoundationAuthLinkConfig[];
  presentation?: {
    variant?: "surface" | "brand";
  };
};

export type FoundationAuthLogoPlacement = "brand-block" | "frame-start" | "brand-strip";
export type FoundationAuthLogoSize = "default" | "large";
export type FoundationAuthBrandSummary = "default" | "hidden";
export type FoundationAuthBrandSummaryPlacement = "page" | "card";

export type FoundationAuthVisualConfig = {
  backgroundImage?: FoundationAuthImageConfig;
  backgroundColor?: string;
  backgroundOverlayColor?: string;
  logoPlacement?: FoundationAuthLogoPlacement;
  logoSize?: FoundationAuthLogoSize;
  brandSummary?: FoundationAuthBrandSummary;
  brandSummaryPlacement?: FoundationAuthBrandSummaryPlacement;
};

export type FoundationAuthAffordanceStatus = "hidden" | "unsupported";

export type FoundationAuthExternalProviderConfig = {
  id: string;
  label: string;
  enabled?: boolean;
  status?: FoundationAuthAffordanceStatus;
  unsupportedMessage?: string;
};

export type FoundationAuthOptionsConfig = {
  rememberMe?: {
    enabled?: boolean;
    label?: string;
    status?: FoundationAuthAffordanceStatus;
    unsupportedMessage?: string;
  };
  registration?: {
    enabled?: boolean;
    label?: string;
    href?: string;
    status?: FoundationAuthAffordanceStatus;
    unsupportedMessage?: string;
  };
  externalProviders?: FoundationAuthExternalProviderConfig[];
};

export type FoundationAuthLimitedSessionDownloadConfig = {
  key: string;
  endpoint: string;
  label?: string;
  title?: string;
  description?: string;
  fileName?: string;
  fileMeta?: string;
};

export type FoundationAuthHelpSectionConfig = {
  title?: string;
  paragraphs: string[];
  action?: FoundationAuthHelpActionConfig;
};

export type FoundationAuthHelpActionConfig = {
  id: string;
  label: string;
};

export type FoundationAuthHelpDialogConfig = {
  triggerLabel: string;
  title: string;
  intro?: string;
  sections: FoundationAuthHelpSectionConfig[];
  closeLabel?: string;
};

export type FoundationAuthHelpDialogsConfig = {
  forgotPassword?: FoundationAuthHelpDialogConfig;
  twoFactorChallenge?: FoundationAuthHelpDialogConfig;
};

export type FoundationAuthConfig = {
  brand?: FoundationAuthBrandConfig;
  pages?: FoundationAuthPagesConfig;
  fields?: FoundationAuthFieldsConfig;
  actions?: FoundationAuthActionsConfig;
  routes?: FoundationAuthRoutesConfig;
  footer?: FoundationAuthFooterConfig;
  visual?: FoundationAuthVisualConfig;
  options?: FoundationAuthOptionsConfig;
  limitedSessionDownload?: FoundationAuthLimitedSessionDownloadConfig;
  helpDialogs?: FoundationAuthHelpDialogsConfig;
};

export type FoundationLayoutConfig = {
  shellVariant?: FoundationShellVariant;
  navigationStyle?: FoundationNavigationStyle;
  collapsibleSidebar?: boolean;
  density?: FoundationLayoutDensity;
  sidebar?: {
    enabled: boolean;
    collapsible?: boolean;
    defaultCollapsed?: boolean;
  };
  header?: {
    enabled: boolean;
    fixed?: boolean;
    height?: FoundationHeaderHeight;
  };
  footer?: {
    enabled: boolean;
    fixed?: boolean;
  };
  content?: {
    scrollMode: FoundationContentScrollMode;
    width: FoundationContentWidth;
    density?: FoundationLayoutDensity;
  };
  overlays?: {
    modalRoot?: boolean;
    drawerRoot?: boolean;
    toastRoot?: boolean;
  };
};

export type FoundationSessionDisplayConfig = {
  timeoutIndicator?: {
    enabled?: boolean;
    /**
     * Treat an authenticated browser reload as meaningful activity by asking the
     * server to extend the current session once after restoration. Defaults to
     * false so consumers must opt in to sliding-session behaviour deliberately.
     */
    extendRestoredSession?: boolean;
  };
};

export type FoundationMutationOutcomePresentation = "inline" | "dialog";

export type FoundationFeedbackConfig = {
  explicitMutationOutcomes?: FoundationMutationOutcomePresentation;
};

export type FoundationAppManifest = {
  appId: string;
  appName: string;
  productName: string;
  companyName?: string;
  defaultAuthenticatedRoute: string;
  defaultUnauthenticatedRoute: string;
  layout: FoundationLayoutConfig;
  branding: {
    logoText?: string;
    primaryColorName?: string;
    accentHex?: string;
  };
  help?: {
    publicHref?: string;
    authenticatedHref?: string;
    label?: string;
  };
  auth?: FoundationAuthConfig;
  session?: FoundationSessionDisplayConfig;
  feedback?: FoundationFeedbackConfig;
  dateTime?: FoundationDateTimeDisplayPolicy;
  navItems: FoundationNavItem[];
  featureFlags?: Record<string, boolean>;
  theme?: FoundationTheme;
};
