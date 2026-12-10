import type {
  FoundationAppManifest,
  FoundationAuthActionsConfig,
  FoundationAuthAffordanceStatus,
  FoundationAuthBrandConfig,
  FoundationAuthExternalProviderConfig,
  FoundationAuthFieldsConfig,
  FoundationAuthFooterConfig,
  FoundationAuthHelpDialogConfig,
  FoundationAuthLogoPlacement,
  FoundationAuthLimitedSessionDownloadConfig,
  FoundationAuthPageCopy,
  FoundationAuthPagesConfig,
  FoundationAuthRoutesConfig,
  FoundationAuthVisualConfig
} from "../types/appManifest";

type NormalizedFoundationAuthPageCopy = Required<Pick<FoundationAuthPageCopy, "title">> & FoundationAuthPageCopy;
type NormalizedAuthUnsupportedOption = {
  enabled: boolean;
  label: string;
  status: FoundationAuthAffordanceStatus;
  unsupportedMessage: string;
};
type NormalizedAuthRegistrationOption = NormalizedAuthUnsupportedOption & {
  href?: string;
};
type NormalizedAuthExternalProviderOption = FoundationAuthExternalProviderConfig & {
  enabled: boolean;
  status: FoundationAuthAffordanceStatus;
  unsupportedMessage: string;
};
type NormalizedFoundationAuthOptionsConfig = {
  rememberMe: NormalizedAuthUnsupportedOption;
  registration: NormalizedAuthRegistrationOption;
  externalProviders: NormalizedAuthExternalProviderOption[];
};

export type NormalizedFoundationAuthConfig = {
  brand: Required<Pick<FoundationAuthBrandConfig, "title">> & FoundationAuthBrandConfig;
  pages: {
    [PageKey in keyof Required<FoundationAuthPagesConfig>]: NormalizedFoundationAuthPageCopy;
  };
  fields: Required<FoundationAuthFieldsConfig>;
  actions: Required<FoundationAuthActionsConfig>;
  routes: Required<FoundationAuthRoutesConfig>;
  footer: FoundationAuthFooterConfig;
  visual: FoundationAuthVisualConfig;
  options: NormalizedFoundationAuthOptionsConfig;
  limitedSessionDownload: FoundationAuthLimitedSessionDownloadConfig | null;
  helpDialogs: {
    forgotPassword: FoundationAuthHelpDialogConfig | null;
    twoFactorChallenge: FoundationAuthHelpDialogConfig | null;
  };
};

const rememberMeUnavailableMessage = "Remember me is not available for this app yet.";
const registrationUnavailableMessage = "Registration is not available for this app yet.";

