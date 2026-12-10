import type { CSSProperties, ReactNode } from "react";
import { RefreshCw, X } from "lucide-react";
import { cn } from "../../lib/cn";
import { MetronicButton } from "../ui/Button";

export type MetronicNotificationInboxItem = {
  id: string;
  title: ReactNode;
  content?: ReactNode;
  meta: ReactNode;
  isRead: boolean;
  canOpen?: boolean;
  isBusy?: boolean;
  onOpen?: () => void;
  onDismiss: () => void;
};

export type MetronicNotificationInboxProps = {
  title?: ReactNode;
  summary: ReactNode;
  feedback?: ReactNode;
  isRefreshing?: boolean;
  refreshDisabled?: boolean;
  onRefresh: () => void;
  items: MetronicNotificationInboxItem[];
  emptyMessage?: ReactNode;
  loadingMessage?: ReactNode;
  footer?: ReactNode;
  listStyle?: CSSProperties;
  listTestId?: string;
};

/** Shared notification-inbox presentation. Products retain ownership of
 * loading, authorization, destinations, read state, and dismissal behavior. */
export function MetronicNotificationInbox({
  emptyMessage = "No active notifications.",
  feedback,
  footer,
  isRefreshing = false,
  items,
  listStyle,
  listTestId,
  loadingMessage = "Loading notifications…",
  onRefresh,
  refreshDisabled = false,
  summary,
  title = "Notifications"
}: MetronicNotificationInboxProps) {
  return (
    <section aria-label="Notifications" data-slot="notification-inbox">
      <header className="border-b border-border/70 p-3" data-slot="notification-inbox-header">
        <div className="flex items-start justify-between gap-3">
          <div>
            <strong className="text-sm">{title}</strong>
            <p className="text-xs text-muted-foreground">{summary}</p>
          </div>
          <MetronicButton
            aria-label="Refresh notifications"
            disabled={isRefreshing || refreshDisabled}
            onClick={onRefresh}
            size="sm"
            type="button"
            variant="outline"
          >
            <RefreshCw aria-hidden="true" className={cn(isRefreshing && "animate-spin")} />
            {isRefreshing ? "Refreshing…" : "Refresh"}
          </MetronicButton>
        </div>
        {feedback ? <p aria-live="polite" className="mt-2 text-xs text-muted-foreground">{feedback}</p> : null}
      </header>

      <div
        className="foundation-scroll-area"
        data-testid={listTestId}
        data-slot="notification-inbox-list"
        style={listStyle}
      >
        {isRefreshing && items.length === 0 ? (
          <p className="px-3 py-4 text-sm text-muted-foreground">{loadingMessage}</p>
        ) : items.length === 0 ? (
          <p className="px-3 py-4 text-sm text-muted-foreground">{emptyMessage}</p>
        ) : items.map((item) => (
          <article
            className={cn(
              "border-b border-border/70 px-3 py-3 text-sm last:border-b-0",
              !item.isRead && "bg-primary/5"
            )}
            data-read-state={item.isRead ? "read" : "unread"}
            key={item.id}
          >
            <div className="flex items-start justify-between gap-3">
              <div className="min-w-0 flex-1">
                <h3 className={cn("text-sm text-foreground", item.isRead ? "font-normal" : "font-semibold")}>{item.title}</h3>
                {item.content ? <div className="mt-1 text-xs text-muted-foreground">{item.content}</div> : null}
                <p className="mt-1 text-xs text-muted-foreground">
                  {item.meta} · <span className={cn(!item.isRead && "font-semibold text-foreground")}>{item.isRead ? "Read" : "Unread"}</span>
                </p>
              </div>
              {item.canOpen && item.onOpen ? (
                <MetronicButton
                  aria-label={`Open ${typeof item.title === "string" ? item.title : "notification"}`}
                  disabled={item.isBusy}
                  mode="link"
                  onClick={item.onOpen}
                  size="sm"
                  type="button"
                  variant="dim"
                >
                  Open
                </MetronicButton>
              ) : null}
            </div>
            <MetronicButton
              className="mt-2"
              disabled={item.isBusy}
              onClick={item.onDismiss}
              size="sm"
              type="button"
              variant="ghost"
            >
              <X aria-hidden="true" />
              {item.isBusy ? "Working…" : "Dismiss"}
            </MetronicButton>
          </article>
        ))}
        {footer ? <div className="border-t border-border/70 px-3 py-2 text-xs text-muted-foreground">{footer}</div> : null}
      </div>
    </section>
  );
}
