import type { StatusSeverity } from "../components/StatusBadge";
import { createFoundationDateTimeFormatter, type FoundationDateTimeFormatter } from "../dateTime/FoundationDateTime";

const fallbackDateTime = createFoundationDateTimeFormatter();

export function formatFileSize(value: number | null | undefined) {
  if (value === null || value === undefined || Number.isNaN(value)) {
    return "-";
  }

  if (value < 1024) {
    return `${value} B`;
  }

  const units = ["KB", "MB", "GB", "TB"];
  let size = value / 1024;
  let unitIndex = 0;

  while (size >= 1024 && unitIndex < units.length - 1) {
    size /= 1024;
    unitIndex += 1;
  }

  return `${new Intl.NumberFormat("en-GB", { maximumFractionDigits: size >= 10 ? 1 : 2 }).format(size)} ${units[unitIndex]}`;
}

export function formatFileDateTime(
  value: string | null | undefined,
  formatter: FoundationDateTimeFormatter = fallbackDateTime
) {
  if (!value) {
    return "-";
  }

  return formatter.formatDateTime(value);
}

export function formatFileNullable(value: unknown) {
  if (value === null || value === undefined || value === "") {
    return "-";
  }

  return String(value);
}

export function fileStatusLabel(value: string | number | null | undefined) {
  switch (value) {
    case 1:
    case "1":
      return "Created";
    case 2:
    case "2":
      return "Available";
    case 3:
    case "3":
      return "Failed";
    case 4:
    case "4":
      return "Deleted";
    case 5:
    case "5":
      return "Expired";
    default:
      return formatFileNullable(value);
  }
}

export function fileStatusSeverity(value: string | number | null | undefined): StatusSeverity {
  switch (value) {
    case 2:
    case "2":
    case "available":
    case "Available":
      return "success";
    case 1:
    case "1":
    case "created":
    case "Created":
      return "info";
    case 3:
    case "3":
    case "failed":
    case "Failed":
      return "error";
    case 4:
    case "4":
    case 5:
    case "5":
    case "deleted":
    case "Deleted":
    case "expired":
    case "Expired":
      return "warning";
    default:
      return "neutral";
  }
}
