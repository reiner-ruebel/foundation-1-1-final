import { Mail } from "lucide-react";
import { useRef, useState, type FormEvent } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { Alert } from "../components/Alert";
import { TextInput } from "../components/TextInput";
import type { FoundationAppManifest } from "../types/appManifest";
import { AuthActionRow, AuthPageShell, AuthPrimarySubmitAction } from "./AuthPageShell";
import { AuthHelpDialog } from "./AuthHelpDialog";
import { AuthOutcomeDialog, type AuthOutcomeSeverity } from "./AuthOutcomeDialog";
import { getSafeAuthOutcomeMessage } from "./authOutcomeErrors";
import { resolveFoundationAuthConfig } from "./authPageConfig";
import { useAuth } from "./useAuth";

export type ForgotPasswordPageProps = {
  manifest: FoundationAppManifest;
  loginPath?: string;
};

export function ForgotPasswordPage({ manifest, loginPath }: ForgotPasswordPageProps) {
  const { authClient } = useAuth();
  const authConfig = resolveFoundationAuthConfig(manifest);
  const resolvedLoginPath = loginPath ?? authConfig.routes.loginPath;
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const [userNameOrEmail, setUserNameOrEmail] = useState("");
  const [error, setError] = useState<string | null>(null);
  const identityRef = useRef<HTMLInputElement>(null);
  const [outcome, setOutcome] = useState<{
    title: string;
    message: string;
    severity: AuthOutcomeSeverity;
    onConfirm: () => void;
  } | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const returnPath = normalizeReturnPath(searchParams.get("returnPath"));

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (outcome) return;
    setError(null);

    const trimmedUser = userNameOrEmail.trim();
    if (!trimmedUser) {
      setError("Enter your username or email.");
      return;
    }

    setIsSubmitting(true);
    try {
      await authClient.forgotPassword({
        userNameOrEmail: trimmedUser,
        returnPath
      });
      setUserNameOrEmail("");
      setOutcome({
        title: "Request accepted",
        message: "If the account is eligible, a password reset link has been sent.",
        severity: "success",
        onConfirm: () => navigate(resolvedLoginPath, { replace: true })
      });
    } catch (requestError) {
      setOutcome({
        title: "Request failed",
        message: getSafeAuthOutcomeMessage(requestError, "The request could not be completed. Check the details and try again."),
        severity: "error",
        onConfirm: () => requestAnimationFrame(() => identityRef.current?.focus())
      });
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <AuthPageShell
      manifest={manifest}
      title={authConfig.pages.forgotPassword.title ?? "Forgot password"}
      subtitle={authConfig.pages.forgotPassword.subtitle}
      icon={<Mail className="size-5" aria-hidden="true" />}
      showBrandSummary={false}
    >
      {error ? <Alert className="mb-4" severity="error" title="Request failed" message={error} /> : null}
      <form className="grid gap-4" onSubmit={submit}>
        <TextInput
          inputRef={identityRef}
          label={authConfig.fields.userNameOrEmailLabel}
          value={userNameOrEmail}
          autoComplete="username"
          data-testid="foundation-forgot-password-identity"
          disabled={isSubmitting || Boolean(outcome)}
          onChange={(event) => setUserNameOrEmail(event.target.value)}
        />
        <AuthActionRow backLink={{ href: resolvedLoginPath, label: authConfig.actions.backToSignInLabel }}>
          <AuthPrimarySubmitAction isLoading={isSubmitting} disabled={Boolean(outcome)} data-testid="foundation-forgot-password-submit">
            {authConfig.actions.sendResetLinkLabel}
          </AuthPrimarySubmitAction>
        </AuthActionRow>
      </form>
      {authConfig.helpDialogs.forgotPassword ? (
        <AuthHelpDialog
          config={authConfig.helpDialogs.forgotPassword}
          testIdPrefix="foundation-forgot-password-help"
        />
      ) : null}
      <AuthOutcomeDialog
        isOpen={Boolean(outcome)}
        title={outcome?.title ?? ""}
        message={outcome?.message ?? ""}
        severity={outcome?.severity ?? "success"}
        onConfirm={() => {
          const action = outcome?.onConfirm;
          setOutcome(null);
          action?.();
        }}
      />
    </AuthPageShell>
  );
}

function normalizeReturnPath(value: string | null) {
  if (!value || !value.startsWith("/") || value.startsWith("//")) {
    return null;
  }

  return value;
}
