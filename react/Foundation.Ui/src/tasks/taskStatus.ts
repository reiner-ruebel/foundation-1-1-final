import type { FoundationTaskSeverity, FoundationTaskStatus, FoundationTaskSummary } from "./taskTypes";

const statusAliases: Record<string, FoundationTaskStatus> = {
  pending: "pending",
  queued: "queued",
  queue: "queued",
  running: "running",
  started: "running",
  processing: "running",
  inprogress: "running",
  in_progress: "running",
  succeeded: "succeeded",
  success: "succeeded",
  completed: "completed",
  complete: "completed",
  completedwithwarnings: "completedWithWarnings",
  completed_with_warnings: "completedWithWarnings",
  completedwithdifferences: "completedWithWarnings",
  completed_with_differences: "completedWithWarnings",
  warning: "completedWithWarnings",
  warnings: "completedWithWarnings",
  failed: "failed",
  failure: "failed",
  error: "failed",
  cancelled: "cancelled",
  canceled: "cancelled",
  cancellationrequested: "cancelled",
  cancellation_requested: "cancelled"
};

const statusLabels: Record<FoundationTaskStatus, string> = {
  pending: "Pending",
  queued: "Queued",
  running: "Running",
  succeeded: "Succeeded",
  completed: "Completed",
  completedWithWarnings: "Completed with warnings",
  failed: "Failed",
  cancelled: "Cancelled",
  unknown: "Unknown"
};

export function normalizeTaskStatus(raw: string | null | undefined): FoundationTaskStatus {
  const normalized = raw?.trim().replace(/[\s-]+/g, "").toLowerCase();
  return normalized ? statusAliases[normalized] ?? "unknown" : "unknown";
}

export function getTaskSeverity(status: FoundationTaskStatus): FoundationTaskSeverity {
  switch (status) {
    case "succeeded":
    case "completed":
      return "success";
    case "completedWithWarnings":
      return "warning";
    case "failed":
      return "error";
    case "pending":
    case "queued":
    case "running":
      return "info";
    case "cancelled":
    case "unknown":
    default:
      return "neutral";
  }
}

export function isTaskActive(status: FoundationTaskStatus): boolean {
  return status === "pending" || status === "queued" || status === "running";
}

export function isTaskTerminal(status: FoundationTaskStatus): boolean {
  return !isTaskActive(status) && status !== "unknown";
}

export function formatTaskStatusLabel(status: FoundationTaskStatus): string {
  return statusLabels[status];
}

export function formatTaskProgress(task: FoundationTaskSummary): string {
  const progress = normalizeProgress(task.progressPercent);
  const total = formatTaskCount(task.totalCount);
  const succeeded = formatTaskCount(task.succeededCount);
  const failed = formatTaskCount(task.failedCount);
  const errors = formatTaskCount(task.errorCount);

  if (progress !== null && total !== null) {
    return `${progress}% of ${total}`;
  }

  if (progress !== null) {
    return `${progress}%`;
  }

  if (total !== null && succeeded !== null) {
    return `${succeeded} of ${total}`;
  }

  if (failed !== null || errors !== null) {
    return `${failed ?? errors} issue(s)`;
  }

  return formatTaskStatusLabel(task.status);
}

export function normalizeProgress(value: number | null | undefined) {
  return value === null || value === undefined || Number.isNaN(value)
    ? null
    : Math.min(100, Math.max(0, Math.round(value)));
}

export function formatTaskCount(value: number | null | undefined) {
  return value === null || value === undefined || Number.isNaN(value)
    ? null
    : new Intl.NumberFormat("en-GB").format(value);
}
