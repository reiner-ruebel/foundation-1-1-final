import type { ComponentPropsWithoutRef } from "react";
import { cn } from "../../lib/cn";

export type MetronicProgressProps = ComponentPropsWithoutRef<"div"> & {
  tone?: MetronicProgressTone;
  value?: number;
};

export type MetronicProgressTone = "primary" | "neutral" | "info" | "success" | "warning" | "error";

const progressToneStyles: Record<MetronicProgressTone, string> = {
  primary: "bg-primary",
  neutral: "bg-muted-foreground",
  info: "bg-[var(--color-info,var(--color-blue-600))]",
  success: "bg-[var(--color-success,var(--color-green-600))]",
  warning: "bg-[var(--color-warning,var(--color-amber-500))]",
  error: "bg-destructive"
};

export function MetronicProgress({ className, tone = "primary", value = 0, ...props }: MetronicProgressProps) {
  const boundedValue = Math.max(0, Math.min(100, value));

  return (
    <div className={cn("h-2 w-full overflow-hidden rounded-full bg-secondary", className)} data-slot="progress" {...props}>
      <div
        className={cn("h-full rounded-full transition-all", progressToneStyles[tone])}
        data-slot="progress-indicator"
        style={{ width: `${boundedValue}%` }}
      />
    </div>
  );
}
