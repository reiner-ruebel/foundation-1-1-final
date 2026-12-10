import type { ButtonHTMLAttributes, ReactNode, Ref } from "react";
import { cn } from "../utilities/cn";

type ButtonVariant = "primary" | "secondary" | "info" | "ghost" | "danger";
type ButtonSize = "sm" | "md";

type ButtonProps = ButtonHTMLAttributes<HTMLButtonElement> & {
  variant?: ButtonVariant;
  size?: ButtonSize;
  icon?: ReactNode;
  isLoading?: boolean;
  buttonRef?: Ref<HTMLButtonElement>;
};

const variantClasses: Record<ButtonVariant, string> = {
  primary:
    "bg-[var(--foundation-color-primary)] text-[var(--foundation-color-on-primary)] hover:bg-[var(--foundation-color-primary-hover)] focus-visible:outline-[var(--foundation-color-primary)]",
  secondary:
    "border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] text-[var(--foundation-color-text)] hover:bg-[var(--foundation-color-surface-muted)] focus-visible:outline-[var(--foundation-color-border-strong)]",
  info:
    "bg-[var(--foundation-color-info)] text-[var(--foundation-color-on-primary)] hover:bg-[var(--foundation-color-info-text)] focus-visible:outline-[var(--foundation-color-info)]",
  ghost:
    "text-[var(--foundation-color-text-muted)] hover:bg-[var(--foundation-color-surface-muted)] focus-visible:outline-[var(--foundation-color-border-strong)]",
  danger:
    "border border-[var(--foundation-color-error-border)] bg-[var(--foundation-color-error-soft)] text-[var(--foundation-color-error-text)] hover:bg-[var(--foundation-color-error-border)] focus-visible:outline-[var(--foundation-color-error)]"
};

const sizeClasses: Record<ButtonSize, string> = {
  sm: "h-8 px-3 text-sm",
  md: "h-10 px-4 text-sm"
};

export function Button({
  className,
  children,
  variant = "primary",
  size = "md",
  icon,
  isLoading,
  buttonRef,
  disabled,
  ...props
}: ButtonProps) {
  return (
    <button
      ref={buttonRef}
      className={cn(
        "inline-flex items-center justify-center gap-2 rounded-[var(--foundation-radius-control)] font-medium transition focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 disabled:cursor-not-allowed disabled:opacity-60",
        variantClasses[variant],
        sizeClasses[size],
        className
      )}
      disabled={disabled || isLoading}
      {...props}
      data-foundation-button-variant={variant}
    >
      {isLoading ? (
        <span className="h-4 w-4 animate-spin rounded-full border-2 border-current border-t-transparent" />
      ) : (
        icon
      )}
      {children}
    </button>
  );
}
