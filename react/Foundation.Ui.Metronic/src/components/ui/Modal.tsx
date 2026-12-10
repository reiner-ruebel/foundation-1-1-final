import { useCallback, useState, type ComponentPropsWithoutRef } from "react";
import { X } from "lucide-react";
import { Dialog as ModalPrimitive } from "radix-ui";
import { cn } from "../../lib/cn";

export type MetronicModalSize = "sm" | "md" | "lg" | "xl" | "full";

export function MetronicModal(props: ComponentPropsWithoutRef<typeof ModalPrimitive.Root>) {
  return <ModalPrimitive.Root data-slot="modal" {...props} />;
}

export function MetronicModalTrigger(props: ComponentPropsWithoutRef<typeof ModalPrimitive.Trigger>) {
  return <ModalPrimitive.Trigger data-slot="modal-trigger" {...props} />;
}

export function MetronicModalClose(props: ComponentPropsWithoutRef<typeof ModalPrimitive.Close>) {
  return <ModalPrimitive.Close data-slot="modal-close" {...props} />;
}

export function MetronicModalPortal(props: ComponentPropsWithoutRef<typeof ModalPrimitive.Portal>) {
  return <ModalPrimitive.Portal data-slot="modal-portal" {...props} />;
}

export function MetronicModalOverlay({ className, ...props }: ComponentPropsWithoutRef<typeof ModalPrimitive.Overlay>) {
  return (
    <ModalPrimitive.Overlay
      className={cn(
        "fixed inset-0 z-50 bg-black/45 data-[state=closed]:animate-out data-[state=open]:animate-in data-[state=closed]:fade-out-0 data-[state=open]:fade-in-0",
        className
      )}
      data-slot="modal-overlay"
      {...props}
    />
  );
}

export type MetronicModalContentProps = ComponentPropsWithoutRef<typeof ModalPrimitive.Content> & {
  close?: boolean;
  closeLabel?: string;
  disableDismiss?: boolean;
  overlay?: boolean;
  size?: MetronicModalSize;
  submitting?: boolean;
};

export function MetronicModalContent({
  children,
  className,
  close = true,
  closeLabel = "Close",
  disableDismiss = false,
  onEscapeKeyDown,
  onPointerDownOutside,
  overlay = true,
  size = "md",
  submitting = false,
  ...props
}: MetronicModalContentProps) {
  const preventDismiss = disableDismiss || submitting;

  return (
    <MetronicModalPortal>
      {overlay ? <MetronicModalOverlay /> : null}
      <ModalPrimitive.Content
        className={cn(
          "fixed left-1/2 top-1/2 z-50 flex max-h-[calc(100svh-1rem)] w-[calc(100vw-1rem)] -translate-x-1/2 -translate-y-1/2 flex-col overflow-hidden rounded-lg border border-border bg-background shadow-lg shadow-black/10 outline-none data-[state=closed]:animate-out data-[state=open]:animate-in data-[state=closed]:fade-out-0 data-[state=open]:fade-in-0 data-[state=closed]:zoom-out-95 data-[state=open]:zoom-in-95 sm:max-h-[min(88vh,54rem)]",
          size === "sm" && "sm:max-w-md",
          size === "md" && "sm:max-w-xl",
          size === "lg" && "sm:max-w-3xl",
          size === "xl" && "sm:max-w-5xl",
          size === "full" && "sm:max-w-[min(72rem,calc(100vw-3rem))]",
          className
        )}
        data-slot="modal-content"
        onEscapeKeyDown={(event) => {
          onEscapeKeyDown?.(event);
          if (!event.defaultPrevented && preventDismiss) {
            event.preventDefault();
          }
        }}
        onPointerDownOutside={(event) => {
          onPointerDownOutside?.(event);
          if (!event.defaultPrevented && preventDismiss) {
            event.preventDefault();
          }
        }}
        {...props}
      >
        {children}
        {close ? (
          <ModalPrimitive.Close
            aria-label={closeLabel}
            className="absolute end-4 top-4 rounded-sm opacity-70 transition-opacity hover:opacity-100 focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2 disabled:pointer-events-none disabled:opacity-40"
            disabled={preventDismiss}
          >
            <X className="size-4" aria-hidden="true" />
            <span className="sr-only">{closeLabel}</span>
          </ModalPrimitive.Close>
        ) : null}
      </ModalPrimitive.Content>
    </MetronicModalPortal>
  );
}

export function MetronicModalHeader({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return (
    <div
      className={cn("flex shrink-0 flex-col gap-1.5 border-b border-border px-5 py-4 pe-12 text-left", className)}
      data-slot="modal-header"
      {...props}
    />
  );
}

export function MetronicModalBody({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return (
    <div
      className={cn("foundation-scroll-boundary kt-scrollable-y-auto min-h-0 flex-1 overflow-y-auto px-5 py-4", className)}
      data-slot="modal-body"
      {...props}
    />
  );
}

export function MetronicModalFooter({ className, ...props }: ComponentPropsWithoutRef<"div">) {
  return (
    <div
      className={cn("flex shrink-0 flex-col-reverse gap-2 border-t border-border px-5 py-4 sm:flex-row sm:justify-end", className)}
      data-slot="modal-footer"
      {...props}
    />
  );
}

export function MetronicModalTitle({ className, ...props }: ComponentPropsWithoutRef<typeof ModalPrimitive.Title>) {
  return (
    <ModalPrimitive.Title
      className={cn("text-lg font-semibold tracking-normal text-foreground", className)}
      data-slot="modal-title"
      {...props}
    />
  );
}

export function MetronicModalDescription({ className, ...props }: ComponentPropsWithoutRef<typeof ModalPrimitive.Description>) {
  return (
    <ModalPrimitive.Description
      className={cn("text-sm leading-6 text-muted-foreground", className)}
      data-slot="modal-description"
      {...props}
    />
  );
}

export type UseMetronicModalCloseGuardOptions = {
  disabled?: boolean;
  isDirty: boolean;
  onOpenChange: (open: boolean) => void;
  open: boolean;
};

export function useMetronicModalCloseGuard({
  disabled = false,
  isDirty,
  onOpenChange,
  open
}: UseMetronicModalCloseGuardOptions) {
  const [confirmationOpen, setConfirmationOpen] = useState(false);

  const requestClose = useCallback(() => {
    if (disabled) {
      return;
    }

    if (isDirty) {
      setConfirmationOpen(true);
      return;
    }

    onOpenChange(false);
  }, [disabled, isDirty, onOpenChange]);

  const handleOpenChange = useCallback(
    (nextOpen: boolean) => {
      if (nextOpen) {
        onOpenChange(true);
        return;
      }

      if (open) {
        requestClose();
      }
    },
    [onOpenChange, open, requestClose]
  );

  const discardChanges = useCallback(() => {
    setConfirmationOpen(false);
    onOpenChange(false);
  }, [onOpenChange]);

  const continueEditing = useCallback(() => {
    setConfirmationOpen(false);
  }, []);

  return {
    confirmationOpen,
    continueEditing,
    discardChanges,
    requestClose,
    setConfirmationOpen,
    onOpenChange: handleOpenChange
  };
}
