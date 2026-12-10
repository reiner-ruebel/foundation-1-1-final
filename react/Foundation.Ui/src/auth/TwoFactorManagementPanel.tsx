import { RotateCcw, ShieldCheck, Smartphone } from "lucide-react";
import { useCallback, useEffect, useMemo, useState, type FormEvent } from "react";
import { getApiErrorMessage } from "../api/apiErrors";
import { Alert } from "../components/Alert";
import { Button } from "../components/Button";
import { Card } from "../components/Card";
import { LoadingState } from "../components/LoadingState";
import { StatusBadge } from "../components/StatusBadge";
import { TextInput } from "../components/TextInput";
import type {
  ConfirmTwoFactorSetupRequestDto,
  CurrentUserTwoFactorStatusDto,
  TwoFactorSetupDto
} from "./authTypes";
import { TwoFactorQrCode } from "./TwoFactorQrCode";
import { useAuth } from "./useAuth";
import { AuthPrimarySubmitAction } from "./AuthPageShell";

export type TwoFactorManagementPanelProps = {
  className?: string;
  onGetStatus?: () => Promise<CurrentUserTwoFactorStatusDto>;
  onGetSetup?: () => Promise<TwoFactorSetupDto>;
  onConfirmSetup?: (request: ConfirmTwoFactorSetupRequestDto) => Promise<void>;
  onResetAction?: () => Promise<void>;
};

