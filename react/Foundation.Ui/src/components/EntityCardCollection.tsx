import type { KeyboardEvent, ReactNode } from "react";
import { cn } from "../utilities/cn";
import { EmptyState } from "./EmptyState";
import { LoadingState } from "./LoadingState";

type EntityCardCollectionProps<TItem> = {
  "aria-label"?: string;
  className?: string;
  emptyDescription?: string;
  emptyTitle?: string;
  getItemKey: (item: TItem, index: number) => string;
  isLoading?: boolean;
  items: readonly TItem[];
  renderItem: (item: TItem, index: number) => ReactNode;
};

export function EntityCardCollection<TItem>({
  "aria-label": ariaLabel,
  className,
  emptyDescription = "Adjust filters or refresh the collection.",
  emptyTitle = "No items found",
  getItemKey,
  isLoading = false,
  items,
  renderItem
}: EntityCardCollectionProps<TItem>) {
  if (isLoading) {
    return <LoadingState label="Loading items" />;
  }

  if (!items.length) {
    return <EmptyState title={emptyTitle} description={emptyDescription} />;
  }

  return (
    <div
      aria-label={ariaLabel}
      className={cn("grid gap-4 md:grid-cols-2 2xl:grid-cols-3", className)}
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

type EntityCardProps = {
  actions?: ReactNode;
  children?: ReactNode;
  className?: string;
  marker?: ReactNode;
  meta?: ReactNode;
  onClick?: () => void;
  selected?: boolean;
  subdued?: boolean;
  title: ReactNode;
};

export function EntityCard({
  actions,
  children,
  className,
  marker,
  meta,
  onClick,
  selected = false,
  subdued = false,
  title
}: EntityCardProps) {
  const interactive = Boolean(onClick);

  const handleKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (!interactive || (event.key !== "Enter" && event.key !== " ")) {
      return;
    }

    event.preventDefault();
    onClick?.();
  };

  return (
    <div
      className={cn(
        "flex h-full flex-col rounded-[var(--foundation-radius-card)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] p-4 shadow-[var(--foundation-shadow-card)] transition",
        selected &&
          "border-[var(--foundation-color-primary)] bg-[var(--foundation-color-primary-soft)] shadow-sm",
        subdued && "bg-[var(--foundation-color-surface-muted)] opacity-80",
        interactive && "cursor-pointer hover:border-[var(--foundation-color-primary)] focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--foundation-color-primary)]",
        className
      )}
      data-selected={selected ? "true" : undefined}
      onClick={onClick}
      onKeyDown={handleKeyDown}
      role={interactive ? "button" : undefined}
      tabIndex={interactive ? 0 : undefined}
    >
      <div className="grid grid-cols-[auto_minmax(0,1fr)_auto] items-start gap-3">
        {marker}
        <div className="min-w-0">
          <div className="truncate text-sm font-semibold text-[var(--foundation-color-text)]">{title}</div>
          {meta ? <div className="mt-2 flex flex-wrap items-center gap-1.5">{meta}</div> : null}
        </div>
        {actions}
      </div>
      {children ? <div className="mt-4 min-w-0 grow">{children}</div> : null}
    </div>
  );
}
