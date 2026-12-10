import { cn } from "../utilities/cn";
import { StatusBadge, type StatusSeverity } from "./StatusBadge";

export type StatusValueCellProps = {
  value: string;
  statusLabel: string;
  statusCode?: string;
  severity?: StatusSeverity;
  align?: "start" | "end";
  className?: string;
};

export function StatusValueCell({
  value,
  statusLabel,
  statusCode,
  severity = "neutral",
  align = "end",
  className
}: StatusValueCellProps) {
  const statusText = statusCode ? `${statusLabel} (${statusCode})` : statusLabel;

  return (
    <div className={cn("grid min-w-0 gap-1", align === "end" ? "justify-items-end text-right" : "justify-items-start text-left", className)}>
      <strong className="max-w-full truncate text-base font-semibold tabular-nums text-[var(--foundation-color-text)]">{value}</strong>
      <StatusBadge label={statusText} severity={severity} className="max-w-full truncate rounded-[var(--foundation-radius-control)]" />
    </div>
  );
}
