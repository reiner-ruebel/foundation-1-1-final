import type { ReactNode } from "react";

type EmptyStateProps = {
  title: string;
  description?: string;
  action?: ReactNode;
};

export function EmptyState({ title, description, action }: EmptyStateProps) {
  return (
    <div className="rounded-[var(--foundation-radius-panel)] border border-dashed border-[var(--foundation-color-border-strong)] bg-[var(--foundation-color-surface-muted)] p-8 text-center">
      <h3 className="text-base font-semibold text-[var(--foundation-color-text)]">{title}</h3>
      {description ? <p className="mx-auto mt-2 max-w-md text-sm text-[var(--foundation-color-text-muted)]">{description}</p> : null}
      {action ? <div className="mt-4">{action}</div> : null}
    </div>
  );
}
