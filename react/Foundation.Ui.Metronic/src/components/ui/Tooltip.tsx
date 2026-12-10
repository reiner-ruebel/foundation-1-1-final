import type { ComponentPropsWithoutRef } from "react";
import { cva, type VariantProps } from "class-variance-authority";
import { Tooltip as TooltipPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

const tooltipContentVariants = cva(
  "z-50 overflow-hidden rounded-md px-3 py-1.5 text-xs shadow-md shadow-black/5 data-[state=open]:animate-in data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=open]:fade-in-0 data-[state=closed]:zoom-out-95 data-[state=open]:zoom-in-95 data-[side=bottom]:slide-in-from-top-2 data-[side=left]:slide-in-from-right-2 data-[side=right]:slide-in-from-left-2 data-[side=top]:slide-in-from-bottom-2",
  {
    variants: {
      variant: {
        dark: "bg-zinc-950 text-white dark:bg-zinc-300 dark:text-black",
        light: "border border-border bg-popover text-popover-foreground"
      }
    },
    defaultVariants: {
      variant: "light"
    }
  }
);

export type MetronicTooltipProviderProps = ComponentPropsWithoutRef<typeof TooltipPrimitive.Provider>;

export function MetronicTooltipProvider({ delayDuration = 0, ...props }: MetronicTooltipProviderProps) {
  return <TooltipPrimitive.Provider data-slot="tooltip-provider" delayDuration={delayDuration} {...props} />;
}

export type MetronicTooltipProps = ComponentPropsWithoutRef<typeof TooltipPrimitive.Root>;

export function MetronicTooltip(props: MetronicTooltipProps) {
  return <TooltipPrimitive.Root data-slot="tooltip" {...props} />;
}

export type MetronicTooltipTriggerProps = ComponentPropsWithoutRef<typeof TooltipPrimitive.Trigger>;

export function MetronicTooltipTrigger(props: MetronicTooltipTriggerProps) {
  return <TooltipPrimitive.Trigger data-slot="tooltip-trigger" {...props} />;
}

export type MetronicTooltipContentProps = ComponentPropsWithoutRef<typeof TooltipPrimitive.Content> &
  VariantProps<typeof tooltipContentVariants>;

export function MetronicTooltipContent({
  className,
  hideWhenDetached = true,
  sideOffset = 4,
  variant,
  ...props
}: MetronicTooltipContentProps) {
  return (
    <TooltipPrimitive.Portal>
      <TooltipPrimitive.Content
        className={cn(tooltipContentVariants({ variant }), className)}
        data-slot="tooltip-content"
        hideWhenDetached={hideWhenDetached}
        sideOffset={sideOffset}
        {...props}
      />
    </TooltipPrimitive.Portal>
  );
}

export { tooltipContentVariants };
