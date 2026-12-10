import { StatusBadge, type StatusSeverity } from "./StatusBadge";

const progressStyles: Record<StatusSeverity, string> = {
  neutral: "bg-[var(--foundation-color-neutral-text)]",
  info: "bg-[var(--foundation-color-info)]",
  success: "bg-[var(--foundation-color-success)]",
  warning: "bg-[var(--foundation-color-warning)]",
  error: "bg-[var(--foundation-color-error)]"
};

type ProgressBarProps = {
  label: string;
  value?: number | null;
  severity?: StatusSeverity;
  lastUpdated?: string;
};

export function ProgressBar({ label, value, severity = "info", lastUpdated }: ProgressBarProps) {
  const normalized = value === null || value === undefined ? null : Math.min(100, Math.max(0, value));

  return (
    <div className="grid gap-2">
      <div className="flex items-center justify-between gap-3">
        <StatusBadge label={label} severity={severity} />
        {normalized !== null ? <span className="text-sm text-[var(--foundation-color-text-muted)]">{normalized}%</span> : null}
      </div>
      <div className="h-2 overflow-hidden rounded-full bg-[var(--foundation-color-neutral-soft)]">
        <div
          className={`h-full rounded-full transition-all ${progressStyles[severity]}`}
          data-slot="progress-indicator"
          style={{ width: `${normalized ?? 0}%` }}
        />
      </div>
      {lastUpdated ? <p className="text-xs text-[var(--foundation-color-text-subtle)]">Last updated {lastUpdated}</p> : null}
    </div>
  );
}
