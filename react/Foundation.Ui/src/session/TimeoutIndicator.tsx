import { useCallback, useEffect, useId, useRef, useState, type KeyboardEvent as ReactKeyboardEvent } from "react";
import { createPortal } from "react-dom";
import { Clock3 } from "lucide-react";
import { useLocation } from "react-router-dom";
import { useAuth } from "../auth/useAuth";
import { cn } from "../utilities/cn";

const activityCoalesceMilliseconds = 750;
const warningWindowMilliseconds = 60_000;

export function TimeoutIndicator({
  enabled = false,
  compact = false,
  docked = false
}: {
  enabled?: boolean;
  compact?: boolean;
  docked?: boolean;
}) {
  const { extendSession, logout, sessionExpiresAtUtc, status } = useAuth();
  const location = useLocation();
  const [now, setNow] = useState(() => Date.now());
  const [warningDismissedForExpiry, setWarningDismissedForExpiry] = useState<string | null>(null);
  const [isRefreshing, setIsRefreshing] = useState(false);
  const [refreshError, setRefreshError] = useState<string | null>(null);
  const expiredSessionRef = useRef<string | null>(null);
  const activityTimerRef = useRef<number | null>(null);
  const extendingRef = useRef(false);
  const routeRef = useRef(`${location.pathname}${location.search}${location.hash}`);

  useEffect(() => {
    expiredSessionRef.current = null;
    setWarningDismissedForExpiry(null);
    setRefreshError(null);
    // The timestamp comes only from a successful server response or shared
    // storage reconciliation. Re-read the local clock so the new server-derived
    // interval is visible immediately rather than waiting for the next tick.
    setNow(Date.now());
  }, [sessionExpiresAtUtc]);

  const requestActivityExtension = useCallback(() => {
    if (!enabled || status !== "authenticated" || !sessionExpiresAtUtc || activityTimerRef.current !== null || extendingRef.current) {
      return;
    }

    activityTimerRef.current = window.setTimeout(() => {
      activityTimerRef.current = null;
      extendingRef.current = true;
      void extendSession()
        .then(() => {
          setWarningDismissedForExpiry(null);
          setRefreshError(null);
        })
        .catch(() => {
          // The countdown remains bound to the last server deadline. A failed
          // activity extension must never create a client-side extension.
          setRefreshError("We could not refresh your secure session. Your current expiry has not changed. Try again or sign in again.");
        })
        .finally(() => {
          extendingRef.current = false;
        });
    }, activityCoalesceMilliseconds);
  }, [enabled, extendSession, sessionExpiresAtUtc, status]);

  useEffect(() => {
    if (!enabled || status !== "authenticated" || !sessionExpiresAtUtc) {
      return;
    }

    const handleActivity = (event: Event) => {
      const target = event.target;
      if (target instanceof Element && target.closest("[data-foundation-session-warning]")) {
        return;
      }

      requestActivityExtension();
    };

    window.addEventListener("pointerdown", handleActivity);
    window.addEventListener("click", handleActivity);
    window.addEventListener("keydown", handleActivity);
    window.addEventListener("change", handleActivity);
    return () => {
      window.removeEventListener("pointerdown", handleActivity);
      window.removeEventListener("click", handleActivity);
      window.removeEventListener("keydown", handleActivity);
      window.removeEventListener("change", handleActivity);
      if (activityTimerRef.current !== null) {
        window.clearTimeout(activityTimerRef.current);
        activityTimerRef.current = null;
      }
    };
  }, [enabled, requestActivityExtension, sessionExpiresAtUtc, status]);

  useEffect(() => {
    const nextRoute = `${location.pathname}${location.search}${location.hash}`;
    if (routeRef.current === nextRoute) {
      return;
    }

    routeRef.current = nextRoute;
    requestActivityExtension();
  }, [location.hash, location.pathname, location.search, requestActivityExtension]);

  useEffect(() => {
    if (!enabled || status !== "authenticated" || !sessionExpiresAtUtc) {
      return;
    }

    const sessionExpiry = Date.parse(sessionExpiresAtUtc);
    if (!Number.isFinite(sessionExpiry)) {
      return;
    }

    const update = () => {
      const current = Date.now();
      setNow(current);
      if (current >= sessionExpiry && expiredSessionRef.current !== sessionExpiresAtUtc) {
        expiredSessionRef.current = sessionExpiresAtUtc;
        void logout();
      }
    };

    update();
    const interval = window.setInterval(update, 1000);
    document.addEventListener("visibilitychange", update);
    return () => {
      window.clearInterval(interval);
      document.removeEventListener("visibilitychange", update);
    };
  }, [enabled, logout, sessionExpiresAtUtc, status]);

  if (!enabled || status !== "authenticated" || !sessionExpiresAtUtc) {
    return null;
  }

  const sessionExpiry = Date.parse(sessionExpiresAtUtc);
  if (!Number.isFinite(sessionExpiry)) {
    return null;
  }

  const remainingSeconds = Math.max(0, Math.ceil((sessionExpiry - now) / 1000));
  if (remainingSeconds === 0) {
    return null;
  }

  const countdown = formatCountdown(remainingSeconds);
  const accessibleLabel = `Session expires in ${formatAccessibleCountdown(remainingSeconds)}`;
  const warningVisible = remainingSeconds <= warningWindowMilliseconds / 1000 && warningDismissedForExpiry !== sessionExpiresAtUtc;
  const refreshFromWarning = async () => {
    if (isRefreshing) {
      return;
    }

    setIsRefreshing(true);
    try {
      await extendSession();
      setWarningDismissedForExpiry(null);
      setRefreshError(null);
    } catch {
      // Keep the existing server deadline visible if a manual refresh cannot
      // be completed. The user can retry or choose to sign in again.
      setRefreshError("We could not refresh your secure session. Your current expiry has not changed. Try again or sign in again.");
    } finally {
      setIsRefreshing(false);
    }
  };

  const warning = warningVisible ? (
    <SessionExpiryWarningDialog
      isRefreshing={isRefreshing}
      refreshError={refreshError}
      onDismiss={() => setWarningDismissedForExpiry(sessionExpiresAtUtc)}
      onLogout={() => void logout()}
      onRefresh={() => void refreshFromWarning()}
      remainingSeconds={remainingSeconds}
    />
  ) : null;

  if (compact) {
    return (
      <>
        <div
          aria-label={accessibleLabel}
          className={cn(
            "flex items-center justify-center gap-1 bg-[var(--foundation-color-info)] text-xs font-bold tabular-nums text-white",
            docked
              ? "h-full min-h-11 w-full min-w-0 rounded-none px-1 shadow-none"
              : "h-10 min-w-16 rounded-md border border-[var(--foundation-color-info)] px-1.5 shadow-sm"
          )}
          data-foundation-session-timeout="compact"
          data-foundation-session-timeout-docked={docked || undefined}
          title={accessibleLabel}
        >
          <Clock3 aria-hidden="true" className="size-3.5 shrink-0" />
          <span>{countdown}</span>
        </div>
        {warning}
      </>
    );
  }

  return (
    <>
      <div
        aria-label={accessibleLabel}
        className="flex items-center justify-center gap-2 rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] px-3 py-2 text-sm font-medium tabular-nums text-[var(--foundation-color-text-muted)]"
        data-foundation-session-timeout="expanded"
        title={accessibleLabel}
      >
        <Clock3 aria-hidden="true" className="h-4 w-4 text-[var(--foundation-color-text-subtle)]" />
        <span>{countdown}</span>
      </div>
      {warning}
    </>
  );
}

