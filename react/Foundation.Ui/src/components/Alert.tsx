import { AlertCircle, CheckCircle2, Info, TriangleAlert } from "lucide-react";
import { cn } from "../utilities/cn";

type AlertSeverity = "info" | "success" | "warning" | "error";

type AlertProps = {
  severity?: AlertSeverity;
  title?: string;
  message: string;
  className?: string;
};

const styles: Record<AlertSeverity, string> = {
  info: "border-[var(--foundation-color-info-border)] bg-[var(--foundation-color-info-soft)] text-[var(--foundation-color-info-text)]",
  success:
    "border-[var(--foundation-color-success-border)] bg-[var(--foundation-color-success-soft)] text-[var(--foundation-color-success-text)]",
  warning:
    "border-[var(--foundation-color-warning-border)] bg-[var(--foundation-color-warning-soft)] text-[var(--foundation-color-warning-text)]",
  error:
    "border-[var(--foundation-color-error-border)] bg-[var(--foundation-color-error-soft)] text-[var(--foundation-color-error-text)]"
};

const icons = {
  info: Info,
  success: CheckCircle2,
  warning: TriangleAlert,
  error: AlertCircle
};

export function Alert({ severity = "info", title, message, className }: AlertProps) {
  const Icon = icons[severity];

  return (
    <div className={cn("flex gap-3 rounded-[var(--foundation-radius-panel)] border p-4", styles[severity], className)}>
      <Icon className="mt-0.5 h-5 w-5 shrink-0" />
      <div>
        {title ? <h3 className="text-sm font-semibold">{title}</h3> : null}
        <p className="text-sm">{message}</p>
      </div>
    </div>
  );
}
