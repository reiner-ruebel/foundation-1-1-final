import { UserCheck } from "lucide-react";
import { useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { useLocation, useNavigate, useSearchParams } from "react-router-dom";
import { ApiError } from "../api/apiErrors";
import { Alert } from "../components/Alert";
import { Button } from "../components/Button";
import { PasswordInput } from "../components/PasswordInput";
import type { FoundationAppManifest } from "../types/appManifest";
import { AuthActionRow, AuthBackAction, AuthPageShell, AuthPrimarySubmitAction } from "./AuthPageShell";
import { AuthOutcomeDialog, type AuthOutcomeSeverity } from "./AuthOutcomeDialog";
import { getSafeAuthOutcomeMessage, isTerminalAuthContextError } from "./authOutcomeErrors";
import { PasswordPolicyGuidance } from "./PasswordPolicyGuidance";
import { resolveFoundationAuthConfig } from "./authPageConfig";
import { useAuth } from "./useAuth";

export type ActivateAccountPageProps = {
  manifest: FoundationAppManifest;
  loginPath?: string;
};

const invalidActivationMessage =
  "This activation link is unavailable. Ask your administrator for a new invitation.";

export function ActivateAccountPage({ manifest, loginPath }: ActivateAccountPageProps) {
  const { authClient } = useAuth();
  const authConfig = resolveFoundationAuthConfig(manifest);
  const resolvedLoginPath = loginPath ?? authConfig.routes.loginPath;
  const location = useLocation();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const userId = searchParams.get("userId") ?? "";
  const token = searchParams.get("token") ?? "";
  const hasActivationContext = useMemo(() => Boolean(userId && token), [token, userId]);
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const newPasswordRef = useRef<HTMLInputElement>(null);
  const [outcome, setOutcome] = useState<{
    title: string;
    message: string;
    severity: AuthOutcomeSeverity;
    onConfirm: () => void;
  } | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [policy, setPolicy] = useState<import("./authTypes").PasswordPolicyDto | null>(null);
  const [isPolicyLoading, setIsPolicyLoading] = useState(hasActivationContext);
  const [policyLoadFailed, setPolicyLoadFailed] = useState(false);
  const [policyLoadTerminal, setPolicyLoadTerminal] = useState(false);
  const [policyLoadAttempt, setPolicyLoadAttempt] = useState(0);

  useEffect(() => {
    if (!hasActivationContext) {
      setPolicy(null);
      setIsPolicyLoading(false);
      setPolicyLoadFailed(false);
      setPolicyLoadTerminal(false);
      return;
    }
    let active = true;
    setPolicy(null);
    setIsPolicyLoading(true);
    setPolicyLoadFailed(false);
    setPolicyLoadTerminal(false);
    const getPolicy = authClient.getActivationPasswordPolicy;
    if (!getPolicy) {
      setIsPolicyLoading(false);
      setPolicyLoadFailed(true);
      return;
    }
    getPolicy.call(authClient, { userId, proof: token })
      .then((value) => { if (active) setPolicy(value); })
      .catch((requestError: unknown) => {
        if (!active) return;
        setPolicyLoadFailed(true);
        setPolicyLoadTerminal(
          requestError instanceof ApiError
            ? requestError.status === 400
            : isTerminalAuthContextError(requestError)
        );
      })
      .finally(() => { if (active) setIsPolicyLoading(false); });
    return () => { active = false; };
  }, [authClient, hasActivationContext, policyLoadAttempt, token, userId]);

  const isPolicyReady = policy !== null;
  const activationUnavailable = policyLoadTerminal || (!hasActivationContext && !outcome);
  const policyUnavailable =
    hasActivationContext &&
    !isPolicyLoading &&
    !policyLoadTerminal &&
    (!isPolicyReady || policyLoadFailed);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (outcome) return;
    setError(null);

    if (!hasActivationContext) {
      setError(invalidActivationMessage);
      return;
    }

    if (!isPolicyReady) {
      setError("Password requirements are unavailable. Try again before choosing a password.");
      return;
    }

    if (!newPassword) {
      setError("Enter a new password.");
      return;
    }

    if (newPassword !== confirmPassword) {
      setError("The passwords do not match.");
      return;
    }

    setIsSubmitting(true);
    try {
      await authClient.activateAccount({
        userId,
        activationValue: token,
        newPassword
      });
      setNewPassword("");
      setConfirmPassword("");
      navigate(location.pathname, { replace: true });
      setOutcome({
        title: "Account activated",
        message: "Your account has been activated. Sign in with your new password.",
        severity: "success",
        onConfirm: () => navigate(resolvedLoginPath, { replace: true })
      });
    } catch (requestError) {
      const terminal = isTerminalAuthContextError(requestError);
      setOutcome({
        title: terminal ? "Activation unavailable" : "Account not activated",
        message: getSafeAuthOutcomeMessage(
          requestError,
          terminal ? invalidActivationMessage : "The account could not be activated. Review the requirements and try again."
        ),
        severity: "error",
        onConfirm: terminal
          ? () => navigate(resolvedLoginPath, { replace: true })
          : () => requestAnimationFrame(() => newPasswordRef.current?.focus())
      });
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <AuthPageShell
      manifest={manifest}
      title={authConfig.pages.activateAccount.title ?? "Activate account"}
      subtitle={authConfig.pages.activateAccount.subtitle}
      icon={<UserCheck className="size-5" aria-hidden="true" />}
    >
      {activationUnavailable ? (
        <div className="mb-4" role="status" aria-live="polite" aria-atomic="true">
          <Alert
            severity="warning"
            title="Activation unavailable"
            message={invalidActivationMessage}
          />
        </div>
      ) : null}
      {error ? <Alert className="mb-4" severity="error" title="Activation failed" message={error} /> : null}
      {policyUnavailable ? (
        <Alert className="mb-4" severity="warning" title="Password requirements unavailable" message="Try again to load the requirements for this activation link." />
      ) : null}

      {activationUnavailable ? (
        <div className="flex justify-end">
          <AuthBackAction
            href={resolvedLoginPath}
            label={authConfig.actions.backToSignInLabel}
            testId="foundation-auth-back"
          />
        </div>
      ) : (
        <form className="grid gap-4" onSubmit={submit}>
          <PasswordPolicyGuidance policy={policy} />
          {policyUnavailable ? <Button type="button" onClick={() => setPolicyLoadAttempt((value) => value + 1)}>Retry loading requirements</Button> : null}
          <PasswordInput
            inputRef={newPasswordRef}
            label={authConfig.fields.newPasswordLabel}
            value={newPassword}
            autoComplete="new-password"
            data-testid="foundation-activate-account-new"
            disabled={isSubmitting || !hasActivationContext || !isPolicyReady || Boolean(outcome)}
            onChange={(event) => setNewPassword(event.target.value)}
          />
          <PasswordInput
            label={authConfig.fields.confirmNewPasswordLabel}
            value={confirmPassword}
            autoComplete="new-password"
            data-testid="foundation-activate-account-confirm"
            disabled={isSubmitting || !hasActivationContext || !isPolicyReady || Boolean(outcome)}
            onChange={(event) => setConfirmPassword(event.target.value)}
          />
          <AuthActionRow backLink={{ href: resolvedLoginPath, label: authConfig.actions.backToSignInLabel }}>
            <AuthPrimarySubmitAction
              isLoading={isSubmitting}
              disabled={!hasActivationContext || !isPolicyReady || Boolean(outcome)}
              data-testid="foundation-activate-account-submit"
            >
              {authConfig.actions.activateAccountLabel}
            </AuthPrimarySubmitAction>
          </AuthActionRow>
        </form>
      )}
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
