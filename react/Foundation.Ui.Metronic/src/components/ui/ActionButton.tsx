import {
  Columns3,
  Copy,
  Database,
  Download,
  FileDown,
  ListFilter,
  Maximize2,
  MessageSquareWarning,
  Pencil,
  Plus,
  RefreshCw,
  RotateCcw,
  Trash2,
  Upload,
  type LucideIcon
} from "lucide-react";
import type { ReactNode } from "react";
import { cn } from "../../lib/cn";
import { MetronicButton, type MetronicButtonProps } from "./Button";

export type MetronicActionKind =
  | "add"
  | "columns"
  | "copy"
  | "download"
  | "edit"
  | "empty"
  | "export"
  | "filters"
  | "import"
  | "open"
  | "query"
  | "refresh"
  | "report-issue"
  | "remove"
  | "reset"
  | "run"
  | "upload";

export type MetronicActionPriority = "primary" | "neutral" | "destructive" | "low";

export type MetronicActionButtonProps = Omit<MetronicButtonProps, "asChild" | "children" | "mode" | "variant"> & {
  action: MetronicActionKind;
  iconClassName?: string;
  label: string;
  priority?: MetronicActionPriority;
  suffix?: ReactNode;
};

const actionIcons: Record<MetronicActionKind, LucideIcon> = {
  add: Plus,
  columns: Columns3,
  copy: Copy,
  download: Download,
  edit: Pencil,
  empty: Trash2,
  export: FileDown,
  filters: ListFilter,
  import: Upload,
  open: Maximize2,
  query: Database,
  refresh: RefreshCw,
  "report-issue": MessageSquareWarning,
  remove: Trash2,
  reset: RotateCcw,
  run: RefreshCw,
  upload: Upload
};

const priorityVariants: Record<MetronicActionPriority, MetronicButtonProps["variant"]> = {
  destructive: "destructive",
  low: "ghost",
  neutral: "outline",
  primary: "primary"
};

export function MetronicActionIcon({ action, className }: { action: MetronicActionKind; className?: string }) {
  const Icon = actionIcons[action];
  return <Icon aria-hidden="true" className={cn("size-4", className)} />;
}

export function MetronicActionButton({
  action,
  className,
  iconClassName,
  label,
  priority = defaultActionPriority(action),
  suffix,
  ...props
}: MetronicActionButtonProps) {
  return (
    <MetronicButton
      {...props}
      className={className}
      data-foundation-action={action}
      data-foundation-action-priority={priority}
      variant={priorityVariants[priority]}
    >
      <MetronicActionIcon action={action} className={iconClassName} />
      <span>{label}</span>
      {suffix}
    </MetronicButton>
  );
}

export function defaultActionPriority(action: MetronicActionKind): MetronicActionPriority {
  if (action === "add") return "primary";
  if (action === "empty" || action === "remove") return "destructive";
  return "neutral";
}