function SessionExpiryWarningDialog({
  isRefreshing,
  onDismiss,
  onLogout,
  onRefresh,
  refreshError,
  remainingSeconds
}: {
  isRefreshing: boolean;
  onDismiss: () => void;
  onLogout: () => void;
  onRefresh: () => void;
  refreshError: string | null;
  remainingSeconds: number;
}) {
  const [portalHost] = useState<HTMLDivElement | null>(() =>
    typeof document === "undefined" ? null : document.createElement("div")
  );
  const dialogRef = useRef<HTMLDivElement | null>(null);
  const primaryControlRef = useRef<HTMLButtonElement | null>(null);
  const restoreFocusRef = useRef<HTMLElement | null>(null);
  const titleId = useId();
  const descriptionId = useId();

  const focusPrimaryControl = useCallback(() => {
    primaryControlRef.current?.focus();
  }, []);

  useEffect(() => {
    if (!portalHost) {
      return;
    }

    const activeElement = document.activeElement;
    restoreFocusRef.current = activeElement instanceof HTMLElement ? activeElement : null;
    portalHost.dataset.foundationSessionWarningRoot = "true";
    document.body.append(portalHost);

    const backgroundSiblings = Array.from(document.body.children)
      .filter((element) => element !== portalHost)
      .map((element) => ({
        element,
        ariaHidden: element.getAttribute("aria-hidden"),
        inert: element.hasAttribute("inert")
      }));
    for (const sibling of backgroundSiblings) {
      sibling.element.setAttribute("aria-hidden", "true");
      sibling.element.setAttribute("inert", "");
    }

    const containBackgroundInteraction = (event: Event) => {
      const target = event.target;
      if (target instanceof Node && portalHost.contains(target)) {
        return;
      }

      event.preventDefault();
      event.stopPropagation();
      focusPrimaryControl();
    };
    document.addEventListener("pointerdown", containBackgroundInteraction, true);
    document.addEventListener("click", containBackgroundInteraction, true);
    document.addEventListener("keydown", containBackgroundInteraction, true);
    document.addEventListener("focusin", containBackgroundInteraction, true);
    focusPrimaryControl();

    return () => {
      document.removeEventListener("pointerdown", containBackgroundInteraction, true);
      document.removeEventListener("click", containBackgroundInteraction, true);
      document.removeEventListener("keydown", containBackgroundInteraction, true);
      document.removeEventListener("focusin", containBackgroundInteraction, true);
      for (const sibling of backgroundSiblings) {
        if (sibling.ariaHidden === null) {
          sibling.element.removeAttribute("aria-hidden");
        } else {
          sibling.element.setAttribute("aria-hidden", sibling.ariaHidden);
        }
        if (!sibling.inert) {
          sibling.element.removeAttribute("inert");
        }
      }
      portalHost.remove();
      if (restoreFocusRef.current?.isConnected) {
        restoreFocusRef.current.focus();
      }
    };
  }, [focusPrimaryControl, portalHost]);

  if (!portalHost) {
    return null;
  }

  const focusableControls = () =>
    Array.from(dialogRef.current?.querySelectorAll<HTMLButtonElement>("button:not([disabled])") ?? []);
  const handleKeyDown = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    if (event.key === "Escape") {
      event.preventDefault();
      onDismiss();
      return;
    }

    if (event.key !== "Tab") {
      return;
    }

    const controls = focusableControls();
    if (controls.length === 0) {
      event.preventDefault();
      return;
    }

    const first = controls[0];
    const last = controls[controls.length - 1];
    const activeElement = document.activeElement;
    if (event.shiftKey && (activeElement === first || !dialogRef.current?.contains(activeElement))) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && (activeElement === last || !dialogRef.current?.contains(activeElement))) {
      event.preventDefault();
      first.focus();
    }
  };

  return createPortal(
    <div
      aria-describedby={descriptionId}
      aria-labelledby={titleId}
      aria-modal="true"
      className="fixed inset-0 z-50 grid place-items-center bg-black/40 p-4"
      data-foundation-session-warning
      onKeyDown={handleKeyDown}
      ref={dialogRef}
      role="dialog"
    >
      <div className="w-full max-w-md rounded-lg border border-border bg-background p-6 shadow-xl">
        <h2 className="text-lg font-semibold" id={titleId}>Your session is about to expire</h2>
        <p className="mt-2 text-sm text-muted-foreground" id={descriptionId}>
          You will be signed out in {formatAccessibleCountdown(remainingSeconds)} unless you refresh your secure session.
        </p>
        {refreshError ? <p className="mt-2 text-sm font-medium text-destructive" role="alert">{refreshError}</p> : null}
        <div className="mt-5 flex flex-wrap justify-end gap-2">
          <button
            className="rounded-md border border-border px-3 py-2 text-sm font-medium"
            onClick={onDismiss}
            ref={primaryControlRef}
            type="button"
          >
            Keep working
          </button>
          <button
            className="rounded-md border border-border px-3 py-2 text-sm font-medium"
            onClick={onLogout}
            type="button"
          >
            Log out now
          </button>
          <button
            className="rounded-md bg-primary px-3 py-2 text-sm font-medium text-primary-foreground disabled:opacity-60"
            disabled={isRefreshing}
            onClick={onRefresh}
            type="button"
          >
            {isRefreshing ? "Refreshing…" : "Refresh session"}
          </button>
        </div>
      </div>
    </div>,
    portalHost
  );
}

function formatCountdown(totalSeconds: number) {
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds % 60;
  return `${minutes}:${seconds.toString().padStart(2, "0")}`;
}

function formatAccessibleCountdown(totalSeconds: number) {
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds % 60;
  if (minutes === 0) {
    return `${seconds} second${seconds === 1 ? "" : "s"}`;
  }

  return `${minutes} minute${minutes === 1 ? "" : "s"} ${seconds} second${seconds === 1 ? "" : "s"}`;
}
