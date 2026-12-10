import type { ComponentPropsWithoutRef } from "react";
import { Popover as PopoverPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

export type MetronicPopoverProps = ComponentPropsWithoutRef<typeof PopoverPrimitive.Root>;

export function MetronicPopover(props: MetronicPopoverProps) {
  return <PopoverPrimitive.Root data-slot="popover" {...props} />;
}

export type MetronicPopoverTriggerProps = ComponentPropsWithoutRef<typeof PopoverPrimitive.Trigger>;

export function MetronicPopoverTrigger(props: MetronicPopoverTriggerProps) {
  return <PopoverPrimitive.Trigger data-slot="popover-trigger" {...props} />;
}

export type MetronicPopoverAnchorProps = ComponentPropsWithoutRef<typeof PopoverPrimitive.Anchor>;

export function MetronicPopoverAnchor(props: MetronicPopoverAnchorProps) {
  return <PopoverPrimitive.Anchor data-slot="popover-anchor" {...props} />;
}

export type MetronicPopoverContentProps = ComponentPropsWithoutRef<typeof PopoverPrimitive.Content>;

export function MetronicPopoverContent({
  align = "center",
  className,
  sideOffset = 4,
  ...props
}: MetronicPopoverContentProps) {
  return (
    <PopoverPrimitive.Portal>
      <PopoverPrimitive.Content
        align={align}
        className={cn(
          "z-50 w-72 rounded-md border border-border bg-popover p-4 text-popover-foreground shadow-md shadow-black/5 outline-none data-[state=open]:animate-in data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=open]:fade-in-0 data-[state=closed]:zoom-out-95 data-[state=open]:zoom-in-95 data-[side=bottom]:slide-in-from-top-2 data-[side=left]:slide-in-from-right-2 data-[side=right]:slide-in-from-left-2 data-[side=top]:slide-in-from-bottom-2",
          className
        )}
        data-slot="popover-content"
        sideOffset={sideOffset}
        {...props}
      />
    </PopoverPrimitive.Portal>
  );
}
