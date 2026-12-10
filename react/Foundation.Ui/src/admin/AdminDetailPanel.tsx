import type { ReactNode } from "react";
import { Card } from "../components/Card";
import { EmptyState } from "../components/EmptyState";
import type { FoundationAdminDetailField } from "./types";

type AdminDetailPanelProps = {
  title: string;
  description: string;
  emptyTitle: string;
  emptyDescription: string;
  fields: FoundationAdminDetailField[];
  children?: ReactNode;
};

export function AdminDetailPanel({
  title,
  description,
  emptyTitle,
  emptyDescription,
  fields,
  children
}: AdminDetailPanelProps) {
  if (!fields.length && !children) {
    return (
      <Card title={title} description={description}>
        <EmptyState title={emptyTitle} description={emptyDescription} />
      </Card>
    );
  }

  return (
    <Card title={title} description={description}>
      <dl className="grid gap-3 sm:grid-cols-2">
        {fields.map((field) => (
          <div
            className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-neutral-border)] bg-[var(--foundation-color-surface-muted)] p-3"
            key={field.label}
          >
            <dt className="text-xs font-semibold uppercase text-[var(--foundation-color-text-subtle)]">{field.label}</dt>
            <dd className="mt-1 break-words text-sm text-[var(--foundation-color-text)]">{field.value}</dd>
          </div>
        ))}
      </dl>
      {children ? <div className="mt-4">{children}</div> : null}
    </Card>
  );
}