export function TwoFactorManagementPanel({
  className,
  onGetStatus,
  onGetSetup,
  onConfirmSetup,
  onResetAction
}: TwoFactorManagementPanelProps) {
  const auth = useAuth();
  const [status, setStatus] = useState<CurrentUserTwoFactorStatusDto | null>(null);
  const [setup, setSetup] = useState<TwoFactorSetupDto | null>(null);
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);
  const [isLoadingStatus, setIsLoadingStatus] = useState(true);
  const [isLoadingSetup, setIsLoadingSetup] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [isResetting, setIsResetting] = useState(false);
  const statusBadges = useMemo(() => buildTwoFactorStatusBadges(status), [status]);

  const loadStatus = useCallback(async () => {
    setIsLoadingStatus(true);
    setError(null);

    try {
      const load = onGetStatus ?? auth.authClient.getTwoFactorStatus.bind(auth.authClient);
      setStatus(await load());
    } catch (requestError) {
      setError(getApiErrorMessage(requestError));
    } finally {
      setIsLoadingStatus(false);
    }
  }, [auth.authClient, onGetStatus]);

  useEffect(() => {
    void loadStatus();
  }, [loadStatus]);

  const beginSetup = async () => {
    setIsLoadingSetup(true);
    setError(null);
    setSuccessMessage(null);

    try {
      const load = onGetSetup ?? auth.authClient.getTwoFactorSetup.bind(auth.authClient);
      setSetup(await load());
      setCode("");
    } catch (requestError) {
      setError(getApiErrorMessage(requestError));
    } finally {
      setIsLoadingSetup(false);
    }
  };

  const submitSetup = async (event: FormEvent) => {
    event.preventDefault();
    setError(null);
    setSuccessMessage(null);

    const normalizedCode = normalizeSixDigitCode(code);
    if (!/^\d{6}$/.test(normalizedCode)) {
      setError("Enter the six-digit code from your authenticator app.");
      return;
    }

    setIsSubmitting(true);
    try {
      const confirm = onConfirmSetup ?? auth.authClient.confirmTwoFactorSetup.bind(auth.authClient);
      await confirm({ code: normalizedCode });
      setCode("");
      setSetup(null);
      setSuccessMessage("Authenticator setup completed.");
      await loadStatus();
    } catch (requestError) {
      setError(getApiErrorMessage(requestError));
    } finally {
      setIsSubmitting(false);
    }
  };

  const startReset = async () => {
    setIsResetting(true);
    setError(null);

    try {
      const action = onResetAction ?? auth.logout;
      await action();
    } catch (requestError) {
      setError(getApiErrorMessage(requestError));
    } finally {
      setIsResetting(false);
    }
  };

  return (
    <Card className={className} title="Two-factor authentication" description="Manage authenticator enrollment for this account.">
      <div className="grid gap-4" data-testid="foundation-two-factor-management-panel">
        {isLoadingStatus ? (
          <LoadingState label="Loading two-factor status" />
        ) : status ? (
          <>
            <div className="flex flex-wrap items-center gap-2">
              {statusBadges.map((badge) => (
                <StatusBadge key={badge.label} label={badge.label} severity={badge.severity} />
              ))}
            </div>
            {status.policyRequiresTwoFactor ? (
              <Alert severity="info" message="Current policy requires authenticator 2FA for eligible users, so disabling 2FA is not available." />
            ) : null}
            {status.isRequired && !status.isEnrolled ? (
              <Alert severity="warning" message="Authenticator setup is required before this account can complete future sign-ins." />
            ) : null}
          </>
        ) : null}

        {error ? <Alert severity="error" title="Two-factor update failed" message={error} /> : null}
        {successMessage ? <Alert severity="success" title="Two-factor updated" message={successMessage} /> : null}

        {status?.canSetup && !setup ? (
          <div>
            <Button
              type="button"
              icon={<Smartphone className="size-4" aria-hidden="true" />}
              onClick={beginSetup}
              isLoading={isLoadingSetup}
              data-testid="foundation-two-factor-setup-start"
            >
              Set up authenticator
            </Button>
          </div>
        ) : null}

        {setup ? (
          <form className="grid gap-4" onSubmit={submitSetup}>
            <div className="grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-neutral-border)] bg-[var(--foundation-color-surface-muted)] p-4">
              <div className="flex items-start gap-3">
                <ShieldCheck className="mt-0.5 size-5 text-[var(--foundation-color-primary)]" aria-hidden="true" />
                <div>
                  <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Authenticator setup</h3>
                  <p className="text-sm text-[var(--foundation-color-text-subtle)]">
                    Scan the QR code with an authenticator app, or use the manual setup key.
                  </p>
                </div>
              </div>
              <div className="grid gap-3 sm:grid-cols-[auto_minmax(0,1fr)] sm:items-start">
                <TwoFactorQrCode value={setup.authenticatorUri} testId="foundation-two-factor-settings-qr" />
                <div className="grid gap-1">
                  <span className="text-xs font-semibold uppercase text-[var(--foundation-color-text-muted)]">Manual setup key</span>
                  <code
                    className="break-all rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] px-3 py-2 text-sm font-semibold text-[var(--foundation-color-text)]"
                    data-testid="foundation-two-factor-settings-manual-key"
                  >
                    {setup.sharedKey}
                  </code>
                </div>
              </div>
            </div>
            <TextInput
              label="Authentication code"
              value={code}
              autoComplete="one-time-code"
              inputMode="numeric"
              placeholder="123 456"
              data-testid="foundation-two-factor-settings-code"
              onChange={(event) => setCode(event.target.value)}
            />
            <div className="flex flex-wrap gap-2">
              <AuthPrimarySubmitAction
                isLoading={isSubmitting}
                disabled={!setup.sharedKey}
                data-testid="foundation-two-factor-settings-confirm"
              >
                Complete setup
              </AuthPrimarySubmitAction>
              <Button type="button" variant="secondary" onClick={() => setSetup(null)}>
                Cancel
              </Button>
            </div>
          </form>
        ) : null}

        {status?.isEnrolled ? (
          <div className="grid gap-3 rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-4">
            <div>
              <h3 className="text-sm font-semibold text-[var(--foundation-color-text)]">Reset authenticator</h3>
              <p className="mt-1 text-sm text-[var(--foundation-color-text-subtle)]">
                To re-enroll, sign out and use Reset authenticator during the two-factor verification step.
              </p>
            </div>
            <div>
              <Button
                type="button"
                variant="secondary"
                icon={<RotateCcw className="size-4" aria-hidden="true" />}
                isLoading={isResetting}
                onClick={startReset}
                data-testid="foundation-two-factor-reset-signout"
              >
                Sign out for reset
              </Button>
            </div>
          </div>
        ) : null}
      </div>
    </Card>
  );
}

function buildTwoFactorStatusBadges(status: CurrentUserTwoFactorStatusDto | null) {
  if (!status) {
    return [];
  }

  return [
    status.isRequired
      ? { label: "2FA required", severity: "warning" as const }
      : { label: "2FA optional", severity: "neutral" as const },
    status.isEnrolled
      ? { label: "Authenticator enrolled", severity: "success" as const }
      : { label: "Authenticator not enrolled", severity: status.isRequired ? "error" as const : "neutral" as const }
  ];
}

function normalizeSixDigitCode(value: string) {
  return value.replace(/\s+/g, "").trim();
}
