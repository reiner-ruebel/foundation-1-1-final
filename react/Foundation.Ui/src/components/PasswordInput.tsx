import { Eye, EyeOff } from "lucide-react";
import { useId, useState, type InputHTMLAttributes, type Ref } from "react";
import { cn } from "../utilities/cn";

type PasswordInputProps = InputHTMLAttributes<HTMLInputElement> & {
  label: string;
  error?: string;
  inputRef?: Ref<HTMLInputElement>;
};

export function PasswordInput({
  label,
  error,
  className,
  id,
  inputRef,
  "aria-describedby": ariaDescribedBy,
  "aria-invalid": ariaInvalid,
  ...props
}: PasswordInputProps) {
  const [isVisible, setIsVisible] = useState(false);
  const [isTooltipHovered, setIsTooltipHovered] = useState(false);
  const [isTooltipFocused, setIsTooltipFocused] = useState(false);
  const [isTooltipDismissed, setIsTooltipDismissed] = useState(false);
  const tooltipId = useId();
  const inputId = id ?? label.toLowerCase().replace(/\s+/g, "-");
  const errorId = error ? `${inputId}-error` : undefined;
  const describedBy = [ariaDescribedBy, errorId].filter(Boolean).join(" ") || undefined;
  const visibilityLabel = isVisible ? "Hide password" : "Show password";
  const isTooltipOpen = (isTooltipHovered || isTooltipFocused) && !isTooltipDismissed;

  return (
    <div className="grid gap-1.5">
      <label className="text-sm font-medium text-[var(--foundation-color-text-muted)]" htmlFor={inputId}>
        {label}
      </label>
      <span className="relative">
        <input
          ref={inputRef}
          id={inputId}
          aria-describedby={describedBy}
          aria-invalid={ariaInvalid ?? (error ? true : undefined)}
          type={isVisible ? "text" : "password"}
          className={cn(
            "h-10 w-full rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] px-3 pr-11 text-sm text-[var(--foundation-color-text)] outline-none transition placeholder:text-[var(--foundation-color-text-subtle)] focus:border-[var(--foundation-color-focus-border)] focus:ring-1 focus:ring-[var(--foundation-color-focus-ring)] disabled:cursor-not-allowed disabled:bg-[var(--foundation-color-surface-muted)] disabled:text-[var(--foundation-color-text-subtle)] disabled:opacity-80 read-only:bg-[var(--foundation-color-surface-muted)]",
            error && "border-[var(--foundation-color-error)] focus:border-[var(--foundation-color-error)] focus:ring-[var(--foundation-color-error-soft)]",
            className
          )}
          {...props}
        />
        <span
          className="absolute inset-y-0 right-0 z-20 flex w-10 items-center justify-center"
          onMouseEnter={() => {
            setIsTooltipHovered(true);
            setIsTooltipDismissed(false);
          }}
          onMouseLeave={() => setIsTooltipHovered(false)}
        >
          <button
            type="button"
            className="flex h-full w-full items-center justify-center text-[var(--foundation-color-text-subtle)] outline-none transition hover:text-[var(--foundation-color-text)] focus-visible:text-[var(--foundation-color-text)] focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-[var(--foundation-color-focus-ring)] disabled:cursor-not-allowed disabled:opacity-50"
            disabled={props.disabled}
            onBlur={() => {
              setIsTooltipFocused(false);
              setIsTooltipDismissed(false);
            }}
            onClick={() => setIsVisible((current) => !current)}
            onFocus={() => {
              setIsTooltipFocused(true);
              setIsTooltipDismissed(false);
            }}
            onKeyDown={(event) => {
              if (event.key === "Escape") {
                setIsTooltipDismissed(true);
              }
            }}
            aria-describedby={isTooltipOpen ? tooltipId : undefined}
            aria-label={visibilityLabel}
            tabIndex={-1}
          >
            {isVisible ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
          </button>
          <span
            id={tooltipId}
            role="tooltip"
            className={cn(
              "pointer-events-none absolute right-full top-1/2 z-50 mr-1 -translate-y-1/2 whitespace-nowrap rounded-md border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] px-3 py-1.5 text-xs font-normal text-[var(--foundation-color-text)] shadow-md shadow-black/5 transition-opacity md:left-full md:right-auto md:ml-1 md:mr-0",
              isTooltipOpen ? "visible opacity-100" : "invisible opacity-0"
            )}
          >
            {visibilityLabel}
          </span>
        </span>
      </span>
      {error ? <span className="text-sm text-[var(--foundation-color-error)]" id={errorId}>{error}</span> : null}
    </div>
  );
}
