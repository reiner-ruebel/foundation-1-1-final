import type { InputHTMLAttributes, ReactNode, Ref } from "react";
import { cn } from "../utilities/cn";

export type TextInputProps = Omit<InputHTMLAttributes<HTMLInputElement>, "prefix"> & {
  label: string;
  hint?: string;
  error?: string;
  prefix?: ReactNode;
  suffix?: ReactNode;
  hideLabel?: boolean;
  showErrorMessage?: boolean;
  floatingLabel?: boolean;
  requiredIndicator?: boolean;
  inputRef?: Ref<HTMLInputElement>;
  variant?: "default" | "workbench";
  density?: "default" | "compact" | "table";
};

export function TextInput({
  label,
  hint,
  error,
  className,
  id,
  prefix,
  suffix,
  hideLabel = false,
  showErrorMessage = true,
  floatingLabel = false,
  required,
  requiredIndicator,
  inputRef,
  variant = "default",
  density = "default",
  disabled,
  readOnly,
  ...props
}: TextInputProps) {
  const inputId = id ?? label.toLowerCase().replace(/[^a-z0-9]+/gi, "-").replace(/^-|-$/g, "").toLowerCase();
  const describedBy = [
    error && showErrorMessage ? `${inputId}-error` : null,
    hint && !error ? `${inputId}-hint` : null
  ].filter(Boolean).join(" ") || undefined;
  const isWorkbench = variant === "workbench";
  const isCompact = density === "compact";
  const isTable = density === "table";
  const isDisabled = Boolean(disabled);
  const isReadOnly = Boolean(readOnly);
  const hasEmbeddedLabel = isWorkbench && floatingLabel && !hideLabel;
  const labelClassName = cn(
    "font-medium text-[var(--foundation-color-text-muted)]",
    isCompact || isTable ? "text-xs" : "text-sm",
    isWorkbench && "text-[11px] font-semibold uppercase tracking-[0.12em] text-[var(--foundation-color-text-subtle)]",
    hasEmbeddedLabel && "text-[9px] leading-3 tracking-[0.12em]",
    hideLabel && "sr-only"
  );
  const controlClassName = cn(
    "flex items-center overflow-hidden rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] text-sm leading-5 text-[var(--foundation-color-text)] shadow-[0_1px_1px_rgba(15,23,42,0.03)] transition-[border-color,box-shadow,background-color] duration-150 focus-within:ring-1",
    isTable ? "h-8" : hasEmbeddedLabel ? "h-11" : isCompact ? "h-9" : "h-10",
    "hover:border-[var(--foundation-color-border-strong)] focus-within:border-[var(--foundation-color-focus-border)] focus-within:ring-[var(--foundation-color-focus-ring)]",
    error && "border-[var(--foundation-color-error)] focus-within:border-[var(--foundation-color-error)] focus-within:ring-[var(--foundation-color-error-soft)]",
    isDisabled && "cursor-not-allowed bg-[var(--foundation-color-surface-muted)] text-[var(--foundation-color-text-subtle)] opacity-80 hover:border-[var(--foundation-color-control-border)]",
    isReadOnly && !isDisabled && "bg-[var(--foundation-color-surface-muted)]"
  );
  const affixClassName = cn(
    "flex h-full shrink-0 items-center border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] text-[var(--foundation-color-text-muted)]",
    isTable ? "px-2 text-xs" : isCompact ? "px-2.5 text-sm" : "px-3 text-sm"
  );
  const inputClassName = cn(
    "min-w-0 flex-1 border-0 bg-transparent text-sm leading-5 text-[var(--foundation-color-text)] outline-none placeholder:text-[var(--foundation-color-text-subtle)]",
    hasEmbeddedLabel
      ? "w-full p-0"
      : isTable
        ? "px-2 py-1 text-right"
        : isCompact
          ? "px-2.5 py-1.5"
          : "px-3 py-2",
    className
  );

  return (
    <label className={cn("grid", hideLabel || hasEmbeddedLabel ? "gap-0" : isCompact || isTable ? "gap-1" : "gap-1.5")} htmlFor={inputId}>
      {!hasEmbeddedLabel ? (
        <span className={labelClassName}>
          {label}
          {required || requiredIndicator ? <span className="ml-0.5 text-[var(--foundation-color-error)]" aria-hidden="true">*</span> : null}
        </span>
      ) : null}
      <span className={controlClassName}>
        {prefix ? (
          <span className={cn(affixClassName, "border-r")}>
            {prefix}
          </span>
        ) : null}
        {hasEmbeddedLabel ? (
          <span className="grid min-w-0 flex-1 content-center gap-0.5 px-3 py-1">
            <span className={labelClassName}>
              {label}
              {required || requiredIndicator ? <span className="ml-0.5 text-[var(--foundation-color-error)]" aria-hidden="true">*</span> : null}
            </span>
            <input
              ref={inputRef}
              id={inputId}
              className={inputClassName}
              aria-invalid={error ? true : undefined}
              aria-describedby={describedBy}
              required={required}
              disabled={disabled}
              readOnly={readOnly}
              {...props}
            />
          </span>
        ) : (
          <input
            ref={inputRef}
            id={inputId}
            className={inputClassName}
            aria-invalid={error ? true : undefined}
            aria-describedby={describedBy}
            required={required}
            disabled={disabled}
            readOnly={readOnly}
            {...props}
          />
        )}
        {suffix ? (
          <span className={cn(affixClassName, "border-l")}>
            {suffix}
          </span>
        ) : null}
      </span>
      {error && showErrorMessage ? <span id={`${inputId}-error`} className="text-xs font-medium text-[var(--foundation-color-error)]">{error}</span> : null}
      {hint && !error ? <span id={`${inputId}-hint`} className="text-xs text-[var(--foundation-color-text-subtle)]">{hint}</span> : null}
    </label>
  );
}
