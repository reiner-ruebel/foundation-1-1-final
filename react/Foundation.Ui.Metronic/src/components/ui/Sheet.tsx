import type { ComponentPropsWithoutRef } from "react";
import { X } from "lucide-react";
import { Dialog as SheetPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

export function MetronicSheet(props: ComponentPropsWithoutRef<typeof SheetPrimitive.Root>) {
  return <SheetPrimitive.Root data-slot="sheet" {...props} />;
}

export function MetronicSheetTrigger(props: ComponentPropsWithoutRef<typeof SheetPrimitive.Trigger>) {
  return <SheetPrimitive.Trigger data-slot="sheet-trigger" {...props} />;
}

export function MetronicSheetClose(props: ComponentPropsWithoutRef<typeof SheetPrimitive.Close>) {
  return <SheetPrimitive.Close data-slot="sheet-close" {...props} />;
}

export function MetronicSheetPortal(props: ComponentPropsWithoutRef<typeof SheetPrimitive.Portal>) {
  return <SheetPrimitive.Portal data-slot="sheet-portal" {...props} />;
}

export function MetronicSheetOverlay({ className, ...props }: ComponentPropsWithoutRef<typeof SheetPrimitive.Overlay>) {
  return (
    <SheetPrimitive.Overlay
      className={cn("fixed inset-0 z-50 bg-black/40 data-[state=open]:animate-in data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=open]:fade-in-0", className)}
      data-slot="sheet-overlay"
      {...props}
    />
  );
}

export function MetronicSheetContent({
  children,
  className,
  close = true,
  overlay = true,
  side = "right",
  ...props
}: ComponentPropsWithoutRef<typeof SheetPrimitive.Content> & {
  close?: boolean;
  overlay?: boolean;
  side?: "top" | "right" | "bottom" | "left";
}) {
  return (
    <MetronicSheetPortal>
      {overlay ? <MetronicSheetOverlay /> : null}
      <SheetPrimitive.Content
        className={cn(
          "fixed z-50 flex flex-col gap-4 border-border bg-background p-6 shadow-lg transition ease-in-out data-[state=closed]:animate-out data-[state=open]:animate-in",
          side === "left" && "inset-y-0 start-0 h-full w-80 border-e data-[state=closed]:slide-out-to-left data-[state=open]:slide-in-from-left",
          side === "right" && "inset-y-0 end-0 h-full w-80 border-s data-[state=closed]:slide-out-to-right data-[state=open]:slide-in-from-right",
          side === "top" && "inset-x-0 top-0 border-b data-[state=closed]:slide-out-to-top data-[state=open]:slide-in-from-top",
          side === "bottom" && "inset-x-0 bottom-0 border-t data-[state=closed]:slide-out-to-bottom data-[state=open]:slide-in-from-bottom",
          className
        )}
        data-slot="sheet-content"
        {...props}
      >
        {children}
        {close ? (
          <SheetPrimitive.Close className="absolute end-4 top-4 rounded-sm opacity-70 transition-opacity hover:opacity-100 focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2">
            <X className="size-4" />
            <span className="sr-only">Close</span>
          </SheetPrimitive.Close>
        ) : null}
      </SheetPrimitive.Content>
    </MetronicSheetPortal>
  );
}

export function MetronicSheetHeader({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return <div className={cn("flex flex-col gap-1.5 text-left", className)} data-slot="sheet-header" {...props} />;
}

export function MetronicSheetBody({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return <div className={cn("foundation-scroll-boundary min-h-0 flex-1 py-2.5", className)} data-slot="sheet-body" {...props} />;
}

export function MetronicSheetFooter({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return <div className={cn("mt-auto flex flex-col-reverse gap-2 sm:flex-row sm:justify-end", className)} data-slot="sheet-footer" {...props} />;
}

export function MetronicSheetTitle({ className, ...props }: ComponentPropsWithoutRef<typeof SheetPrimitive.Title>) {
  return <SheetPrimitive.Title className={cn("text-lg font-semibold text-foreground", className)} data-slot="sheet-title" {...props} />;
}

export function MetronicSheetDescription({ className, ...props }: ComponentPropsWithoutRef<typeof SheetPrimitive.Description>) {
  return <SheetPrimitive.Description className={cn("text-sm text-muted-foreground", className)} data-slot="sheet-description" {...props} />;
}