export function resolveFoundationAuthConfig(manifest: FoundationAppManifest): NormalizedFoundationAuthConfig {
  const auth = manifest.auth ?? {};
  const brandTitle = auth.brand?.title ?? manifest.productName;
  const productLabel = brandTitle || manifest.productName || manifest.appName;
  const rememberMeStatus = resolveAffordanceStatus(auth.options?.rememberMe?.enabled, auth.options?.rememberMe?.status);
  const registrationStatus = resolveAffordanceStatus(
    auth.options?.registration?.enabled,
    auth.options?.registration?.status
  );

  return {
    brand: {
      title: productLabel,
      supportText: auth.brand?.supportText,
      leadIn: auth.brand?.leadIn,
      logo: {
        text: auth.brand?.logo?.text ?? manifest.branding.logoText ?? manifest.appName.slice(0, 1).toUpperCase(),
        image: auth.brand?.logo?.image
      }
    },
    pages: {
      signIn: {
        title: auth.pages?.signIn?.title ?? "Sign in",
        subtitle: auth.pages?.signIn?.subtitle ?? `Use your ${productLabel} account.`
      },
      twoFactorChallenge: {
        title: auth.pages?.twoFactorChallenge?.title ?? "Verify security code",
        subtitle: auth.pages?.twoFactorChallenge?.subtitle ?? "Complete the second step to continue."
      },
      twoFactorEnrollment: {
        title: auth.pages?.twoFactorEnrollment?.title ?? "Set up two-factor authentication",
        subtitle: auth.pages?.twoFactorEnrollment?.subtitle ?? "Add an authenticator before continuing."
      },
      forgotPassword: {
        title: auth.pages?.forgotPassword?.title ?? "Forgot password",
        subtitle: auth.pages?.forgotPassword?.subtitle ?? "Enter your username or email to request a reset link."
      },
      resetPassword: {
        title: auth.pages?.resetPassword?.title ?? "Reset password",
        subtitle: auth.pages?.resetPassword?.subtitle ?? "Enter a new password for your account."
      },
      resetAuthenticator: {
        title: auth.pages?.resetAuthenticator?.title ?? "Reset authenticator",
        subtitle: auth.pages?.resetAuthenticator?.subtitle ?? "Add a fresh authenticator entry before signing in."
      },
      activateAccount: {
        title: auth.pages?.activateAccount?.title ?? "Activate account",
        subtitle: auth.pages?.activateAccount?.subtitle ?? "Choose a password to finish account activation."
      }
    },
    fields: {
      userNameOrEmailLabel: auth.fields?.userNameOrEmailLabel ?? "Username or email",
      passwordLabel: auth.fields?.passwordLabel ?? "Password",
      authenticationCodeLabel: auth.fields?.authenticationCodeLabel ?? "Authentication code",
      newPasswordLabel: auth.fields?.newPasswordLabel ?? "New password",
      confirmNewPasswordLabel: auth.fields?.confirmNewPasswordLabel ?? "Confirm new password"
    },
    actions: {
      signInLabel: auth.actions?.signInLabel ?? "Sign in",
      forgotPasswordLabel: auth.actions?.forgotPasswordLabel ?? "Forgot password?",
      backToSignInLabel: auth.actions?.backToSignInLabel ?? "Back to sign in",
      sendResetLinkLabel: auth.actions?.sendResetLinkLabel ?? "Send reset link",
      changePasswordLabel: auth.actions?.changePasswordLabel ?? "Change password",
      verifyLabel: auth.actions?.verifyLabel ?? "Verify",
      completeSetupLabel: auth.actions?.completeSetupLabel ?? "Complete setup",
      resetAuthenticatorLabel: auth.actions?.resetAuthenticatorLabel ?? "Reset your authenticator code",
      completeResetLabel: auth.actions?.completeResetLabel ?? "Complete reset",
      activateAccountLabel: auth.actions?.activateAccountLabel ?? "Activate account"
    },
    routes: {
      loginPath: auth.routes?.loginPath ?? manifest.defaultUnauthenticatedRoute,
      forgotPasswordPath: auth.routes?.forgotPasswordPath ?? "/forgot-password",
      resetPasswordPath: auth.routes?.resetPasswordPath ?? "/reset-password",
      resetAuthenticatorPath: auth.routes?.resetAuthenticatorPath ?? "/reset-authenticator",
      activateAccountPath: auth.routes?.activateAccountPath ?? "/activate-account"
    },
    footer: {
      legalText: auth.footer?.legalText,
      links: auth.footer?.links ?? buildHelpFooterLinks(manifest),
      presentation: {
        variant: auth.footer?.presentation?.variant ?? "surface"
      }
    },
    visual: {
      backgroundImage: auth.visual?.backgroundImage,
      backgroundColor: auth.visual?.backgroundColor,
      backgroundOverlayColor: auth.visual?.backgroundOverlayColor,
      logoPlacement: resolveAuthLogoPlacement(auth.visual?.logoPlacement),
      logoSize: auth.visual?.logoSize ?? "default",
      brandSummary: auth.visual?.brandSummary ?? "default",
      brandSummaryPlacement: auth.visual?.brandSummaryPlacement ?? "page"
    },
    options: {
      rememberMe: {
        enabled: rememberMeStatus === "unsupported",
        label: auth.options?.rememberMe?.label ?? "Remember me",
        status: rememberMeStatus,
        unsupportedMessage: auth.options?.rememberMe?.unsupportedMessage ?? rememberMeUnavailableMessage
      },
      registration: {
        enabled: registrationStatus === "unsupported",
        label: auth.options?.registration?.label ?? "Sign up",
        href: auth.options?.registration?.href,
        status: registrationStatus,
        unsupportedMessage: auth.options?.registration?.unsupportedMessage ?? registrationUnavailableMessage
      },
      externalProviders: (auth.options?.externalProviders ?? []).map((provider) => {
        const status = resolveAffordanceStatus(provider.enabled, provider.status);

        return {
          ...provider,
          enabled: status === "unsupported",
          status,
          unsupportedMessage:
            provider.unsupportedMessage ?? `${provider.label} is not available for this app yet.`
        };
      })
    },
    limitedSessionDownload: resolveLimitedSessionDownload(auth.limitedSessionDownload),
    helpDialogs: {
      forgotPassword: resolveAuthHelpDialog(auth.helpDialogs?.forgotPassword),
      twoFactorChallenge: resolveAuthHelpDialog(auth.helpDialogs?.twoFactorChallenge)
    }
  };
}

function resolveAuthHelpDialog(
  help: FoundationAuthHelpDialogConfig | undefined
): FoundationAuthHelpDialogConfig | null {
  if (!help?.triggerLabel.trim() || !help.title.trim()) {
    return null;
  }

  const sections = help.sections
    .map((section) => ({
      title: section.title?.trim() || undefined,
      paragraphs: section.paragraphs.map((paragraph) => paragraph.trim()).filter(Boolean),
      action:
        section.action?.id.trim() && section.action.label.trim()
          ? {
              id: section.action.id.trim(),
              label: section.action.label.trim()
            }
          : undefined
    }))
    .filter((section) => section.paragraphs.length > 0);

  if (sections.length === 0) {
    return null;
  }

  return {
    triggerLabel: help.triggerLabel.trim(),
    title: help.title.trim(),
    intro: help.intro?.trim() || undefined,
    sections,
    closeLabel: help.closeLabel?.trim() || undefined
  };
}

function resolveLimitedSessionDownload(
  download: FoundationAuthLimitedSessionDownloadConfig | undefined
): FoundationAuthLimitedSessionDownloadConfig | null {
  const key = download?.key.trim();
  const endpoint = download?.endpoint.trim().replace(/\/+$/, "");
  if (!key || !endpoint) {
    return null;
  }

  return {
    key,
    endpoint,
    label: download?.label ?? "User Guide",
    title: download?.title ?? "User Guide",
    description: download?.description ?? "Download the user guide for help using this application.",
    fileName: download?.fileName ?? "User_Guide.pdf",
    fileMeta: download?.fileMeta ?? "PDF"
  };
}

function resolveAuthLogoPlacement(
  logoPlacement: FoundationAuthLogoPlacement | undefined
): FoundationAuthLogoPlacement {
  return logoPlacement ?? "brand-block";
}

function buildHelpFooterLinks(manifest: FoundationAppManifest) {
  if (!manifest.help?.publicHref) {
    return [];
  }

  return [
    {
      href: manifest.help.publicHref,
      label: manifest.help.label ?? "Help"
    }
  ];
}

function resolveAffordanceStatus(
  enabled: boolean | undefined,
  status: FoundationAuthAffordanceStatus | undefined
): FoundationAuthAffordanceStatus {
  return status ?? (enabled ? "unsupported" : "hidden");
}
