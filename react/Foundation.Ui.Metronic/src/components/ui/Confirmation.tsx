import { useEffect, useId, useMemo, useState, type ReactNode } from "react";
import { LoaderCircle, TriangleAlert } from "lucide-react";
import { cn } from "../../lib/cn";
import { MetronicAlert, MetronicAlertContent, MetronicAlertDescription, MetronicAlertIcon, MetronicAlertTitle } from "./Alert";
import { MetronicButton } from "./Button";
import { MetronicInputField } from "./Input";
import {
  MetronicModal,
  MetronicModalBody,
  MetronicModalContent,
  MetronicModalDescription,
  MetronicModalFooter,
  MetronicModalHeader,
  MetronicModalTitle,
  type MetronicModalSize
} from "./Modal";

export type MetronicConfirmationVariant = "default" | "destructive";

export type MetronicConfirmationModalProps = {
  cancelLabel?: ReactNode;
  children?: ReactNode;
  className?: string;
  confirmLabel?: ReactNode;
  confirmationInputLabel?: ReactNode;
  confirmationInputPlaceholder?: string;
  confirmationValue?: string;
  consequence?: ReactNode;
  description?: ReactNode;
  disabled?: boolean;
  isSubmitting?: boolean;
  onConfirm: () => void;
  onConfirmationValueChange?: (value: string) => void;
  onOpenChange: (open: boolean) => void;
  open: boolean;
  requiredConfirmationText?: string;
  size?: Extract<MetronicModalSize, "sm" | "md">;
  title: ReactNode;
  variant?: MetronicConfirmationVariant;
};

export function MetronicConfirmationModal({
  cancelLabel = "Cancel",
  children,
  className,
  confirmLabel = "Confirm",
  confirmationInputLabel,
  confirmationInputPlaceholder,
  confirmationValue,
  consequence,
  description,
  disabled = false,
  isSubmitting = false,
  onConfirm,
  onConfirmationValueChange,
  onOpenChange,
  open,
  requiredConfirmationText,
  size = "sm",
  title,
  variant = "default"
}: MetronicConfirmationModalProps) {
  const generatedId = useId();
  const [internalConfirmationValue, setInternalConfirmationValue] = useState("");
  const typedValue = confirmationValue ?? internalConfirmationValue;
  const setTypedValue = onConfirmationValueChange ?? setInternalConfirmationValue;
  const requiredMatches = !requiredConfirmationText || typedValue === requiredConfirmationText;
  const confirmDisabled = disabled || isSubmitting || !requiredMatches;
  const inputLabel = confirmationInputLabel ?? `Type ${requiredConfirmationText} to confirm`;
  const consequenceId = consequence ? `metronic-confirmation-consequence-${generatedId}` : undefined;
  const descriptionNode = useMemo(() => {
    if (!description) {
      return null;
    }

    return <MetronicModalDescription>{description}</MetronicModalDescription>;
  }, [description]);

  useEffect(() => {
    if (!open && confirmationValue === undefined) {
      setInternalConfirmationValue("");
    }
  }, [confirmationValue, open]);

  return (
    <MetronicModal open={open} onOpenChange={onOpenChange}>
      <MetronicModalContent
        aria-describedby={consequenceId}
        className={className}
        close={!isSubmitting}
        size={size}
        submitting={isSubmitting}
      >
        <MetronicModalHeader>
          <MetronicModalTitle>{title}</MetronicModalTitle>
          {descriptionNode}
        </MetronicModalHeader>
        <MetronicModalBody className={cn("space-y-4", variant === "destructive" && "bg-red-50/50 dark:bg-red-950/10")}>
          {consequence ? (
            <MetronicAlert id={consequenceId} variant={variant === "destructive" ? "destructive" : "warning"}>
              <MetronicAlertIcon>
                <TriangleAlert className="size-5" aria-hidden="true" />
              </MetronicAlertIcon>
              <MetronicAlertContent>
                <MetronicAlertTitle>{variant === "destructive" ? "Important consequence" : "Please confirm"}</MetronicAlertTitle>
                <MetronicAlertDescription>{consequence}</MetronicAlertDescription>
              </MetronicAlertContent>
            </MetronicAlert>
          ) : null}
          {children}
          {requiredConfirmationText ? (
            <MetronicInputField
              autoComplete="off"
              disabled={isSubmitting}
              helperText="The confirmation button is enabled only when this text matches exactly."
              label={inputLabel}
              onChange={(event) => setTypedValue(event.target.value)}
              placeholder={confirmationInputPlaceholder ?? requiredConfirmationText}
              value={typedValue}
            />
          ) : null}
        </MetronicModalBody>
        <MetronicModalFooter>
          <MetronicButton disabled={isSubmitting} onClick={() => onOpenChange(false)} type="button" variant="outline">
            {cancelLabel}
          </MetronicButton>
          <MetronicButton
            disabled={confirmDisabled}
            onClick={onConfirm}
            type="button"
            variant={variant === "destructive" ? "destructive" : "primary"}
          >
            {isSubmitting ? <LoaderCircle className="animate-spin" aria-hidden="true" /> : null}
            {confirmLabel}
          </MetronicButton>
        </MetronicModalFooter>
      </MetronicModalContent>
    </MetronicModal>
  );
}

export function MetronicCriticalConfirmationModal(props: Omit<MetronicConfirmationModalProps, "variant">) {
  return <MetronicConfirmationModal {...props} variant="destructive" />;
}

export type MetronicDirtyCloseConfirmationProps = {
  continueLabel?: ReactNode;
  description?: ReactNode;
  discardLabel?: ReactNode;
  isSubmitting?: boolean;
  onContinueEditing: () => void;
  onDiscard: () => void;
  onOpenChange: (open: boolean) => void;
  open: boolean;
  title?: ReactNode;
};

export function MetronicDirtyCloseConfirmation({
  continueLabel = "Continue editing",
  description = "You have unsaved changes. Discard them or continue editing.",
  discardLabel = "Discard changes",
  isSubmitting = false,
  onContinueEditing,
  onDiscard,
  onOpenChange,
  open,
  title = "Discard unsaved changes?"
}: MetronicDirtyCloseConfirmationProps) {
  return (
    <MetronicConfirmationModal
      cancelLabel={continueLabel}
      confirmLabel={discardLabel}
      consequence={description}
      isSubmitting={isSubmitting}
      onConfirm={onDiscard}
      onOpenChange={(nextOpen) => {
        onOpenChange(nextOpen);
        if (!nextOpen) {
          onContinueEditing();
        }
      }}
      open={open}
      title={title}
      variant="destructive"
    />
  );
}
