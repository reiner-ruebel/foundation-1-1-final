import type { KeyboardEvent, MouseEvent, ReactNode } from "react";
import { cn } from "../../lib/cn";
import { MetronicCard, MetronicCardContent } from "./Card";
import { MetronicStateNotice } from "./StateNotice";

export type MetronicEntityCardCollectionProps<TItem> = {
  "aria-label"?: string;
  className?: string;
  emptyDescription?: ReactNode;
  emptyTitle?: string;
  getItemKey: (item: TItem, index: number) => string;
  isLoading?: boolean;
  items: readonly TItem[];
  renderItem: (item: TItem, index: number) => ReactNode;
};

export function MetronicEntityCardCollection<TItem>({
  "aria-label": ariaLabel,
  className,
  emptyDescription = "No items are available for this view.",
  emptyTitle = "No items found",
  getItemKey,
  isLoading = false,
  items,
  renderItem
}: MetronicEntityCardCollectionProps<TItem>) {
  if (isLoading) {
    return (
      <MetronicStateNotice kind="loading" title="Loading items" className={className}>
        The collection is being loaded.
      </MetronicStateNotice>
    );
  }

  if (!items.length) {
    return (
      <MetronicStateNotice kind="empty" title={emptyTitle} className={className}>
        {emptyDescription}
      </MetronicStateNotice>
    );
  }

  return (
    <div
      aria-label={ariaLabel}
      className={cn("grid gap-4 sm:grid-cols-2 xl:grid-cols-3", className)}
      data-slot="entity-card-collection"
      role={ariaLabel ? "list" : undefined}
    >
      {items.map((item, index) => (
        <div key={getItemKey(item, index)} role={ariaLabel ? "listitem" : undefined}>
          {renderItem(item, index)}
        </div>
      ))}
    </div>
  );
}

export type MetronicEntityCardProps = {
  actions?: ReactNode;
  children?: ReactNode;
  className?: string;
  contentClassName?: string;
  marker?: ReactNode;
  meta?: ReactNode;
  onClick?: (event: MouseEvent<HTMLDivElement> | KeyboardEvent<HTMLDivElement>) => void;
  onKeyDown?: (event: KeyboardEvent<HTMLDivElement>) => void;
  selected?: boolean;
  subdued?: boolean;
  title: ReactNode;
};

export function MetronicEntityCard({
  actions,
  children,
  className,
  contentClassName,
  marker,
  meta,
  onClick,
  onKeyDown,
  selected = false,
  subdued = false,
  title
}: MetronicEntityCardProps) {
  const interactive = Boolean(onClick);

  return (
    <MetronicCard
      className={cn(
        "h-full transition-colors",
        selected && "border-primary ring-2 ring-primary/15",
        subdued && "bg-muted/35 opacity-80",
        interactive && "cursor-pointer hover:border-primary/50",
        className
      )}
      data-selected={selected ? "true" : undefined}
      onClick={(event) => {
        if (!isMetronicEntityCardInteractiveTarget(event.target)) {
          onClick?.(event);
        }
      }}
      tabIndex={interactive ? 0 : undefined}
      onKeyDown={(event) => {
        onKeyDown?.(event);
        if (event.defaultPrevented || isMetronicEntityCardInteractiveTarget(event.target)) {
          return;
        }

        if (interactive && (event.key === "Enter" || event.key === " ")) {
          event.preventDefault();
          onClick?.(event);
        }
      }}
      role={interactive ? "button" : undefined}
    >
      <MetronicCardContent className={cn("flex h-full flex-col gap-4", contentClassName)}>
        <div className="grid grid-cols-[auto_minmax(0,1fr)_auto] items-start gap-3">
          {marker}
          <div className="min-w-0">
            <div className="truncate text-sm font-semibold text-foreground">{title}</div>
            {meta ? <div className="mt-1 flex flex-wrap items-center gap-1.5">{meta}</div> : null}
          </div>
          {actions}
        </div>
        {children ? <div className="min-w-0 grow">{children}</div> : null}
      </MetronicCardContent>
    </MetronicCard>
  );
}

function isMetronicEntityCardInteractiveTarget(target: EventTarget | null) {
  return target instanceof Element && Boolean(target.closest("button, a, input, select, textarea, [role='menuitem'], [role='checkbox']"));
}
