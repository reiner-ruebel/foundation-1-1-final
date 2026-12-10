import type { SelectHTMLAttributes } from "react";
import { cn } from "../utilities/cn";

export type SelectInputProps = SelectHTMLAttributes<HTMLSelectElement> & {
  label: string;
  options: Array<{ value: string; label: string }>;
  error?: string;
  hint?: string;
  floatingLabel?: boolean;
  requiredIndicator?: boolean;
  variant?: "default" | "workbench";
  density?: "default" | "compact" | "table";
};

export function SelectInput({
  label,
  options,
  error,
  hint,
  className,
  id,
  floatingLabel = false,
  required,
  requiredIndicator,
  variant = "default",
  density = "default",
  "aria-describedby": ariaDescribedBy,
  "aria-invalid": ariaInvalid,
  ...props
}: SelectInputProps) {
  const selectId = id ?? label.toLowerCase().replace(/[^a-z0-9]+/gi, "-").replace(/^-|-$/g, "").toLowerCase();
  const isWorkbench = variant === "workbench";
  const isCompact = density === "compact";
  const isTable = density === "table";
  const errorId = error ? `${selectId}-error` : undefined;
  const hintId = hint && !error ? `${selectId}-hint` : undefined;
  const describedBy = [ariaDescribedBy, errorId, hintId].filter(Boolean).join(" ") || undefined;
  const labelClassName = cn(
    "font-medium text-[var(--foundation-color-text-muted)]",
    isCompact || isTable ? "text-xs" : "text-sm",
    (isWorkbench || floatingLabel) && "text-[11px] font-semibold uppercase tracking-[0.12em] text-[var(--foundation-color-text-subtle)]"
  );

  return (
    <label className={cn("grid", isCompact || isTable ? "gap-1" : "gap-1.5")} htmlFor={selectId}>
      <span className={labelClassName}>
        {label}
        {required || requiredIndicator ? <span className="ml-0.5 text-[var(--foundation-color-error)]" aria-hidden="true">*</span> : null}
      </span>
      <select
        id={selectId}
        aria-describedby={describedBy}
        aria-invalid={ariaInvalid ?? (error ? true : undefined)}
        className={cn(
          "rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] px-3 text-sm leading-5 text-[var(--foundation-color-text)] shadow-[0_1px_1px_rgba(15,23,42,0.03)] outline-none transition-[border-color,box-shadow,background-color] duration-150 hover:border-[var(--foundation-color-border-strong)] focus:ring-1 disabled:cursor-not-allowed disabled:bg-[var(--foundation-color-surface-muted)] disabled:text-[var(--foundation-color-text-subtle)] disabled:opacity-80 disabled:hover:border-[var(--foundation-color-control-border)]",
          isTable ? "h-8" : isCompact ? "h-9" : "h-10",
          "focus:border-[var(--foundation-color-focus-border)] focus:ring-[var(--foundation-color-focus-ring)]",
          error && "border-[var(--foundation-color-error)] focus:border-[var(--foundation-color-error)] focus:ring-[var(--foundation-color-error-soft)]",
          className
        )}
        required={required}
        {...props}
      >
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
      {error ? <span className="text-xs font-medium text-[var(--foundation-color-error)]" id={errorId}>{error}</span> : null}
      {hint && !error ? <span className="text-xs text-[var(--foundation-color-text-subtle)]" id={hintId}>{hint}</span> : null}
    </label>
  );
}
