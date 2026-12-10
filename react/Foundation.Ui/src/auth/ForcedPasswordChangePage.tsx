import { KeyRound } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Navigate, useNavigate } from "react-router-dom";
import { getApiErrorMessage } from "../api/apiErrors";
import { Alert } from "../components/Alert";
import { PasswordInput } from "../components/PasswordInput";
import type { FoundationAppManifest } from "../types/appManifest";
import { AuthBackAction, AuthPageShell, AuthPrimarySubmitAction } from "./AuthPageShell";
import { resolveFoundationAuthConfig } from "./authPageConfig";
import { PasswordPolicyGuidance } from "./PasswordPolicyGuidance";
import { useAuth } from "./useAuth";

export function ForcedPasswordChangePage({ manifest }: { manifest: FoundationAppManifest }) {
  const { authClient, clearForcedPasswordChange, forcedPasswordChange } = useAuth();
  const navigate = useNavigate();
  const config = resolveFoundationAuthConfig(manifest);
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  if (!forcedPasswordChange) {
    return <Navigate to={config.routes.loginPath} replace />;
  }

  const isPolicyReady = forcedPasswordChange.policy !== null && forcedPasswordChange.policy !== undefined;

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setError(null);
    if (!isPolicyReady) {
      setError("Password requirements are unavailable. Sign in again to receive the current requirements.");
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
      await authClient.completeForcedPasswordChange({
        passwordChangeSessionId: forcedPasswordChange.sessionId,
        newPassword
      });
      clearForcedPasswordChange?.();
      navigate(config.routes.loginPath, { replace: true });
    } catch (requestError) {
      setError(getApiErrorMessage(requestError));
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <AuthPageShell
      manifest={manifest}
      title="Password change required"
      subtitle="Choose a new password before continuing. Sign in again after changing it."
      icon={<KeyRound className="size-5" aria-hidden="true" />}
    >
      {error ? <Alert className="mb-4" severity="error" title="Password change failed" message={error} /> : null}
      {!isPolicyReady ? (
        <Alert className="mb-4" severity="warning" title="Password requirements unavailable" message="Sign in again to receive the current password requirements." />
      ) : null}
      <form className="grid gap-4" onSubmit={submit}>
        <PasswordPolicyGuidance policy={forcedPasswordChange.policy} />
        <PasswordInput label={config.fields.newPasswordLabel} value={newPassword} autoComplete="new-password" disabled={isSubmitting || !isPolicyReady} onChange={(event) => setNewPassword(event.target.value)} />
        <PasswordInput label={config.fields.confirmNewPasswordLabel} value={confirmPassword} autoComplete="new-password" disabled={isSubmitting || !isPolicyReady} onChange={(event) => setConfirmPassword(event.target.value)} />
        <AuthPrimarySubmitAction isLoading={isSubmitting} disabled={!isPolicyReady} data-testid="foundation-forced-password-change-submit">Change password</AuthPrimarySubmitAction>
        {!isPolicyReady ? (
          <AuthBackAction
            label="Return to sign in"
            onClick={() => {
              clearForcedPasswordChange?.();
              navigate(config.routes.loginPath, { replace: true });
            }}
            testId="foundation-forced-password-change-back"
          />
        ) : null}
      </form>
    </AuthPageShell>
  );
}
