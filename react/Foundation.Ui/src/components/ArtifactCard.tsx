import type { ReactNode } from "react";
import { Card } from "./Card";
import { LoadingState } from "./LoadingState";
import { StatusBadge, type StatusSeverity } from "./StatusBadge";

type ArtifactCardProps = {
  title: string;
  description?: string;
  statusLabel?: string;
  severity?: StatusSeverity;
  metadata?: Array<{ label: string; value: ReactNode }>;
  actions?: ReactNode;
  isLoading?: boolean;
  isEmpty?: boolean;
};

export function ArtifactCard({
  title,
  description,
  statusLabel = "Draft",
  severity = "neutral",
  metadata,
  actions,
  isLoading,
  isEmpty
}: ArtifactCardProps) {
  return (
    <Card
      title={title}
      description={description}
      actions={<StatusBadge label={statusLabel} severity={severity} />}
    >
      {isLoading ? <LoadingState label="Loading artifact" /> : null}
      {isEmpty ? <p className="text-sm text-[var(--foundation-color-text-subtle)]">No artifact content is available yet.</p> : null}
      {!isLoading && !isEmpty && metadata?.length ? (
        <dl className="grid gap-3 text-sm">
          {metadata.map((item) => (
            <div className="flex items-center justify-between gap-4" key={item.label}>
              <dt className="text-[var(--foundation-color-text-subtle)]">{item.label}</dt>
              <dd className="font-medium text-[var(--foundation-color-text)]">{item.value}</dd>
            </div>
          ))}
        </dl>
      ) : null}
      {actions ? <div className="mt-4">{actions}</div> : null}
    </Card>
  );
}
