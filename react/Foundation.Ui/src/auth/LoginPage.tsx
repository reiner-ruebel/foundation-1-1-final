import { Mail, ShieldCheck, Smartphone, TimerReset } from "lucide-react";
import { useEffect, useRef, useState, type FormEvent, type MouseEvent, type Ref } from "react";
import { Link, useNavigate } from "react-router-dom";
import { Alert } from "../components/Alert";
import { Button } from "../components/Button";
import { PasswordInput } from "../components/PasswordInput";
import { TextInput } from "../components/TextInput";
import type { FoundationAppManifest } from "../types/appManifest";
import { ApiError } from "../api/apiErrors";
import type { TwoFactorSetupDto } from "./authTypes";
import { AuthBackAction, AuthPageShell, AuthPrimarySubmitAction } from "./AuthPageShell";
import { AuthHelpDialog } from "./AuthHelpDialog";
import { AuthOutcomeDialog, type AuthOutcomeSeverity } from "./AuthOutcomeDialog";
import { AuthLimitedSessionDownload } from "./AuthLimitedSessionDownload";
import { getSafeAuthOutcomeMessage, isTerminalAuthContextError } from "./authOutcomeErrors";
import { resolveFoundationAuthConfig } from "./authPageConfig";
import { TwoFactorQrCode } from "./TwoFactorQrCode";
import { useAuth } from "./useAuth";

const DefaultTwoFactorCountdownSeconds = 120;
const RequestAuthenticatorResetHelpActionId = "request-authenticator-reset";
const AuthenticationCodeFeedback =
  "The authentication code was not accepted. Enter a valid six-digit code and try again.";

type TwoFactorState = {
  sessionId: string;
  message?: string | null;
  countdownSeconds: number;
};

type TwoFactorEnrollmentState = {
  sessionId: string;
  message?: string | null;
  countdownSeconds: number;
};

