import {
  createContext,
  isValidElement,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ComponentPropsWithoutRef,
  type ReactNode
} from "react";
import { AlertCircle, CheckCircle2, Info, TriangleAlert, X } from "lucide-react";
import { Toast as ToastPrimitive } from "radix-ui";
import { cva, type VariantProps } from "class-variance-authority";
import { cn } from "../../lib/cn";
import { MetronicButton } from "./Button";

const toastVariants = cva(
  "grid w-full gap-1 rounded-lg border bg-background p-4 pe-10 text-sm text-foreground shadow-lg shadow-black/10 data-[state=open]:animate-in data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=open]:fade-in-0 data-[state=closed]:slide-out-to-right-full data-[state=open]:slide-in-from-right-full data-[swipe=end]:translate-x-[var(--radix-toast-swipe-end-x)] data-[swipe=move]:translate-x-[var(--radix-toast-swipe-move-x)] data-[swipe=move]:transition-none",
  {
    variants: {
      variant: {
        secondary: "border-border",
        primary: "border-primary/20 bg-primary/10 [&_[data-slot=toast-icon]]:text-primary",
        destructive: "border-red-200 bg-red-50 text-red-950 dark:border-red-900 dark:bg-red-950 dark:text-red-100",
        success: "border-green-200 bg-green-50 text-green-950 dark:border-green-900 dark:bg-green-950 dark:text-green-100",
        info: "border-blue-200 bg-blue-50 text-blue-950 dark:border-blue-900 dark:bg-blue-950 dark:text-blue-100",
        warning: "border-amber-200 bg-amber-50 text-amber-950 dark:border-amber-900 dark:bg-amber-950 dark:text-amber-100"
      }
    },
    defaultVariants: {
      variant: "info"
    }
  }
);

const viewportPositionClassNames = {
  "bottom-center": "bottom-[max(1rem,env(safe-area-inset-bottom))] left-1/2 -translate-x-1/2",
  "bottom-left": "bottom-[max(1rem,env(safe-area-inset-bottom))] left-[max(1rem,env(safe-area-inset-left))]",
  "bottom-right": "bottom-[max(1rem,env(safe-area-inset-bottom))] right-[max(1rem,env(safe-area-inset-right))] max-sm:left-1/2 max-sm:right-auto max-sm:-translate-x-1/2",
  "top-center": "left-1/2 top-[max(1rem,env(safe-area-inset-top))] -translate-x-1/2",
  "top-left": "left-[max(1rem,env(safe-area-inset-left))] top-[max(1rem,env(safe-area-inset-top))]",
  "top-right": "right-[max(1rem,env(safe-area-inset-right))] top-[max(1rem,env(safe-area-inset-top))]"
};

const iconByVariant = {
  secondary: Info,
  primary: Info,
  destructive: AlertCircle,
  success: CheckCircle2,
  info: Info,
  warning: TriangleAlert
};

export type MetronicToastVariant = NonNullable<VariantProps<typeof toastVariants>["variant"]>;
export type MetronicToastPosition = keyof typeof viewportPositionClassNames;

export type MetronicToastOptions = {
  action?: ReactNode;
  description?: ReactNode;
  /** @deprecated Provider toasts are always dismissible for accessibility. */
  dismissible?: boolean;
  duration?: number;
  id?: string;
  title: ReactNode;
  variant?: MetronicToastVariant;
};

type MetronicToastState = Required<Pick<MetronicToastOptions, "dismissible" | "id" | "variant">> &
  Omit<MetronicToastOptions, "dismissible" | "id" | "variant"> & {
    instanceId: number;
    open: boolean;
  };

export type MetronicToastContextValue = {
  dismissToast: (id: string) => void;
  toast: (options: MetronicToastOptions) => string;
};

export type MetronicToastProviderProps = {
  children: ReactNode;
  defaultDuration?: number;
  maxToasts?: number;
  position?: MetronicToastPosition;
  swipeDirection?: ComponentPropsWithoutRef<typeof ToastPrimitive.Provider>["swipeDirection"];
};

const MetronicToastContext = createContext<MetronicToastContextValue | null>(null);

const routineToastMinimumDuration = 6000;
const routineToastMaximumDuration = 10000;
const routineToastOrientationDuration = 2000;
const routineToastWordsPerMinute = 180;

function countWords(value: string) {
  const normalized = value.trim();
  return normalized ? normalized.split(/\s+/u).length : 0;
}

