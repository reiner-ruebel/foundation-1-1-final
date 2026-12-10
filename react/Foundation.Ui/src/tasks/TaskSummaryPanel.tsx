import type { ReactNode } from "react";
import { Alert } from "../components/Alert";
import { Card } from "../components/Card";
import { ProgressBar } from "../components/ProgressBar";
import { formatTaskProgress, getTaskSeverity, normalizeProgress } from "./taskStatus";
import { TaskCountsStrip } from "./TaskCountsStrip";
import { TaskStatusBadge } from "./TaskStatusBadge";
import { TaskTimeline } from "./TaskTimeline";
import type { FoundationTaskSummary } from "./taskTypes";

type TaskSummaryPanelProps = {
  task: FoundationTaskSummary;
  actions?: ReactNode;
};

export function TaskSummaryPanel({ task, actions }: TaskSummaryPanelProps) {
  const progress = normalizeProgress(task.progressPercent);

  return (
    <Card
      title={task.title ?? "Task status"}
      description={task.description ?? task.message ?? undefined}
      actions={<TaskStatusBadge status={task.status} label={task.statusLabel} />}
    >
      <div className="grid gap-4">
        {progress !== null ? (
          <ProgressBar
            label={formatTaskProgress(task)}
            value={progress}
            severity={task.severity ?? getTaskSeverity(task.status)}
            lastUpdated={task.updatedAt ?? undefined}
          />
        ) : null}

        {task.message && task.description !== task.message ? (
          <p className="text-sm text-[var(--foundation-color-text-muted)]">{task.message}</p>
        ) : null}

        <dl className="grid gap-2 text-sm">
          <div className="flex items-start justify-between gap-3 border-b border-[var(--foundation-color-neutral-border)] pb-2">
            <dt className="text-[var(--foundation-color-text-subtle)]">Task id</dt>
            <dd className="max-w-[65%] break-words text-right font-medium text-[var(--foundation-color-text)]">{task.id}</dd>
          </div>
        </dl>

        {task.error ? <Alert severity="error" title="Task error" message={task.error} /> : null}

        <TaskCountsStrip task={task} />
        <TaskTimeline task={task} />

        {actions ? <div className="flex flex-wrap gap-[var(--foundation-toolbar-gap)]">{actions}</div> : null}
      </div>
    </Card>
  );
}
