import {
  FoundationOutcomeDialog,
  type FoundationOutcomeDialogProps
} from "../components/FoundationOutcomeDialog";

export type AuthOutcomeSeverity = "success" | "error";

export type AuthOutcomeDialogProps = Omit<FoundationOutcomeDialogProps, "severity" | "testIdPrefix"> & {
  severity: AuthOutcomeSeverity;
};

export function AuthOutcomeDialog({
  isOpen,
  title,
  message,
  severity,
  onConfirm,
  ...props
}: AuthOutcomeDialogProps) {
  return (
    <FoundationOutcomeDialog
      {...props}
      isOpen={isOpen}
      title={title}
      message={message}
      severity={severity}
      onConfirm={onConfirm}
      testIdPrefix="foundation-auth-outcome"
    />
  );
}
