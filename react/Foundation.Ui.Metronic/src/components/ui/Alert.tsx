import type { ComponentPropsWithoutRef, ReactNode } from "react";
import { AlertCircle, CheckCircle2, Info, TriangleAlert, X } from "lucide-react";
import { cva, type VariantProps } from "class-variance-authority";
import { cn } from "../../lib/cn";
import { MetronicButton } from "./Button";

const alertVariants = cva("flex w-full items-stretch gap-2 rounded-lg border p-3.5 text-sm", {
  variants: {
    variant: {
      secondary: "border-border bg-muted text-foreground",
      primary: "border-primary/20 bg-primary/10 text-foreground [&_[data-slot=alert-icon]]:text-primary",
      destructive: "border-red-200 bg-red-50 text-red-950 dark:border-red-900 dark:bg-red-950/40 dark:text-red-100",
      success: "border-green-200 bg-green-50 text-green-950 dark:border-green-900 dark:bg-green-950/40 dark:text-green-100",
      info: "border-blue-200 bg-blue-50 text-blue-950 dark:border-blue-900 dark:bg-blue-950/40 dark:text-blue-100",
      warning: "border-amber-200 bg-amber-50 text-amber-950 dark:border-amber-900 dark:bg-amber-950/40 dark:text-amber-100",
      mono: "border-border bg-background text-foreground"
    },
    size: {
      sm: "rounded-md px-3 py-2.5 text-xs",
      md: "rounded-lg p-3.5 text-sm",
      lg: "rounded-lg p-4 text-base"
    }
  },
  defaultVariants: {
    variant: "secondary",
    size: "md"
  }
});

export type MetronicAlertProps = ComponentPropsWithoutRef<"div"> &
  VariantProps<typeof alertVariants> & {
    close?: boolean;
    onClose?: () => void;
  };

export function MetronicAlert({ children, className, close = false, onClose, size, variant, ...props }: MetronicAlertProps) {
  return (
    <div className={cn(alertVariants({ variant, size }), className)} data-slot="alert" role="alert" {...props}>
      {children}
      {close ? (
        <MetronicButton
          aria-label="Dismiss"
          className="ms-auto size-5 shrink-0 opacity-60 hover:opacity-100"
          mode="icon"
          onClick={onClose}
          size="sm"
          type="button"
          variant="inverse"
        >
          <X className="size-4" />
        </MetronicButton>
      ) : null}
    </div>
  );
}

export function MetronicAlertIcon({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return <div className={cn("shrink-0", className)} data-slot="alert-icon" {...props} />;
}

export function MetronicAlertContent({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return <div className={cn("min-w-0 flex-1 space-y-1 [&_[data-slot=alert-title]]:font-semibold", className)} data-slot="alert-content" {...props} />;
}

export function MetronicAlertTitle({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return <div className={cn("font-semibold tracking-normal", className)} data-slot="alert-title" {...props} />;
}

export function MetronicAlertDescription({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return <div className={cn("text-sm opacity-80", className)} data-slot="alert-description" {...props} />;
}

const iconByVariant = {
  secondary: Info,
  primary: Info,
  destructive: AlertCircle,
  success: CheckCircle2,
  info: Info,
  warning: TriangleAlert,
  mono: Info
};

export function MetronicAlertMessage({
  message,
  title,
  variant = "info"
}: {
  title: string;
  message?: ReactNode;
  variant?: NonNullable<MetronicAlertProps["variant"]>;
}) {
  const Icon = iconByVariant[variant];

  return (
    <MetronicAlert variant={variant}>
      <MetronicAlertIcon>
        <Icon className="size-5" aria-hidden="true" />
      </MetronicAlertIcon>
      <MetronicAlertContent>
        <MetronicAlertTitle>{title}</MetronicAlertTitle>
        {message ? <MetronicAlertDescription>{message}</MetronicAlertDescription> : null}
      </MetronicAlertContent>
    </MetronicAlert>
  );
}

export { alertVariants };
