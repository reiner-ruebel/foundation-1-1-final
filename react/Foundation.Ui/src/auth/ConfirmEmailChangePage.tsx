import { MailCheck } from "lucide-react";
import { useState, type FormEvent } from "react";
import { useLocation, useNavigate, useSearchParams } from "react-router-dom";
import { ApiError } from "../api/apiErrors";
import { Alert } from "../components/Alert";
import type { FoundationAppManifest } from "../types/appManifest";
import { AuthActionRow, AuthBackAction, AuthPageShell, AuthPrimarySubmitAction } from "./AuthPageShell";
import { resolveFoundationAuthConfig } from "./authPageConfig";
import { useAuth } from "./useAuth";

export function ConfirmEmailChangePage({ manifest }: { manifest: FoundationAppManifest }) {
  const { authClient } = useAuth();
  const config = resolveFoundationAuthConfig(manifest);
  const [params] = useSearchParams();
  const location = useLocation();
  const navigate = useNavigate();
  const userId = params.get("userId") ?? "";
  const token = params.get("token") ?? "";
  const [pending, setPending] = useState(false);
  const [confirmed, setConfirmed] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function confirm(event: FormEvent) {
    event.preventDefault();
    if (!userId || !token || pending || confirmed) return;
    setError(null);
    setPending(true);
    try {
      await authClient.confirmEmailChange({ userId, token });
      navigate(location.pathname, { replace: true });
      setConfirmed(true);
    } catch (cause) {
      if (cause instanceof ApiError && cause.status === 400) {
        navigate(location.pathname, { replace: true });
        setError("This confirmation link is invalid, expired, or already used. Contact your administrator.");
      } else {
        setError("The address could not be confirmed. Try again or contact your administrator.");
      }
    } finally {
      setPending(false);
    }
  }

  return (
    <AuthPageShell
      manifest={manifest}
      title="Confirm email address"
      subtitle="Confirm the new address before signing in or resetting your password."
      icon={<MailCheck className="size-5" aria-hidden="true" />}
    >
      {confirmed ? (
        <Alert severity="success" title="Email address confirmed" message="Sign in again to continue." />
      ) : !userId || !token ? (
        <Alert severity="warning" title="Confirmation unavailable" message="Ask your administrator for a new confirmation link." />
      ) : error ? (
        <Alert severity="error" title="Confirmation failed" message={error} />
      ) : null}
      {!confirmed && userId && token ? (
        <form onSubmit={confirm} className="mt-4">
          <AuthActionRow backLink={{ href: config.routes.loginPath, label: config.actions.backToSignInLabel }}>
            <AuthPrimarySubmitAction isLoading={pending} disabled={pending} data-testid="foundation-confirm-email-change-submit">
              Confirm email address
            </AuthPrimarySubmitAction>
          </AuthActionRow>
        </form>
      ) : (
        <div className="mt-4 flex justify-end">
          <AuthBackAction href={config.routes.loginPath} label={config.actions.backToSignInLabel} />
        </div>
      )}
    </AuthPageShell>
  );
}
