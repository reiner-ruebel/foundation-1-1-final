import { useEffect, useRef, useState, type FormEvent } from "react";
import { Alert } from "../components/Alert";
import { Button } from "../components/Button";
import { Card } from "../components/Card";
import { FoundationOutcomeDialog } from "../components/FoundationOutcomeDialog";
import { PasswordInput } from "../components/PasswordInput";
import type { FoundationMutationOutcomePresentation } from "../types/appManifest";
import type { ChangePasswordRequestDto, ChangePasswordResultDto } from "./authTypes";
import { useAuth } from "./useAuth";
import { AuthPrimarySubmitAction } from "./AuthPageShell";
import type { PasswordPolicyDto } from "./authTypes";
import { PasswordPolicyGuidance } from "./PasswordPolicyGuidance";

export type ChangePasswordPanelProps = {
  className?: string;
  onChangePassword?: (request: ChangePasswordRequestDto) => Promise<ChangePasswordResultDto>;
  outcomePresentation?: FoundationMutationOutcomePresentation;
};

type ChangePasswordOutcome = {
  title: string;
  message: string;
  severity: "success" | "error";
  returnFocus: "new-password" | "submit";
};

const safePasswordFailureMessage =
  "The password could not be changed. Check the current password, review the visible requirements, and try again.";

export function ChangePasswordPanel({
  className,
  onChangePassword,
  outcomePresentation = "inline"
}: ChangePasswordPanelProps) {
  const { authClient } = useAuth();
  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [successMessage, setSuccessMessage] = useState<string | null>(null);
  const [outcome, setOutcome] = useState<ChangePasswordOutcome | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [policy, setPolicy] = useState<PasswordPolicyDto | null>(null);
  const [isPolicyLoading, setIsPolicyLoading] = useState(true);
  const [policyLoadFailed, setPolicyLoadFailed] = useState(false);
  const [policyLoadAttempt, setPolicyLoadAttempt] = useState(0);
  const newPasswordRef = useRef<HTMLInputElement>(null);
  const submitRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    let active = true;
    setPolicy(null);
    setIsPolicyLoading(true);
    setPolicyLoadFailed(false);
    const getPolicy = authClient.getCurrentPasswordPolicy;
    if (!getPolicy) {
      setIsPolicyLoading(false);
      setPolicyLoadFailed(true);
      return;
    }
    getPolicy.call(authClient)
      .then((value) => { if (active) setPolicy(value); })
      .catch(() => { if (active) setPolicyLoadFailed(true); })
      .finally(() => { if (active) setIsPolicyLoading(false); });
    return () => { active = false; };
  }, [authClient, policyLoadAttempt]);

  const isPolicyReady = policy !== null;
  const policyUnavailable = !isPolicyLoading && (!isPolicyReady || policyLoadFailed);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setError(null);
    setSuccessMessage(null);
    setOutcome(null);

    if (!isPolicyReady) {
      setError("Password requirements are unavailable. Try again before choosing a password.");
      return;
    }

    if (!currentPassword) {
      setError("Enter your current password.");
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
      const changePassword = onChangePassword ?? authClient.changePassword.bind(authClient);
      const result = await changePassword({ currentPassword, newPassword });
      setCurrentPassword("");
      setNewPassword("");
      setConfirmPassword("");
      const message = result.revokedSessionCount > 0
        ? `Password changed. ${result.revokedSessionCount} active session(s) were revoked.`
        : "Password changed.";
      if (outcomePresentation === "dialog") {
        setOutcome({ title: "Password changed", message, severity: "success", returnFocus: "submit" });
      } else {
        setSuccessMessage(message);
      }
    } catch {
      if (outcomePresentation === "dialog") {
        setOutcome({
          title: "Password change failed",
          message: safePasswordFailureMessage,
          severity: "error",
          returnFocus: "new-password"
        });
      } else {
        setError(safePasswordFailureMessage);
      }
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <>
      <Card
      className={className}
      title="Change password"
      description="Update the password for the signed-in account."
    >
      <form className="grid gap-4" onSubmit={submit} data-testid="foundation-change-password-panel">
        {error ? <Alert severity="error" title="Password change failed" message={error} /> : null}
        {successMessage ? <Alert severity="success" title="Password changed" message={successMessage} /> : null}
        {policyUnavailable ? (
          <Alert severity="warning" title="Password requirements unavailable" message="Try again to load the requirements for this account." />
        ) : null}
        <PasswordPolicyGuidance policy={policy} />
        {policyUnavailable ? <Button type="button" onClick={() => setPolicyLoadAttempt((value) => value + 1)}>Retry loading requirements</Button> : null}
        <div className="grid gap-3 lg:grid-cols-3">
          <PasswordInput
            label="Current password"
            value={currentPassword}
            autoComplete="current-password"
            data-testid="foundation-change-password-current"
            disabled={isSubmitting || !isPolicyReady}
            onChange={(event) => setCurrentPassword(event.target.value)}
          />
          <PasswordInput
            label="New password"
            value={newPassword}
            autoComplete="new-password"
            data-testid="foundation-change-password-new"
            inputRef={newPasswordRef}
            disabled={isSubmitting || !isPolicyReady}
            onChange={(event) => setNewPassword(event.target.value)}
          />
          <PasswordInput
            label="Confirm new password"
            value={confirmPassword}
            autoComplete="new-password"
            data-testid="foundation-change-password-confirm"
            disabled={isSubmitting || !isPolicyReady}
            onChange={(event) => setConfirmPassword(event.target.value)}
          />
        </div>
        <div>
          <AuthPrimarySubmitAction
            buttonRef={submitRef}
            isLoading={isSubmitting}
            disabled={!isPolicyReady}
            data-testid="foundation-change-password-submit"
          >
            Change password
          </AuthPrimarySubmitAction>
        </div>
      </form>
      </Card>
      <FoundationOutcomeDialog
        isOpen={outcome !== null}
        title={outcome?.title ?? ""}
        message={outcome?.message ?? ""}
        severity={outcome?.severity ?? "success"}
        returnFocus={outcome?.returnFocus === "new-password" ? newPasswordRef.current : submitRef.current}
        onConfirm={() => setOutcome(null)}
        testIdPrefix="foundation-change-password-outcome"
      />
    </>
  );
}