export function LoginPage({ manifest }: { manifest: FoundationAppManifest }) {
  const auth = useAuth();
  const navigate = useNavigate();
  const [userNameOrEmail, setUserNameOrEmail] = useState("");
  const [password, setPassword] = useState("");
  const [twoFactor, setTwoFactor] = useState<TwoFactorState | null>(null);
  const [twoFactorEnrollment, setTwoFactorEnrollment] = useState<TwoFactorEnrollmentState | null>(null);
  const [enrollmentSetup, setEnrollmentSetup] = useState<TwoFactorSetupDto | null>(null);
  const [isEnrollmentSetupLoading, setIsEnrollmentSetupLoading] = useState(false);
  const [remainingEnrollmentSeconds, setRemainingEnrollmentSeconds] = useState(DefaultTwoFactorCountdownSeconds);
  const [remainingTwoFactorSeconds, setRemainingTwoFactorSeconds] = useState(DefaultTwoFactorCountdownSeconds);
  const [code, setCode] = useState("");
  const [enrollmentCode, setEnrollmentCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [authenticationCodeError, setAuthenticationCodeError] = useState<string | null>(null);
  const [remainingCooldownSeconds, setRemainingCooldownSeconds] = useState(0);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [isResetRequesting, setIsResetRequesting] = useState(false);
  const userNameInputRef = useRef<HTMLInputElement>(null);
  const twoFactorCodeInputRef = useRef<HTMLInputElement>(null);
  const enrollmentCodeInputRef = useRef<HTMLInputElement>(null);
  const [outcome, setOutcome] = useState<{
    title: string;
    message: string;
    severity: AuthOutcomeSeverity;
    onConfirm: () => void;
  } | null>(null);
  const authConfig = resolveFoundationAuthConfig(manifest);
  const unsupportedExternalProviders = authConfig.options.externalProviders.filter(
    (provider) => provider.status === "unsupported"
  );
  const showRememberMePlaceholder = authConfig.options.rememberMe.status === "unsupported";
  const showRegistrationPlaceholder = authConfig.options.registration.status === "unsupported";
  const activeTwoFactorSessionId = twoFactor?.sessionId ?? null;
  const hasActiveLimitedSession =
    (Boolean(twoFactor) && remainingTwoFactorSeconds > 0) ||
    (Boolean(twoFactorEnrollment) && remainingEnrollmentSeconds > 0);

  useEffect(() => {
    if (activeTwoFactorSessionId) {
      twoFactorCodeInputRef.current?.focus();
    }
  }, [activeTwoFactorSessionId]);

  useEffect(() => {
    if (!twoFactorEnrollment) {
      return;
    }

    let cancelled = false;
    setEnrollmentSetup(null);
    setError(null);
    setAuthenticationCodeError(null);
    setIsEnrollmentSetupLoading(true);
    setRemainingEnrollmentSeconds(twoFactorEnrollment.countdownSeconds);

    auth.authClient
      .getTwoFactorEnrollmentSetup(twoFactorEnrollment.sessionId)
      .then((setup) => {
        if (!cancelled) {
          setEnrollmentSetup(setup);
        }
      })
      .catch((setupError) => {
        if (!cancelled) {
          setOutcome({
            title: "Two-factor setup unavailable",
            message: getSafeAuthOutcomeMessage(
              setupError,
              "Two-factor setup could not be loaded. Start sign-in again."
            ),
            severity: "error",
            onConfirm: () => {
              restartSignIn();
              requestAnimationFrame(() => userNameInputRef.current?.focus());
            }
          });
        }
      })
      .finally(() => {
        if (!cancelled) {
          setIsEnrollmentSetupLoading(false);
        }
      });

    return () => {
      cancelled = true;
    };
  }, [auth.authClient, twoFactorEnrollment]);

  useEffect(() => {
    if (!twoFactorEnrollment) {
      return;
    }

    const timer = window.setInterval(() => {
      setRemainingEnrollmentSeconds((current) => Math.max(0, current - 1));
    }, 1000);

    return () => window.clearInterval(timer);
  }, [twoFactorEnrollment]);

  useEffect(() => {
    if (!twoFactor) {
      return;
    }

    setRemainingTwoFactorSeconds(twoFactor.countdownSeconds);
    const timer = window.setInterval(() => {
      setRemainingTwoFactorSeconds((current) => Math.max(0, current - 1));
    }, 1000);

    return () => window.clearInterval(timer);
  }, [twoFactor]);

  useEffect(() => {
    if (remainingCooldownSeconds <= 0) {
      return;
    }

    const timer = window.setInterval(() => {
      setRemainingCooldownSeconds((current) => Math.max(0, current - 1));
    }, 1000);

    return () => window.clearInterval(timer);
  }, [remainingCooldownSeconds]);

  const submitCredentials = async (event: FormEvent) => {
    event.preventDefault();
    if (outcome) return;
    if (remainingCooldownSeconds > 0) {
      return;
    }

    setError(null);
    setAuthenticationCodeError(null);

    if (!userNameOrEmail.trim()) {
      setError("Enter your username or email.");
      return;
    }

    if (!password) {
      setError("Enter your password.");
      return;
    }

    setIsSubmitting(true);
    try {
      const result = await auth.login(userNameOrEmail.trim(), password);
      if (result.requiresPasswordChange) {
        navigate("/change-password-required", { replace: true });
        return;
      }
      if (result.requiresTwoFactorEnrollment) {
        if (!result.twoFactorEnrollmentSessionId) {
          setOutcome({
            title: "Sign-in unavailable",
            message: "Two-factor setup could not be started. Start sign-in again.",
            severity: "error",
            onConfirm: () => restartSignIn()
          });
          return;
        }

        setTwoFactor(null);
        setTwoFactorEnrollment({
          sessionId: result.twoFactorEnrollmentSessionId,
          message: "Set up two-factor authentication to continue signing in.",
          countdownSeconds: resolveCountdownSeconds(result.twoFactorCountdownSeconds)
        });
        setEnrollmentCode("");
        setAuthenticationCodeError(null);
        return;
      }

      if (result.requiresTwoFactor) {
        if (!result.twoFactorSessionId) {
          setOutcome({
            title: "Sign-in unavailable",
            message: "Two-factor verification could not be started. Start sign-in again.",
            severity: "error",
            onConfirm: () => restartSignIn()
          });
          return;
        }

        setTwoFactorEnrollment(null);
        setTwoFactor({
          sessionId: result.twoFactorSessionId,
          message: "Enter the code from your authenticator app to continue signing in.",
          countdownSeconds: resolveCountdownSeconds(result.twoFactorCountdownSeconds)
        });
        setCode("");
        setAuthenticationCodeError(null);
        return;
      }

      navigate(manifest.defaultAuthenticatedRoute, { replace: true });
    } catch (loginError) {
      if (loginError instanceof ApiError && loginError.retryAfterSeconds && loginError.retryAfterSeconds > 0) {
        setCooldownError(loginError, setRemainingCooldownSeconds, setError, getCredentialLoginErrorMessage);
      } else {
        setOutcome({
          title: "Sign-in failed",
          message: getCredentialLoginErrorMessage(loginError),
          severity: "error",
          onConfirm: () => requestAnimationFrame(() => userNameInputRef.current?.focus())
        });
      }
    } finally {
      setIsSubmitting(false);
    }
  };

  const submitTwoFactor = async (event: FormEvent) => {
    event.preventDefault();
    if (outcome) return;
    if (remainingCooldownSeconds > 0) {
      return;
    }

    setError(null);
    setAuthenticationCodeError(null);

    if (!twoFactor) {
      setError("Start login again before entering a two-factor code.");
      return;
    }

    if (remainingTwoFactorSeconds <= 0) {
      setError("The two-factor login session expired. Start sign-in again.");
      return;
    }

    const normalizedCode = normalizeSixDigitCode(code);
    if (!/^\d{6}$/.test(normalizedCode)) {
      setAuthenticationCodeError(AuthenticationCodeFeedback);
      requestAnimationFrame(() => twoFactorCodeInputRef.current?.focus());
      return;
    }

    setIsSubmitting(true);
    try {
      const result = await auth.completeTwoFactorLogin(twoFactor.sessionId, normalizedCode);
      if (result.requiresPasswordChange) {
        navigate("/change-password-required", { replace: true });
        return;
      }
      navigate(manifest.defaultAuthenticatedRoute, { replace: true });
    } catch (twoFactorError) {
      if (twoFactorError instanceof ApiError && twoFactorError.retryAfterSeconds && twoFactorError.retryAfterSeconds > 0) {
        setCooldownError(
          twoFactorError,
          setRemainingCooldownSeconds,
          setError,
          (error) => getSafeAuthOutcomeMessage(error, "The authentication code was not accepted. Check the code and try again.")
        );
      } else {
        if (twoFactorError instanceof ApiError && twoFactorError.status === 401) {
          setAuthenticationCodeError(AuthenticationCodeFeedback);
          requestAnimationFrame(() => twoFactorCodeInputRef.current?.focus());
        } else {
          const terminal = isTerminalAuthContextError(twoFactorError);
          setOutcome({
            title: "Verification unavailable",
            message: getSafeAuthOutcomeMessage(
              twoFactorError,
              terminal
                ? "The two-factor verification session is invalid or expired. Start sign-in again."
                : "Two-factor verification could not be completed. Try again."
            ),
            severity: "error",
            onConfirm: terminal
              ? () => {
                  restartSignIn();
                  requestAnimationFrame(() => userNameInputRef.current?.focus());
                }
              : () => requestAnimationFrame(() => twoFactorCodeInputRef.current?.focus())
          });
        }
      }
    } finally {
      setIsSubmitting(false);
    }
  };

  const requestTwoFactorReset = async () => {
    if (outcome) return;
    setError(null);
    setAuthenticationCodeError(null);

    if (!twoFactor) {
      setError("Start login again before requesting an authenticator reset.");
      return;
    }

    setIsResetRequesting(true);
    try {
      await auth.authClient.requestTwoFactorReset({
        twoFactorSessionId: twoFactor.sessionId,
        returnPath: authConfig.routes.resetAuthenticatorPath
      });
      setOutcome({
        title: "Reset requested",
        message: "If the account is eligible, reset instructions have been sent by email.",
        severity: "success",
        onConfirm: () => {
          restartSignIn();
          requestAnimationFrame(() => userNameInputRef.current?.focus());
        }
      });
    } catch (resetError) {
      const terminal = isTerminalAuthContextError(resetError);
      setOutcome({
        title: terminal ? "Reset unavailable" : "Reset request failed",
        message: getSafeAuthOutcomeMessage(
          resetError,
          terminal
            ? "The two-factor verification session is invalid or expired. Start sign-in again."
            : "The reset request could not be completed. Try again."
        ),
        severity: "error",
        onConfirm: terminal
          ? () => {
              restartSignIn();
              requestAnimationFrame(() => userNameInputRef.current?.focus());
            }
          : () => requestAnimationFrame(() => twoFactorCodeInputRef.current?.focus())
      });
    } finally {
      setIsResetRequesting(false);
    }
  };

  const submitTwoFactorEnrollment = async (event: FormEvent) => {
    event.preventDefault();
    if (outcome) return;
    setError(null);
    setAuthenticationCodeError(null);

    if (!twoFactorEnrollment) {
      setError("Start login again before setting up two-factor authentication.");
      return;
    }

    if (remainingEnrollmentSeconds <= 0) {
      setError("The two-factor setup session expired. Start sign-in again.");
      return;
    }

    const normalizedCode = normalizeSixDigitCode(enrollmentCode);
    if (!/^\d{6}$/.test(normalizedCode)) {
      setAuthenticationCodeError(AuthenticationCodeFeedback);
      requestAnimationFrame(() => enrollmentCodeInputRef.current?.focus());
      return;
    }

    setIsSubmitting(true);
    try {
      await auth.confirmTwoFactorEnrollment(twoFactorEnrollment.sessionId, normalizedCode);
      navigate(manifest.defaultAuthenticatedRoute, { replace: true });
    } catch (enrollmentError) {
      if (enrollmentError instanceof ApiError && enrollmentError.status === 401) {
        setAuthenticationCodeError(AuthenticationCodeFeedback);
        requestAnimationFrame(() => enrollmentCodeInputRef.current?.focus());
      } else {
        const terminal = isTerminalAuthContextError(enrollmentError);
        setOutcome({
          title: "Two-factor setup unavailable",
          message: getSafeAuthOutcomeMessage(
            enrollmentError,
            terminal
              ? "The two-factor setup session is invalid or expired. Start sign-in again."
              : "Two-factor setup could not be completed. Try again."
          ),
          severity: "error",
          onConfirm: terminal
            ? () => {
                restartSignIn();
                requestAnimationFrame(() => userNameInputRef.current?.focus());
              }
            : () => requestAnimationFrame(() => enrollmentCodeInputRef.current?.focus())
        });
      }
    } finally {
      setIsSubmitting(false);
    }
  };

  const restartSignIn = () => {
    setError(null);
    setAuthenticationCodeError(null);
    setTwoFactor(null);
    setTwoFactorEnrollment(null);
    setEnrollmentSetup(null);
    setCode("");
    setEnrollmentCode("");
    setOutcome(null);
    setIsEnrollmentSetupLoading(false);
    setRemainingCooldownSeconds(0);
  };

  const pageCopy = twoFactorEnrollment
    ? authConfig.pages.twoFactorEnrollment
    : twoFactor
      ? authConfig.pages.twoFactorChallenge
      : authConfig.pages.signIn;

  return (
    <AuthPageShell
      manifest={manifest}
      title={pageCopy.title ?? authConfig.pages.signIn.title}
      subtitle={pageCopy.subtitle}
      icon={<ShieldCheck className="h-5 w-5" aria-hidden="true" />}
      cardSize={twoFactorEnrollment ? "wide" : "default"}
      showBrandSummary={!twoFactor && !twoFactorEnrollment}
    >
      {error ? <Alert className="mb-4" severity="error" title="Login failed" message={error} /> : null}
      {remainingCooldownSeconds > 0 ? (
        <div data-testid="auth-cooldown" role="status" aria-live="polite">
          <Alert
            className="mb-4"
            severity="info"
            title="Please wait"
            message={`Please wait ${formatCooldown(remainingCooldownSeconds)} and try again.`}
          />
        </div>
      ) : null}
      {twoFactor?.message ? (
        <Alert className="mb-4" severity="info" title="Two-factor required" message={twoFactor.message} />
      ) : null}
      {twoFactorEnrollment?.message ? (
        <Alert className="mb-4" severity="info" title="Two-factor setup required" message={twoFactorEnrollment.message} />
      ) : null}
      {twoFactorEnrollment ? (
        <TwoFactorEnrollmentPanel
          authCodeLabel={authConfig.fields.authenticationCodeLabel}
          backLabel={authConfig.actions.backToSignInLabel}
          code={enrollmentCode}
          error={authenticationCodeError ?? undefined}
          completeSetupLabel={authConfig.actions.completeSetupLabel}
          isExpired={remainingEnrollmentSeconds <= 0}
          isLoadingSetup={isEnrollmentSetupLoading}
          isSubmitting={isSubmitting}
          remainingSeconds={remainingEnrollmentSeconds}
          setup={enrollmentSetup}
          codeInputRef={enrollmentCodeInputRef}
          onBack={restartSignIn}
          onCodeChange={(value) => {
            setEnrollmentCode(value);
            setAuthenticationCodeError(null);
          }}
          onSubmit={submitTwoFactorEnrollment}
        />
      ) : twoFactor ? (
        <form className="grid gap-4" onSubmit={submitTwoFactor}>
          <div className="flex items-center gap-2 rounded-[var(--foundation-radius-control)] bg-[var(--foundation-color-primary-soft)] px-3 py-2 text-sm text-[var(--foundation-color-primary)]" aria-live="polite">
            <TimerReset className="h-4 w-4" />
            <span data-testid="twofactor-countdown">
              {remainingTwoFactorSeconds <= 0 ? "Login session expired" : `${remainingTwoFactorSeconds}s remaining`}
            </span>
          </div>
          <TextInput
            inputRef={twoFactorCodeInputRef}
            label={authConfig.fields.authenticationCodeLabel}
            value={code}
            error={authenticationCodeError ?? undefined}
            onChange={(event) => {
              setCode(event.target.value);
              setAuthenticationCodeError(null);
            }}
            autoComplete="one-time-code"
            inputMode="numeric"
            placeholder="123 456"
            disabled={remainingTwoFactorSeconds <= 0 || remainingCooldownSeconds > 0}
            autoFocus
            data-testid="twofactor-code-input"
          />
          <div className="flex gap-3">
            <AuthPrimarySubmitAction
              className="flex-1"
              isLoading={isSubmitting}
              disabled={remainingTwoFactorSeconds <= 0 || remainingCooldownSeconds > 0}
              data-testid="twofactor-submit"
            >
              {authConfig.actions.verifyLabel}
            </AuthPrimarySubmitAction>
            <AuthBackAction
              label={authConfig.actions.backToSignInLabel}
              onClick={restartSignIn}
              testId="twofactor-back"
            />
          </div>
          <div className="border-t border-[var(--foundation-color-neutral-border)] pt-4">
            <p className="mb-3 text-sm font-semibold text-[var(--foundation-color-text)]">
              In case your authenticator code is not working:
            </p>
            {authConfig.helpDialogs.twoFactorChallenge ? (
              <AuthHelpDialog
                config={authConfig.helpDialogs.twoFactorChallenge}
                onAction={(actionId) =>
                  actionId === RequestAuthenticatorResetHelpActionId
                    ? requestTwoFactorReset()
                    : undefined
                }
                showDivider={false}
                testIdPrefix="foundation-twofactor-help"
                triggerVariant="info"
              />
            ) : (
              <Button
                type="button"
                variant="secondary"
                icon={<Mail className="h-4 w-4" />}
                isLoading={isResetRequesting}
                onClick={requestTwoFactorReset}
                data-testid="twofactor-reset-request"
              >
                {authConfig.actions.resetAuthenticatorLabel}
              </Button>
            )}
          </div>
        </form>
      ) : (
        <form className="grid gap-4" onSubmit={submitCredentials}>
          {unsupportedExternalProviders.length > 0 ? (
            <div className="grid gap-2" aria-label="External sign-in options">
              {unsupportedExternalProviders.map((provider) => (
                <UnsupportedExternalProviderButton
                  key={provider.id}
                  id={provider.id}
                  label={provider.label}
                  message={provider.unsupportedMessage}
                />
              ))}
              <div className="flex items-center gap-3 text-xs font-semibold uppercase text-[var(--foundation-color-text-muted)]">
                <span className="h-px flex-1 bg-[var(--foundation-color-neutral-border)]" aria-hidden="true" />
                <span>or</span>
                <span className="h-px flex-1 bg-[var(--foundation-color-neutral-border)]" aria-hidden="true" />
              </div>
            </div>
          ) : null}
          <TextInput
            inputRef={userNameInputRef}
            label={authConfig.fields.userNameOrEmailLabel}
            value={userNameOrEmail}
            onChange={(event) => setUserNameOrEmail(event.target.value)}
            autoComplete="username"
            autoFocus
            disabled={remainingCooldownSeconds > 0}
            data-testid="username-input"
          />
          <PasswordInput
            label={authConfig.fields.passwordLabel}
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            autoComplete="current-password"
            disabled={remainingCooldownSeconds > 0}
            data-testid="password-input"
          />
          <div
            className={
              showRememberMePlaceholder
                ? "flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between"
                : "flex justify-end"
            }
          >
            {showRememberMePlaceholder ? (
              <UnsupportedRememberMeOption
                label={authConfig.options.rememberMe.label}
                message={authConfig.options.rememberMe.unsupportedMessage}
              />
            ) : null}
            <Link
              className="text-sm font-medium text-[var(--foundation-color-primary)] hover:text-[var(--foundation-color-primary-hover)]"
              to={authConfig.routes.forgotPasswordPath}
            >
              {authConfig.actions.forgotPasswordLabel}
            </Link>
          </div>
          <AuthPrimarySubmitAction isLoading={isSubmitting} disabled={remainingCooldownSeconds > 0} data-testid="credentials-submit">
            {authConfig.actions.signInLabel}
          </AuthPrimarySubmitAction>
          {showRegistrationPlaceholder ? (
            <UnsupportedRegistrationOption
              label={authConfig.options.registration.label}
              message={authConfig.options.registration.unsupportedMessage}
            />
          ) : null}
        </form>
      )}
      {authConfig.limitedSessionDownload && hasActiveLimitedSession && !outcome ? (
        <AuthLimitedSessionDownload
          label={authConfig.limitedSessionDownload.label ?? "User Guide"}
          title={authConfig.limitedSessionDownload.title ?? "User Guide"}
          description={
            authConfig.limitedSessionDownload.description ??
            "Download the user guide for help using this application."
          }
          fileName={authConfig.limitedSessionDownload.fileName ?? "User_Guide.pdf"}
          fileMeta={authConfig.limitedSessionDownload.fileMeta ?? "PDF"}
          onDownload={() =>
            auth.authClient.downloadLimitedSessionResource(
              authConfig.limitedSessionDownload!.endpoint,
              authConfig.limitedSessionDownload!.key,
              twoFactor
                ? { twoFactorSessionId: twoFactor.sessionId }
                : { twoFactorEnrollmentSessionId: twoFactorEnrollment!.sessionId }
            )
          }
        />
      ) : null}
      <AuthOutcomeDialog
        isOpen={Boolean(outcome)}
        title={outcome?.title ?? ""}
        message={outcome?.message ?? ""}
        severity={outcome?.severity ?? "error"}
        onConfirm={() => {
          const action = outcome?.onConfirm;
          setOutcome(null);
          action?.();
        }}
      />
    </AuthPageShell>
  );
}

function UnsupportedExternalProviderButton({
  id,
  label,
  message
}: {
  id: string;
  label: string;
  message: string;
}) {
  const messageId = `foundation-auth-provider-${toAuthOptionTestId(id)}-message`;

  return (
    <div className="grid gap-1" data-testid={`foundation-auth-provider-${toAuthOptionTestId(id)}-placeholder`}>
      <button
        type="button"
        className="w-full rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface-muted)] px-3 py-2 text-sm font-semibold text-[var(--foundation-color-text-muted)] opacity-80"
        aria-disabled="true"
        aria-describedby={messageId}
        data-testid={`foundation-auth-provider-${toAuthOptionTestId(id)}`}
        onClick={preventUnsupportedAuthAction}
      >
        {label}
      </button>
      <p id={messageId} className="text-xs text-[var(--foundation-color-text-subtle)]">
        {message}
      </p>
    </div>
  );
}

function UnsupportedRememberMeOption({ label, message }: { label: string; message: string }) {
  return (
    <div className="grid gap-1" data-testid="foundation-auth-remember-placeholder">
      <label className="flex items-center gap-2 text-sm font-medium text-[var(--foundation-color-text-muted)]">
        <input
          type="checkbox"
          className="h-4 w-4 rounded border-[var(--foundation-color-control-border)]"
          disabled
          aria-describedby="foundation-auth-remember-message"
          data-testid="foundation-auth-remember-checkbox"
        />
        <span>{label}</span>
      </label>
      <p id="foundation-auth-remember-message" className="pl-6 text-xs text-[var(--foundation-color-text-subtle)]">
        {message}
      </p>
    </div>
  );
}

function UnsupportedRegistrationOption({ label, message }: { label: string; message: string }) {
  return (
    <div
      className="border-t border-[var(--foundation-color-neutral-border)] pt-4 text-center"
      data-testid="foundation-auth-registration-placeholder"
    >
      <button
        type="button"
        className="text-sm font-semibold text-[var(--foundation-color-text-muted)]"
        aria-disabled="true"
        aria-describedby="foundation-auth-registration-message"
        data-testid="foundation-auth-registration-action"
        onClick={preventUnsupportedAuthAction}
      >
        {label}
      </button>
      <p id="foundation-auth-registration-message" className="mt-1 text-xs text-[var(--foundation-color-text-subtle)]">
        {message}
      </p>
    </div>
  );
}

function preventUnsupportedAuthAction(event: MouseEvent<HTMLButtonElement>) {
  event.preventDefault();
  event.stopPropagation();
}

function toAuthOptionTestId(value: string) {
  return value.toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "") || "provider";
}

