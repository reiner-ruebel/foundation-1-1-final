import type { ReactNode } from "react";
import { AlertCircle, Inbox, LoaderCircle } from "lucide-react";
import { cn } from "../../lib/cn";

export type MetronicStateNoticeKind = "loading" | "empty" | "error";

export type MetronicStateNoticeProps = {
  kind: MetronicStateNoticeKind;
  title: string;
  children?: ReactNode;
  className?: string;
};

const iconByKind = {
  loading: LoaderCircle,
  empty: Inbox,
  error: AlertCircle
};

const toneByKind: Record<MetronicStateNoticeKind, string> = {
  loading: "border-blue-200 bg-blue-50 text-blue-950 dark:border-blue-900 dark:bg-blue-950/40 dark:text-blue-100",
  empty: "border-border bg-muted/60 text-foreground",
  error: "border-red-200 bg-red-50 text-red-950 dark:border-red-900 dark:bg-red-950/40 dark:text-red-100"
};

export function MetronicStateNotice({ kind, title, children, className }: MetronicStateNoticeProps) {
  const Icon = iconByKind[kind];

  return (
    <div className={cn("flex min-h-28 flex-col justify-between rounded-lg border p-4", toneByKind[kind], className)}>
      <div className="flex items-start gap-3">
        <Icon className={cn("mt-0.5 size-5 shrink-0", kind === "loading" && "animate-spin")} aria-hidden="true" />
        <div className="space-y-1">
          <p className="text-sm font-semibold">{title}</p>
          {children ? <div className="text-sm opacity-80">{children}</div> : null}
        </div>
      </div>
    </div>
  );
}
