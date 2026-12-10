import { formatTaskCount } from "./taskStatus";
import type { FoundationTaskSummary } from "./taskTypes";

type CountItem = {
  key: keyof Pick<
    FoundationTaskSummary,
    "totalCount" | "succeededCount" | "warningCount" | "failedCount" | "errorCount"
  >;
  label: string;
};

const countItems: CountItem[] = [
  { key: "totalCount", label: "Total" },
  { key: "succeededCount", label: "Succeeded" },
  { key: "warningCount", label: "Warnings" },
  { key: "failedCount", label: "Failed" },
  { key: "errorCount", label: "Errors" }
];

export function TaskCountsStrip({ task }: { task: FoundationTaskSummary }) {
  const visibleCounts = countItems
    .map((item) => ({ ...item, value: formatTaskCount(task[item.key]) }))
    .filter((item) => item.value !== null);

  if (!visibleCounts.length) {
    return null;
  }

  return (
    <dl className="grid gap-2 text-sm sm:grid-cols-2 xl:grid-cols-5">
      {visibleCounts.map((item) => (
        <div
          className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3"
          key={item.key}
        >
          <dt className="text-xs font-medium uppercase text-[var(--foundation-color-text-subtle)]">{item.label}</dt>
          <dd className="mt-1 font-semibold text-[var(--foundation-color-text)]">{item.value}</dd>
        </div>
      ))}
    </dl>
  );
}