export function getMetronicToastWordCount(node: ReactNode): number {
  if (typeof node === "string" || typeof node === "number" || typeof node === "bigint") {
    return countWords(String(node));
  }

  if (Array.isArray(node)) {
    return node.reduce((total, child) => total + getMetronicToastWordCount(child), 0);
  }

  if (isValidElement<{ children?: ReactNode }>(node)) {
    return getMetronicToastWordCount(node.props.children);
  }

  return 0;
}

export function getMetronicToastDuration(options: MetronicToastOptions, defaultDuration?: number) {
  if (options.duration !== undefined) {
    return options.duration;
  }

  if (defaultDuration !== undefined) {
    return defaultDuration;
  }

  const variant = options.variant ?? "info";
  const hasAction = options.action !== undefined && options.action !== null && options.action !== false;
  if (variant === "warning" || variant === "destructive" || hasAction) {
    return Infinity;
  }

  const wordCount =
    getMetronicToastWordCount(options.title) + getMetronicToastWordCount(options.description);
  const readingDuration = Math.ceil((wordCount / (routineToastWordsPerMinute / 60)) * 1000);

  return Math.min(
    routineToastMaximumDuration,
    Math.max(routineToastMinimumDuration, routineToastOrientationDuration + readingDuration)
  );
}

function normalizeVisibleToastLimit(maxToasts: number) {
  if (!Number.isFinite(maxToasts)) {
    return 3;
  }

  return Math.min(3, Math.max(1, Math.floor(maxToasts)));
}

function isBrowserWindowActive() {
  if (typeof document === "undefined") {
    return true;
  }

  const hasDocumentFocus = typeof document.hasFocus !== "function" || document.hasFocus();
  return document.visibilityState !== "hidden" && hasDocumentFocus;
}

export function MetronicToastProvider({
  children,
  defaultDuration,
  maxToasts = 3,
  position = "bottom-right",
  swipeDirection = "right"
}: MetronicToastProviderProps) {
  const [toasts, setToasts] = useState<MetronicToastState[]>([]);
  const counterRef = useRef(0);
  const removeTimersRef = useRef(new Map<string, ReturnType<typeof setTimeout>>());
  const windowActiveRef = useRef(isBrowserWindowActive());
  const visibleToastLimit = normalizeVisibleToastLimit(maxToasts);

  function clearToastTimer(timers: Map<string, ReturnType<typeof setTimeout>>, id: string) {
    const timer = timers.get(id);
    if (!timer) {
      return;
    }

    clearTimeout(timer);
    timers.delete(id);
  }

  const removeToast = useCallback((id: string) => {
    clearToastTimer(removeTimersRef.current, id);

    setToasts((current) => current.filter((toast) => toast.id !== id));
  }, []);

  const dismissToast = useCallback(
    (id: string) => {
      setToasts((current) => current.map((toast) => (toast.id === id ? { ...toast, open: false } : toast)));

      if (!removeTimersRef.current.has(id)) {
        const timer = setTimeout(() => removeToast(id), 240);
        removeTimersRef.current.set(id, timer);
      }
    },
    [removeToast]
  );

  const toast = useCallback(
    (options: MetronicToastOptions) => {
      const id = options.id ?? `metronic-toast-${Date.now()}-${counterRef.current++}`;
      clearToastTimer(removeTimersRef.current, id);

      const nextToast: MetronicToastState = {
        ...options,
        dismissible: true,
        duration: getMetronicToastDuration(options, defaultDuration),
        id,
        instanceId: counterRef.current++,
        open: true,
        variant: options.variant ?? "info"
      };

      setToasts((current) => {
        const existingIndex = current.findIndex((item) => item.id === id);
        if (existingIndex < 0) {
          return [...current, nextToast];
        }

        return current.map((item, index) => (index === existingIndex ? nextToast : item));
      });
      return id;
    },
    [defaultDuration]
  );

  const value = useMemo<MetronicToastContextValue>(() => ({ dismissToast, toast }), [dismissToast, toast]);

  useEffect(() => {
    if (toasts.length === 0) {
      return;
    }

    const timer = window.setTimeout(() => {
      const viewport = document.querySelector<HTMLElement>('[data-slot="toast-viewport"]');
      const viewportWrapper = viewport?.parentElement;
      const hasActiveViewportFocus = viewportWrapper?.contains(document.activeElement) ?? false;
      const hasPointerInViewport = viewportWrapper?.matches(":hover") ?? false;
      if (viewportWrapper && !windowActiveRef.current) {
        viewportWrapper.dispatchEvent(new PointerEvent("pointermove"));
        return;
      }

      // A focused final toast can disappear before Radix observes focus leaving
      // its viewport. Resume only when no real pause condition still exists.
      if (viewportWrapper && windowActiveRef.current && !hasActiveViewportFocus && !hasPointerInViewport) {
        viewportWrapper.dispatchEvent(new PointerEvent("pointerleave"));
      }
    }, 0);

    return () => window.clearTimeout(timer);
  }, [toasts]);

  useEffect(
    () => {
      const markWindowInactive = () => {
        windowActiveRef.current = false;
      };
      const markWindowActive = () => {
        windowActiveRef.current = true;
      };
      window.addEventListener("blur", markWindowInactive);
      window.addEventListener("focus", markWindowActive);

      return () => {
        window.removeEventListener("blur", markWindowInactive);
        window.removeEventListener("focus", markWindowActive);
        for (const timer of removeTimersRef.current.values()) {
          clearTimeout(timer);
        }

        removeTimersRef.current.clear();
      };
    },
    []
  );

  return (
    <MetronicToastContext.Provider value={value}>
      <ToastPrimitive.Provider duration={Infinity} swipeDirection={swipeDirection}>
        {children}
        {toasts.slice(0, visibleToastLimit).map((item) => (
          <MetronicToast
            action={item.action}
            description={item.description}
            dismissible={item.dismissible}
            duration={item.duration}
            id={item.id}
            key={getMetronicToastRenderKey(item)}
            open={item.open}
            title={item.title}
            variant={item.variant}
            onOpenChange={(open) => {
              if (!open) {
                dismissToast(item.id);
              }
            }}
          />
        ))}
        <MetronicToastViewport position={position} />
      </ToastPrimitive.Provider>
    </MetronicToastContext.Provider>
  );
}