function getCredentialLoginErrorMessage(error: unknown) {
  if (error instanceof ApiError && error.status === 401) {
    return "Invalid user name or password.";
  }

  return getSafeAuthOutcomeMessage(error, "Sign-in could not be completed. Try again.");
}

function setCooldownError(
  error: unknown,
  setRemainingCooldownSeconds: (seconds: number) => void,
  setError: (message: string | null) => void,
  fallback: (error: unknown) => string
) {
  if (error instanceof ApiError && error.status === 429 && error.retryAfterSeconds) {
    setRemainingCooldownSeconds(error.retryAfterSeconds);
    setError(null);
    return;
  }

  setError(fallback(error));
}

function formatCooldown(seconds: number) {
  const wholeSeconds = Math.max(1, Math.floor(seconds));
  const minutes = Math.floor(wholeSeconds / 60);
  const remainderSeconds = wholeSeconds % 60;
  return minutes > 0 ? `${minutes}m ${remainderSeconds}s` : `${remainderSeconds}s`;
}

type TwoFactorEnrollmentPanelProps = {
  authCodeLabel: string;
  backLabel: string;
  code: string;
  completeSetupLabel: string;
  error?: string;
  isExpired: boolean;
  isLoadingSetup: boolean;
  isSubmitting: boolean;
  remainingSeconds: number;
  setup: TwoFactorSetupDto | null;
  codeInputRef?: Ref<HTMLInputElement>;
  onBack: () => void;
  onCodeChange: (value: string) => void;
  onSubmit: (event: FormEvent) => void;
};

