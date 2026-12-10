import type { StatusSeverity } from "../components/StatusBadge";
import { createFoundationDateTimeFormatter, type FoundationDateTimeFormatter } from "../dateTime/FoundationDateTime";
import type { FoundationAdminStatus } from "./types";

const fallbackDateTime = createFoundationDateTimeFormatter();

export function formatAdminDateTime(
  value?: string | null,
  formatter: FoundationDateTimeFormatter = fallbackDateTime
) {
  if (!value) {
    return "-";
  }

  return formatter.formatDateTime(value);
}

export function formatAdminNullable(value?: string | number | boolean | null) {
  if (value === null || value === undefined || value === "") {
    return "-";
  }

  if (typeof value === "boolean") {
    return value ? "Yes" : "No";
  }

  return String(value);
}

export function adminStatusLabel(item: FoundationAdminStatus) {
  const lifecycleStatus = formatLifecycleStatus(item.lifecycleStatus);
  if (lifecycleStatus) {
    return lifecycleStatus;
  }

  if (item.isDeleted) {
    return "Deleted";
  }

  if (item.isActive === false) {
    return "Inactive";
  }

  return "Active";
}

export function adminStatusSeverity(item: FoundationAdminStatus): StatusSeverity {
  const lifecycleStatus = normalizeLifecycleStatus(item.lifecycleStatus);
  if (lifecycleStatus === "Deleted") {
    return "error";
  }

  if (lifecycleStatus === "Disabled" || lifecycleStatus === "Locked" || lifecycleStatus === "Invited") {
    return "warning";
  }

  if (item.isDeleted) {
    return "error";
  }

  if (item.isActive === false) {
    return "warning";
  }

  return "success";
}

export function joinLabels(values?: string[] | null, emptyValue = "-") {
  const filtered = values?.map((value) => value.trim()).filter(Boolean) ?? [];
  return filtered.length ? filtered.join(", ") : emptyValue;
}

function formatLifecycleStatus(value?: string | number | null) {
  const normalized = normalizeLifecycleStatus(value);
  return normalized ? normalized.replace(/([a-z])([A-Z])/g, "$1 $2") : null;
}

function normalizeLifecycleStatus(value?: string | number | null) {
  if (value === null || value === undefined || value === "") {
    return null;
  }

  if (typeof value === "number") {
    return lifecycleStatusLabels[value] ?? String(value);
  }

  const lowered = value.toLowerCase();
  return lifecycleStatusTextLabels[lowered] ?? value;
}

const lifecycleStatusLabels: Record<number, string> = {
  1: "Invited",
  2: "Active",
  3: "Disabled",
  4: "Locked",
  5: "Deleted",
  6: "Archived"
};

const lifecycleStatusTextLabels: Record<string, string> = {
  invited: "Invited",
  active: "Active",
  disabled: "Disabled",
  locked: "Locked",
  deleted: "Deleted",
  archived: "Archived"
};
