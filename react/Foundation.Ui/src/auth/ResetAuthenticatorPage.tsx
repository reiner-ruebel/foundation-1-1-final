import { KeyRound, Smartphone, TimerReset } from "lucide-react";
import { useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { useLocation, useNavigate, useSearchParams } from "react-router-dom";
import { Alert } from "../components/Alert";
import { TextInput } from "../components/TextInput";
import type { FoundationAppManifest } from "../types/appManifest";
import { AuthActionRow, AuthPageShell, AuthPrimarySubmitAction } from "./AuthPageShell";
import { AuthOutcomeDialog, type AuthOutcomeSeverity } from "./AuthOutcomeDialog";
import { getSafeAuthOutcomeMessage, isTerminalAuthContextError } from "./authOutcomeErrors";
import { resolveFoundationAuthConfig } from "./authPageConfig";
import type { TwoFactorResetSetupDto } from "./authTypes";
import { TwoFactorQrCode } from "./TwoFactorQrCode";
import { useAuth } from "./useAuth";

const DefaultResetCountdownSeconds = 120;

export type ResetAuthenticatorPageProps = {
  manifest: FoundationAppManifest;
  loginPath?: string;
};

export function ResetAuthenticatorPage({ manifest, loginPath }: ResetAuthenticatorPageProps) {
  const { authClient } = useAuth();
  const authConfig = resolveFoundationAuthConfig(manifest);
  const resolvedLoginPath = loginPath ?? authConfig.routes.loginPath;
  const location = useLocation();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const userId = searchParams.get("userId") ?? "";
  const resetValue = searchParams.get("resetValue") ?? "";
  const hasResetContext = useMemo(() => Boolean(userId && resetValue), [resetValue, userId]);
  const [setup, setSetup] = useState<TwoFactorResetSetupDto | null>(null);
  const [setupSessionId, setSetupSessionId] = useState<string | null>(null);
  const [remainingSeconds, setRemainingSeconds] = useState(DefaultResetCountdownSeconds);
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [isLoadingSetup, setIsLoadingSetup] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const codeInputRef = useRef<HTMLInputElement>(null);
  const [outcome, setOutcome] = useState<{
    title: string;
    message: string;
    severity: AuthOutcomeSeverity;
    onConfirm: () => void;
  } | null>(null);
  const setupLoadRef = useRef<{
    authClient: typeof authClient;
    userId: string;
    resetValue: string;
    promise: Promise<TwoFactorResetSetupDto>;
  } | null>(null);
  const isExpired = remainingSeconds <= 0;
  const canEnterCode = Boolean(setupSessionId) && !isExpired && !isLoadingSetup && !outcome;

  useEffect(() => {
    if (!hasResetContext) {
      return;
    }

    let cancelled = false;
    setError(null);
    setSetup(null);
    setSetupSessionId(null);
    setIsLoadingSetup(true);

    let setupLoad = setupLoadRef.current;
    if (
      !setupLoad ||
      setupLoad.authClient !== authClient ||
      setupLoad.userId !== userId ||
      setupLoad.resetValue !== resetValue
    ) {
      setupLoad = {
        authClient,
        userId,
        resetValue,
        promise: authClient.getTwoFactorResetSetup({ userId, resetValue })
      };
      setupLoadRef.current = setupLoad;
    }

    const setupPromise = setupLoad.promise;
    setupPromise
      .then((result) => {
        if (cancelled) {
          return;
        }

        setSetup(result);
        setSetupSessionId(result.twoFactorResetSetupSessionId ?? null);
        setRemainingSeconds(resolveCountdownSeconds(result.twoFactorCountdownSeconds));
      })
      .catch((setupError) => {
        if (!cancelled) {
          setOutcome({
            title: "Reset link unavailable",
            message: getSafeAuthOutcomeMessage(
              setupError,
              "The authenticator reset link is invalid or expired. Request a new reset link."
            ),
            severity: "error",
            onConfirm: () => navigate(resolvedLoginPath, { replace: true })
          });
        }
        if (setupLoadRef.current?.promise === setupPromise) {
          setupLoadRef.current = null;
        }
      })
      .finally(() => {
        if (!cancelled) {
          setIsLoadingSetup(false);
        }
      });

    return () => {
      cancelled = true;
    };
  }, [authClient, hasResetContext, navigate, resetValue, resolvedLoginPath, userId]);

  useEffect(() => {
    if (!setupSessionId) {
      return;
    }

    const timer = window.setInterval(() => {
      setRemainingSeconds((current) => Math.max(0, current - 1));
    }, 1000);

    return () => window.clearInterval(timer);
  }, [setupSessionId]);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (outcome) return;
    setError(null);

    if (!setupSessionId) {
      setError("Use the latest authenticator reset link before confirming a code.");
      return;
    }

    if (isExpired) {
      setError("The authenticator reset session expired. Request a new reset link.");
      return;
    }

    const normalizedCode = normalizeSixDigitCode(code);
    if (!/^\d{6}$/.test(normalizedCode)) {
      setError("Enter the six-digit code from your authenticator app.");
      return;
    }

    setIsSubmitting(true);
    try {
      await authClient.confirmTwoFactorReset({
        twoFactorResetSetupSessionId: setupSessionId,
        code: normalizedCode
      });
      setCode("");
      setSetup(null);
      setSetupSessionId(null);
      navigate(location.pathname, { replace: true });
      setOutcome({
        title: "Authenticator reset",
        message: "Your authenticator has been reset. Sign in again with the new authenticator.",
        severity: "success",
        onConfirm: () => navigate(resolvedLoginPath, { replace: true })
      });
    } catch (confirmError) {
      const terminal = isTerminalAuthContextError(confirmError);
      setOutcome({
        title: terminal ? "Reset session unavailable" : "Code not accepted",
        message: getSafeAuthOutcomeMessage(
          confirmError,
          terminal
            ? "The authenticator reset session is invalid or expired. Request a new reset link."
            : "The authentication code was not accepted. Check the code and try again."
        ),
        severity: "error",
        onConfirm: terminal
          ? () => navigate(resolvedLoginPath, { replace: true })
          : () => requestAnimationFrame(() => codeInputRef.current?.focus())
      });
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <AuthPageShell
      manifest={manifest}
      title={authConfig.pages.resetAuthenticator.title ?? "Reset authenticator"}
      subtitle={authConfig.pages.resetAuthenticator.subtitle}
      icon={<KeyRound className="size-5" aria-hidden="true" />}
      cardSize={setup?.sharedKey ? "wide" : "default"}
    >
      {!hasResetContext ? (
        <Alert
          className="mb-4"
          severity="warning"
          title="Reset link unavailable"
          message="Use the latest authenticator reset link from your mailbox or delivery outbox."
        />
      ) : null}
      {error ? <Alert className="mb-4" severity="error" title="Reset failed" message={error} /> : null}
      <form className="grid gap-4" onSubmit={submit}>
          <div className="grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-neutral-border)] bg-[var(--foundation-color-surface-muted)] p-4">
            <div className="flex items-start gap-3">
              <Smartphone className="mt-0.5 h-5 w-5 text-[var(--foundation-color-primary)]" />
              <div>
                <h2 className="text-sm font-semibold text-[var(--foundation-color-text)]">New authenticator setup</h2>
                <p className="text-sm text-[var(--foundation-color-text-subtle)]">
                  Add a new authenticator entry and use the manual setup key below.
                </p>
              </div>
            </div>

            {isLoadingSetup ? (
              <div className="rounded-[var(--foundation-radius-control)] border border-dashed border-[var(--foundation-color-control-border)] px-3 py-4 text-sm text-[var(--foundation-color-text-subtle)]" data-testid="reset-authenticator-setup-loading">
                Loading authenticator setup...
              </div>
            ) : setup?.sharedKey ? (
              <div className="grid gap-3">
                <div className="grid gap-2 sm:grid-cols-[auto_minmax(0,1fr)] sm:items-start">
                  <TwoFactorQrCode value={setup.authenticatorUri} testId="reset-authenticator-qr" />
                  <p className="text-xs text-[var(--foundation-color-text-subtle)]">
                    Scan the QR code with an authenticator app, or use the manual setup key.
                  </p>
                </div>
                <div className="grid gap-1">
                  <span className="text-xs font-semibold uppercase text-[var(--foundation-color-text-muted)]">Manual setup key</span>
                  <code className="break-all rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] px-3 py-2 text-sm font-semibold text-[var(--foundation-color-text)]" data-testid="reset-authenticator-manual-key">
                    {setup.sharedKey}
                  </code>
                </div>
              </div>
            ) : (
              <Alert severity="warning" message="Authenticator setup is not available. Request a new reset link." />
            )}
          </div>

          <div className="flex items-center gap-2 rounded-[var(--foundation-radius-control)] bg-[var(--foundation-color-primary-soft)] px-3 py-2 text-sm text-[var(--foundation-color-primary)]" aria-live="polite">
            <TimerReset className="h-4 w-4" />
            <span data-testid="reset-authenticator-countdown">
              {isExpired ? "Reset session expired" : `${remainingSeconds}s remaining`}
            </span>
          </div>

          <TextInput
            inputRef={codeInputRef}
            key={canEnterCode ? "reset-authenticator-code-ready" : "reset-authenticator-code-pending"}
            label={authConfig.fields.authenticationCodeLabel}
            value={code}
            onChange={(event) => setCode(event.target.value)}
            autoComplete="one-time-code"
            inputMode="numeric"
            placeholder="123 456"
            disabled={!canEnterCode}
            autoFocus={canEnterCode}
            data-testid="reset-authenticator-code-input"
          />

          <AuthActionRow backLink={{ href: resolvedLoginPath, label: authConfig.actions.backToSignInLabel }}>
            <AuthPrimarySubmitAction
              isLoading={isSubmitting}
              disabled={!canEnterCode}
              data-testid="reset-authenticator-submit"
            >
              {authConfig.actions.completeResetLabel}
            </AuthPrimarySubmitAction>
          </AuthActionRow>
      </form>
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

function resolveCountdownSeconds(value: number | null | undefined) {
  return Number.isFinite(value) && value && value > 0
    ? Math.floor(value)
    : DefaultResetCountdownSeconds;
}

function normalizeSixDigitCode(value: string) {
  return value.replace(/\s+/g, "").trim();
}
