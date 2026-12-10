import { cn } from "../utilities/cn";

export type StatusSeverity = "neutral" | "info" | "success" | "warning" | "error";

type StatusBadgeProps = {
  label: string;
  severity?: StatusSeverity;
  className?: string;
};

const styles: Record<StatusSeverity, string> = {
  neutral: "bg-[var(--foundation-color-neutral-soft)] text-[var(--foundation-color-neutral-text)]",
  info: "bg-[var(--foundation-color-info-soft)] text-[var(--foundation-color-info-text)]",
  success: "bg-[var(--foundation-color-success-soft)] text-[var(--foundation-color-success-text)]",
  warning: "bg-[var(--foundation-color-warning-soft)] text-[var(--foundation-color-warning-text)]",
  error: "bg-[var(--foundation-color-error-soft)] text-[var(--foundation-color-error-text)]"
};

export function StatusBadge({ label, severity = "neutral", className }: StatusBadgeProps) {
  return (
    <span className={cn("inline-flex items-center rounded-full px-2.5 py-1 text-xs font-medium", styles[severity], className)}>
      {label}
    </span>
  );
}
