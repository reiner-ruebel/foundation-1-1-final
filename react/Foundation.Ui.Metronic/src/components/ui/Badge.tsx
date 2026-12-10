import type { ComponentPropsWithoutRef } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { Slot as SlotPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

const badgeVariants = cva(
  "inline-flex items-center justify-center gap-1 border border-transparent font-medium focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2 [&_svg]:shrink-0",
  {
    variants: {
      variant: {
        primary: "bg-primary text-primary-foreground",
        secondary: "bg-secondary text-secondary-foreground",
        success: "bg-[var(--color-success,var(--color-green-600))] text-[var(--color-success-foreground,var(--color-white))]",
        warning: "bg-[var(--color-warning,var(--color-amber-500))] text-[var(--color-warning-foreground,var(--color-white))]",
        info: "bg-[var(--color-info,var(--color-blue-600))] text-[var(--color-info-foreground,var(--color-white))]",
        outline: "border-border bg-transparent text-secondary-foreground",
        destructive: "bg-destructive text-destructive-foreground"
      },
      appearance: {
        default: "",
        light: "",
        outline: "",
        ghost: "border-transparent bg-transparent"
      },
      size: {
        lg: "h-7 min-w-7 rounded-md px-2 text-xs",
        md: "h-6 min-w-6 rounded-md px-1.5 text-xs",
        sm: "h-5 min-w-5 rounded-sm px-1.5 text-[0.6875rem] leading-3",
        xs: "h-4 min-w-4 rounded-sm px-1 text-[0.625rem] leading-3"
      },
      shape: {
        default: "",
        circle: "rounded-full"
      },
      disabled: {
        true: "pointer-events-none opacity-50"
      }
    },
    compoundVariants: [
      { variant: "primary", appearance: "light", className: "bg-primary/10 text-primary" },
      { variant: "secondary", appearance: "light", className: "bg-secondary text-secondary-foreground" },
      { variant: "success", appearance: "light", className: "bg-green-50 text-green-700 dark:bg-green-950 dark:text-green-300" },
      { variant: "warning", appearance: "light", className: "bg-amber-50 text-amber-700 dark:bg-amber-950 dark:text-amber-300" },
      { variant: "info", appearance: "light", className: "bg-blue-50 text-blue-700 dark:bg-blue-950 dark:text-blue-300" },
      { variant: "destructive", appearance: "light", className: "bg-red-50 text-red-700 dark:bg-red-950 dark:text-red-300" },
      { appearance: "outline", className: "border-border bg-background" }
    ],
    defaultVariants: {
      variant: "primary",
      appearance: "default",
      size: "md",
      shape: "default"
    }
  }
);

export type MetronicBadgeProps = ComponentPropsWithoutRef<"span"> &
  VariantProps<typeof badgeVariants> & {
    asChild?: boolean;
  };

export function MetronicBadge({ asChild = false, className, variant, appearance, size, shape, disabled, ...props }: MetronicBadgeProps) {
  const Component = asChild ? SlotPrimitive.Slot : "span";
  return (
    <Component
      className={cn(badgeVariants({ variant, appearance, size, shape, disabled }), className)}
      data-slot="badge"
      {...props}
    />
  );
}

export function MetronicBadgeDot({ className, ...props }: ComponentPropsWithoutRef<"span">) {
  return <span className={cn("size-1.5 rounded-full bg-current opacity-75", className)} data-slot="badge-dot" {...props} />;
}

export { badgeVariants };
