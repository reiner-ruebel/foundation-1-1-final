import { formatTaskDateTime } from "./taskTimelineFormatters";
import { useFoundationDateTime } from "../dateTime/FoundationDateTime";
import type { FoundationTaskSummary } from "./taskTypes";

const timelineItems = [
  { key: "createdAt", label: "Created" },
  { key: "startedAt", label: "Started" },
  { key: "updatedAt", label: "Updated" },
  { key: "completedAt", label: "Completed" }
] as const;

export function TaskTimeline({ task }: { task: FoundationTaskSummary }) {
  const dateTime = useFoundationDateTime();
  const visibleItems = timelineItems
    .map((item) => ({ ...item, value: formatTaskDateTime(task[item.key], dateTime) }))
    .filter((item) => item.value !== null);

  if (!visibleItems.length) {
    return null;
  }

  return (
    <dl className="grid gap-2 text-sm sm:grid-cols-2">
      {visibleItems.map((item) => (
        <div className="flex items-start justify-between gap-3 border-b border-[var(--foundation-color-neutral-border)] pb-2" key={item.key}>
          <dt className="text-[var(--foundation-color-text-subtle)]">{item.label}</dt>
          <dd className="max-w-[65%] break-words text-right font-medium text-[var(--foundation-color-text)]">{item.value}</dd>
        </div>
      ))}
    </dl>
  );
}