function TwoFactorEnrollmentPanel({
  authCodeLabel,
  backLabel,
  code,
  completeSetupLabel,
  error,
  isExpired,
  isLoadingSetup,
  isSubmitting,
  remainingSeconds,
  setup,
  codeInputRef,
  onBack,
  onCodeChange,
  onSubmit
}: TwoFactorEnrollmentPanelProps) {
  const canSubmit = Boolean(setup?.sharedKey) && !isLoadingSetup && !isExpired;

  return (
    <form className="grid gap-4" onSubmit={onSubmit}>
      <div className="grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-neutral-border)] bg-[var(--foundation-color-surface-muted)] p-4">
        <div className="flex items-start gap-3">
          <Smartphone className="mt-0.5 h-5 w-5 text-[var(--foundation-color-primary)]" />
          <div>
            <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Authenticator setup</h3>
            <p className="text-sm text-[var(--foundation-color-text-subtle)]">
              Add a new authenticator entry and use the manual setup key below.
            </p>
          </div>
        </div>

        {isLoadingSetup ? (
          <div className="rounded-[var(--foundation-radius-control)] border border-dashed border-[var(--foundation-color-control-border)] px-3 py-4 text-sm text-[var(--foundation-color-text-subtle)]" data-testid="enrollment-setup-loading">
            Loading authenticator setup...
          </div>
        ) : setup?.sharedKey ? (
          <div className="grid gap-3">
            <div className="grid gap-2 sm:grid-cols-[auto_minmax(0,1fr)] sm:items-start">
              <TwoFactorQrCode value={setup.authenticatorUri} testId="enrollment-authenticator-qr" />
              <p className="text-xs text-[var(--foundation-color-text-subtle)]">
                Scan the QR code with an authenticator app, or use the manual setup key.
              </p>
            </div>
            <div className="grid gap-1">
              <span className="text-xs font-semibold uppercase text-[var(--foundation-color-text-muted)]">Manual setup key</span>
              <code className="break-all rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] px-3 py-2 text-sm font-semibold text-[var(--foundation-color-text)]" data-testid="enrollment-manual-key">
                {setup.sharedKey}
              </code>
            </div>
          </div>
        ) : (
          <Alert severity="warning" message="Authenticator setup is not available. Restart sign-in to request a fresh setup session." />
        )}
      </div>

      <div className="flex items-center gap-2 rounded-[var(--foundation-radius-control)] bg-[var(--foundation-color-primary-soft)] px-3 py-2 text-sm text-[var(--foundation-color-primary)]" aria-live="polite">
        <TimerReset className="h-4 w-4" />
        <span data-testid="enrollment-countdown">
          {isExpired ? "Setup session expired" : `${remainingSeconds}s remaining`}
        </span>
      </div>

      <TextInput
        inputRef={codeInputRef}
        key={canSubmit ? "enrollment-code-ready" : "enrollment-code-pending"}
        label={authCodeLabel}
        value={code}
        error={error}
        onChange={(event) => onCodeChange(event.target.value)}
        autoComplete="one-time-code"
        inputMode="numeric"
        placeholder="123 456"
        disabled={!canSubmit}
        autoFocus={canSubmit}
        data-testid="enrollment-code-input"
      />

      <div className="flex gap-3">
        <AuthPrimarySubmitAction
          className="flex-1"
          isLoading={isSubmitting}
          disabled={!canSubmit}
          data-testid="enrollment-submit"
        >
          {completeSetupLabel}
        </AuthPrimarySubmitAction>
        <AuthBackAction label={backLabel} onClick={onBack} testId="enrollment-back" />
      </div>
    </form>
  );
}

function resolveCountdownSeconds(value: number | null | undefined) {
  return Number.isFinite(value) && value && value > 0
    ? Math.floor(value)
    : DefaultTwoFactorCountdownSeconds;
}

function normalizeSixDigitCode(value: string) {
  return value.replace(/\s+/g, "").trim();
}
