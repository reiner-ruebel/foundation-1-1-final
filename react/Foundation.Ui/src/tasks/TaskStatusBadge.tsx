import { StatusBadge } from "../components/StatusBadge";
import { getTaskSeverity, formatTaskStatusLabel } from "./taskStatus";
import type { FoundationTaskStatus } from "./taskTypes";

type TaskStatusBadgeProps = {
  status: FoundationTaskStatus;
  label?: string;
  className?: string;
};

export function TaskStatusBadge({ status, label, className }: TaskStatusBadgeProps) {
  return (
    <StatusBadge
      className={className}
      label={label ?? formatTaskStatusLabel(status)}
      severity={getTaskSeverity(status)}
    />
  );
}
