import type { ComponentPropsWithoutRef } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { ChevronDown, type LucideIcon } from "lucide-react";
import { Slot as SlotPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

const buttonVariants = cva(
  "group inline-flex cursor-pointer items-center justify-center gap-1.5 whitespace-nowrap rounded-md text-sm font-medium transition-[color,box-shadow,background-color,border-color] ring-offset-background focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:pointer-events-none disabled:opacity-60 [&_svg]:shrink-0 [&_svg:not([class*=size-])]:size-4",
  {
    variants: {
      variant: {
        primary: "bg-primary text-primary-foreground shadow-xs hover:bg-primary/90",
        mono: "bg-zinc-950 text-white shadow-xs hover:bg-zinc-950/90 dark:bg-zinc-300 dark:text-black dark:hover:bg-zinc-300/90",
        secondary: "bg-secondary text-secondary-foreground shadow-xs hover:bg-secondary/80",
        outline: "border border-input bg-background text-foreground shadow-xs hover:bg-accent hover:text-accent-foreground",
        dashed: "border border-dashed border-input bg-background text-accent-foreground hover:bg-accent hover:text-accent-foreground",
        ghost: "text-muted-foreground hover:bg-accent hover:text-accent-foreground",
        dim: "text-muted-foreground hover:text-foreground",
        destructive: "bg-destructive text-destructive-foreground shadow-xs hover:bg-destructive/90",
        inverse: "text-inherit hover:bg-accent/60"
      },
      size: {
        sm: "h-8 px-3 text-xs",
        md: "h-9 px-4",
        lg: "h-10 px-5",
        icon: "size-9 p-0"
      },
      mode: {
        default: "",
        icon: "shrink-0 p-0",
        link: "h-auto rounded-none bg-transparent p-0 text-primary shadow-none hover:bg-transparent hover:text-primary/90 hover:underline hover:underline-offset-4"
      },
      appearance: {
        default: "",
        ghost: "bg-transparent shadow-none"
      },
      shape: {
        default: "",
        circle: "rounded-full"
      }
    },
    compoundVariants: [
      { size: "sm", mode: "icon", className: "size-8" },
      { size: "md", mode: "icon", className: "size-9" },
      { size: "lg", mode: "icon", className: "size-10" },
      { variant: "primary", appearance: "ghost", className: "bg-transparent text-primary hover:bg-primary/5" },
      { variant: "destructive", appearance: "ghost", className: "bg-transparent text-destructive hover:bg-destructive/5" },
      { variant: "secondary", appearance: "ghost", className: "bg-transparent text-secondary-foreground hover:bg-secondary/60" }
    ],
    defaultVariants: {
      variant: "primary",
      size: "md",
      mode: "default",
      appearance: "default",
      shape: "default"
    }
  }
);

export type MetronicButtonProps = ComponentPropsWithoutRef<"button"> &
  VariantProps<typeof buttonVariants> & {
    asChild?: boolean;
  };

// Adapted from Metronic 9.4.13 ReUI button variant structure for Foundation contracts.
export function MetronicButton({
  asChild = false,
  className,
  variant,
  size,
  mode,
  appearance,
  shape,
  ...props
}: MetronicButtonProps) {
  const Component = asChild ? SlotPrimitive.Slot : "button";

  return (
    <Component
      className={cn(buttonVariants({ variant, size, mode, appearance, shape }), className)}
      data-slot="button"
      {...props}
    />
  );
}

export type MetronicButtonArrowProps = ComponentPropsWithoutRef<"svg"> & {
  icon?: LucideIcon;
};

export function MetronicButtonArrow({ className, icon: Icon = ChevronDown, ...props }: MetronicButtonArrowProps) {
  return <Icon className={cn("ms-auto -me-1 size-4", className)} data-slot="button-arrow" {...props} />;
}

export { buttonVariants };