export function useMetronicToast() {
  const context = useContext(MetronicToastContext);

  if (!context) {
    throw new Error("useMetronicToast must be used within MetronicToastProvider.");
  }

  return context;
}

export type MetronicToastProps = Omit<ComponentPropsWithoutRef<typeof ToastPrimitive.Root>, "children" | "title"> & {
  action?: ReactNode;
  description?: ReactNode;
  dismissible?: boolean;
  title: ReactNode;
  variant?: MetronicToastVariant;
};

export function MetronicToast({
  action,
  className,
  description,
  dismissible = true,
  title,
  variant = "info",
  ...props
}: MetronicToastProps) {
  const Icon = iconByVariant[variant];

  return (
    <ToastPrimitive.Root
      className={cn(toastVariants({ variant }), className)}
      data-slot="toast"
      role={variant === "destructive" ? "alert" : "status"}
      {...props}
    >
      <div className="flex min-w-0 items-start gap-3">
        <Icon aria-hidden="true" className="mt-0.5 size-5 shrink-0" data-slot="toast-icon" />
        <div className="min-w-0 flex-1 space-y-1">
          <ToastPrimitive.Title className="font-semibold" data-slot="toast-title">
            {title}
          </ToastPrimitive.Title>
          {description ? (
            <ToastPrimitive.Description className="text-sm opacity-80" data-slot="toast-description">
              {description}
            </ToastPrimitive.Description>
          ) : null}
          {action ? <div className="pt-1" data-slot="toast-action">{action}</div> : null}
        </div>
      </div>
      {dismissible ? (
        <ToastPrimitive.Close asChild>
          <MetronicButton
            aria-label="Dismiss notification"
            className="absolute end-2 top-2 size-6 opacity-60 hover:opacity-100"
            mode="icon"
            size="sm"
            type="button"
            variant="inverse"
          >
            <X className="size-4" />
          </MetronicButton>
        </ToastPrimitive.Close>
      ) : null}
    </ToastPrimitive.Root>
  );
}

export type MetronicToastViewportProps = ComponentPropsWithoutRef<typeof ToastPrimitive.Viewport> & {
  position?: MetronicToastPosition;
};

export function MetronicToastViewport({
  className,
  position = "bottom-right",
  ...props
}: MetronicToastViewportProps) {
  return (
    <ToastPrimitive.Viewport
      className={cn(
        "fixed z-[100] flex max-h-screen w-[calc(100vw-2rem)] max-w-sm flex-col gap-2 outline-none",
        viewportPositionClassNames[position],
        className
      )}
      data-slot="toast-viewport"
      {...props}
    />
  );
}

export { toastVariants };

export function getMetronicToastRenderKey(toast: { id: string; instanceId: number }) {
  return `${toast.id}:${toast.instanceId}`;
}
