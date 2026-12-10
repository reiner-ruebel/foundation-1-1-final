import { KeyRound } from "lucide-react";
import { useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { useLocation, useNavigate, useSearchParams } from "react-router-dom";
import { Alert } from "../components/Alert";
import { Button } from "../components/Button";
import { PasswordInput } from "../components/PasswordInput";
import type { FoundationAppManifest } from "../types/appManifest";
import { AuthActionRow, AuthPageShell, AuthPrimarySubmitAction } from "./AuthPageShell";
import { AuthOutcomeDialog, type AuthOutcomeSeverity } from "./AuthOutcomeDialog";
import { getSafeAuthOutcomeMessage, isTerminalAuthContextError } from "./authOutcomeErrors";
import { PasswordPolicyGuidance } from "./PasswordPolicyGuidance";
import { resolveFoundationAuthConfig } from "./authPageConfig";
import { useAuth } from "./useAuth";

export type ResetPasswordPageProps = {
  manifest: FoundationAppManifest;
  loginPath?: string;
};

export function ResetPasswordPage({ manifest, loginPath }: ResetPasswordPageProps) {
  const { authClient } = useAuth();
  const authConfig = resolveFoundationAuthConfig(manifest);
  const resolvedLoginPath = loginPath ?? authConfig.routes.loginPath;
  const location = useLocation();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const userId = searchParams.get("userId") ?? "";
  const token = searchParams.get("token") ?? "";
  const hasResetContext = useMemo(() => Boolean(userId && token), [token, userId]);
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
  const [isPolicyLoading, setIsPolicyLoading] = useState(hasResetContext);
  const [policyLoadFailed, setPolicyLoadFailed] = useState(false);
  const [policyLoadAttempt, setPolicyLoadAttempt] = useState(0);

  useEffect(() => {
    if (!hasResetContext) {
      setPolicy(null);
      setIsPolicyLoading(false);
      setPolicyLoadFailed(false);
      return;
    }
    let active = true;
    setPolicy(null);
    setIsPolicyLoading(true);
    setPolicyLoadFailed(false);
    const getPolicy = authClient.getResetPasswordPolicy;
    if (!getPolicy) {
      setIsPolicyLoading(false);
      setPolicyLoadFailed(true);
      return;
    }
    getPolicy.call(authClient, { userId, proof: token })
      .then((value) => { if (active) setPolicy(value); })
      .catch(() => { if (active) setPolicyLoadFailed(true); })
      .finally(() => { if (active) setIsPolicyLoading(false); });
    return () => { active = false; };
  }, [authClient, hasResetContext, policyLoadAttempt, token, userId]);

  const isPolicyReady = policy !== null;
  const policyUnavailable = hasResetContext && !isPolicyLoading && (!isPolicyReady || policyLoadFailed);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (outcome) return;
    setError(null);

    if (!hasResetContext) {
      setError("The reset link is missing required information.");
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
      await authClient.resetPassword({ userId, token, newPassword });
      setNewPassword("");
      setConfirmPassword("");
      navigate(location.pathname, { replace: true });
      setOutcome({
        title: "Password changed",
        message: "Your password has been changed. You can sign in with the new password.",
        severity: "success",
        onConfirm: () => navigate(resolvedLoginPath, { replace: true })
      });
    } catch (requestError) {
      const terminal = isTerminalAuthContextError(requestError);
      setOutcome({
        title: terminal ? "Reset link unavailable" : "Password not changed",
        message: getSafeAuthOutcomeMessage(
          requestError,
          terminal
            ? "The password reset link is invalid or expired. Request a new reset link."
            : "The password could not be changed. Review the requirements and try again."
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
      title={authConfig.pages.resetPassword.title ?? "Reset password"}
      subtitle={authConfig.pages.resetPassword.subtitle}
      icon={<KeyRound className="size-5" aria-hidden="true" />}
    >
      {!hasResetContext ? (
        <Alert
          className="mb-4"
          severity="warning"
          title="Reset link unavailable"
          message="Use the latest password reset link from your delivery outbox or mailbox."
        />
      ) : null}
      {error ? <Alert className="mb-4" severity="error" title="Reset failed" message={error} /> : null}
      {policyUnavailable ? (
        <Alert className="mb-4" severity="warning" title="Password requirements unavailable" message="Try again to load the requirements for this reset link." />
      ) : null}

      <form className="grid gap-4" onSubmit={submit}>
        <PasswordPolicyGuidance policy={policy} />
        {policyUnavailable ? <Button type="button" onClick={() => setPolicyLoadAttempt((value) => value + 1)}>Retry loading requirements</Button> : null}
        <PasswordInput
          inputRef={newPasswordRef}
          label={authConfig.fields.newPasswordLabel}
          value={newPassword}
          autoComplete="new-password"
          data-testid="foundation-reset-password-new"
          disabled={isSubmitting || !hasResetContext || !isPolicyReady || Boolean(outcome)}
          onChange={(event) => setNewPassword(event.target.value)}
        />
        <PasswordInput
          label={authConfig.fields.confirmNewPasswordLabel}
          value={confirmPassword}
          autoComplete="new-password"
          data-testid="foundation-reset-password-confirm"
          disabled={isSubmitting || !hasResetContext || !isPolicyReady || Boolean(outcome)}
          onChange={(event) => setConfirmPassword(event.target.value)}
        />
        <AuthActionRow backLink={{ href: resolvedLoginPath, label: authConfig.actions.backToSignInLabel }}>
          <AuthPrimarySubmitAction
            isLoading={isSubmitting}
            disabled={!hasResetContext || !isPolicyReady || Boolean(outcome)}
            data-testid="foundation-reset-password-submit"
          >
            {authConfig.actions.changePasswordLabel}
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
