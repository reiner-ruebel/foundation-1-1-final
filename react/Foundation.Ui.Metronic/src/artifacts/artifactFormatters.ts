import { createFoundationDateTimeFormatter, type FoundationDateTimeFormatter } from "@corvendor/foundation-ui";
import type { FoundationArtifactStatus, FoundationArtifactType } from "./artifactTypes";

const fallbackDateTime = createFoundationDateTimeFormatter();

export function formatArtifactType(type: FoundationArtifactType): string {
  switch (type) {
    case "json":
      return "JSON";
    case "csv":
      return "CSV";
    case "png":
      return "PNG";
    case "markdown":
      return "Markdown";
    default:
      return "Unknown";
  }
}

export function artifactTypeTone(type: FoundationArtifactType): string {
  switch (type) {
    case "json":
      return "border-blue-200 bg-blue-50 text-blue-700 dark:border-blue-900 dark:bg-blue-950/40 dark:text-blue-300";
    case "csv":
      return "border-emerald-200 bg-emerald-50 text-emerald-700 dark:border-emerald-900 dark:bg-emerald-950/40 dark:text-emerald-300";
    case "png":
      return "border-fuchsia-200 bg-fuchsia-50 text-fuchsia-700 dark:border-fuchsia-900 dark:bg-fuchsia-950/40 dark:text-fuchsia-300";
    case "markdown":
      return "border-amber-200 bg-amber-50 text-amber-700 dark:border-amber-900 dark:bg-amber-950/40 dark:text-amber-300";
    default:
      return "border-border bg-muted text-muted-foreground";
  }
}

export function formatArtifactStatus(status: FoundationArtifactStatus): string {
  switch (status) {
    case "available":
      return "Available";
    case "pending":
      return "Pending";
    case "failed":
      return "Failed";
    case "archived":
      return "Archived";
    default:
      return String(status);
  }
}

export function artifactStatusTone(status: FoundationArtifactStatus): string {
  switch (status) {
    case "available":
      return "text-emerald-700 dark:text-emerald-300";
    case "pending":
      return "text-blue-700 dark:text-blue-300";
    case "failed":
      return "text-red-700 dark:text-red-300";
    case "archived":
      return "text-muted-foreground";
    default:
      return "text-muted-foreground";
  }
}

export function formatArtifactDate(
  value: string,
  formatter: FoundationDateTimeFormatter = fallbackDateTime
): string {
  return formatter.formatDateTime(value);
}

export function formatArtifactSize(sizeBytes?: number): string {
  if (sizeBytes === undefined || sizeBytes < 0) {
    return "Not recorded";
  }

  if (sizeBytes < 1024) {
    return `${sizeBytes} B`;
  }

  const units = ["KB", "MB", "GB"];
  let size = sizeBytes / 1024;
  let unitIndex = 0;

  while (size >= 1024 && unitIndex < units.length - 1) {
    size /= 1024;
    unitIndex += 1;
  }

  return `${size.toFixed(size >= 10 ? 1 : 2)} ${units[unitIndex]}`;
}
