import { AlertCircle, CheckCircle2, Info, TriangleAlert } from "lucide-react";
import { useEffect, useId, useRef, type KeyboardEvent } from "react";
import { Button } from "./Button";

export type FoundationOutcomeSeverity = "info" | "success" | "warning" | "error";

export type FoundationOutcomeDialogProps = {
  isOpen: boolean;
  title: string;
  message: string;
  severity: FoundationOutcomeSeverity;
  onConfirm: () => void;
  confirmLabel?: string;
  returnFocus?: HTMLElement | null;
  testIdPrefix?: string;
};

const icons = {
  info: Info,
  success: CheckCircle2,
  warning: TriangleAlert,
  error: AlertCircle
};

const iconStyles: Record<FoundationOutcomeSeverity, string> = {
  info: "bg-[var(--foundation-color-info-soft)] text-[var(--foundation-color-info-text)]",
  success: "bg-[var(--foundation-color-success-soft)] text-[var(--foundation-color-success-text)]",
  warning: "bg-[var(--foundation-color-warning-soft)] text-[var(--foundation-color-warning-text)]",
  error: "bg-[var(--foundation-color-error-soft)] text-[var(--foundation-color-error-text)]"
};

export function FoundationOutcomeDialog({
  isOpen,
  title,
  message,
  severity,
  onConfirm,
  confirmLabel = "OK",
  returnFocus,
  testIdPrefix = "foundation-outcome"
}: FoundationOutcomeDialogProps) {
  const titleId = useId();
  const descriptionId = useId();
  const confirmRef = useRef<HTMLButtonElement>(null);
  const previousFocusRef = useRef<HTMLElement | null>(null);
  const returnFocusRef = useRef<HTMLElement | null>(null);
  const confirmingRef = useRef(false);

  useEffect(() => {
    if (!isOpen) return;

    previousFocusRef.current = document.activeElement instanceof HTMLElement
      ? document.activeElement
      : null;
    returnFocusRef.current = returnFocus ?? null;
    confirmingRef.current = false;
    confirmRef.current?.focus();

    return () => {
      (returnFocusRef.current ?? previousFocusRef.current)?.focus();
      previousFocusRef.current = null;
      returnFocusRef.current = null;
    };
  }, [isOpen, returnFocus]);

  if (!isOpen) return null;

  const confirmOnce = () => {
    if (confirmingRef.current) return;
    confirmingRef.current = true;
    onConfirm();
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key === "Tab") {
      event.preventDefault();
      confirmRef.current?.focus();
      return;
    }

    if (event.key === "Escape" || (event.key === "Enter" && event.target !== confirmRef.current)) {
      event.preventDefault();
      confirmOnce();
    }
  };

  const Icon = icons[severity];

  return (
    <div
      className="fixed inset-0 z-[60] flex items-center justify-center bg-[var(--foundation-color-overlay)] p-4"
      data-testid={`${testIdPrefix}-overlay`}
    >
      <section
        aria-describedby={descriptionId}
        aria-labelledby={titleId}
        aria-modal="true"
        className="w-full max-w-md rounded-[var(--foundation-radius-panel)] bg-[var(--foundation-color-surface)] p-6 shadow-xl"
        data-testid={`${testIdPrefix}-dialog`}
        onKeyDown={handleKeyDown}
        role="alertdialog"
      >
        <div className="flex items-start gap-3">
          <span className={`rounded-full p-2 ${iconStyles[severity]}`}>
            <Icon className="h-5 w-5" aria-hidden="true" />
          </span>
          <div className="min-w-0 flex-1">
            <h2 className="text-lg font-semibold text-[var(--foundation-color-text)]" id={titleId}>{title}</h2>
            <p className="mt-2 text-sm text-[var(--foundation-color-text-subtle)]" id={descriptionId}>{message}</p>
          </div>
        </div>
        <div className="mt-6 flex justify-end">
          <Button
            buttonRef={confirmRef}
            onClick={confirmOnce}
            type="button"
            data-testid={`${testIdPrefix}-confirm`}
          >
            {confirmLabel}
          </Button>
        </div>
      </section>
    </div>
  );
}
