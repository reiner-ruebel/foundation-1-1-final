import type { StatusSeverity } from "../components/StatusBadge";

export type FoundationTaskStatus =
  | "pending"
  | "queued"
  | "running"
  | "succeeded"
  | "completed"
  | "completedWithWarnings"
  | "failed"
  | "cancelled"
  | "unknown";

export type FoundationTaskSeverity = StatusSeverity;

export type FoundationTaskSummary = {
  id: string;
  title?: string;
  description?: string;
  status: FoundationTaskStatus;
  statusLabel?: string;
  severity?: FoundationTaskSeverity;
  progressPercent?: number | null;
  createdAt?: string | null;
  startedAt?: string | null;
  completedAt?: string | null;
  updatedAt?: string | null;
  totalCount?: number | null;
  succeededCount?: number | null;
  warningCount?: number | null;
  failedCount?: number | null;
  errorCount?: number | null;
  message?: string | null;
  error?: string | null;
};
