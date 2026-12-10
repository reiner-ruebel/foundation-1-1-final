import type { ComponentPropsWithoutRef } from "react";
import { cn } from "../../lib/cn";

export function MetronicTable({ className, ...props }: ComponentPropsWithoutRef<"table">) {
  return (
    <div className="kt-scrollable relative w-full overflow-x-auto overflow-y-clip" data-slot="table-wrapper">
      <table className={cn("w-full caption-bottom text-sm text-foreground", className)} data-slot="table" {...props} />
    </div>
  );
}

export function MetronicTableHeader({ className, ...props }: ComponentPropsWithoutRef<"thead">) {
  return <thead className={cn("[&_tr]:border-b", className)} data-slot="table-header" {...props} />;
}

export function MetronicTableBody({ className, ...props }: ComponentPropsWithoutRef<"tbody">) {
  return <tbody className={cn("[&_tr:last-child]:border-0", className)} data-slot="table-body" {...props} />;
}

export function MetronicTableFooter({ className, ...props }: ComponentPropsWithoutRef<"tfoot">) {
  return <tfoot className={cn("border-t bg-muted/50 font-medium", className)} data-slot="table-footer" {...props} />;
}

export function MetronicTableRow({ className, ...props }: ComponentPropsWithoutRef<"tr">) {
  return (
    <tr
      className={cn("border-b transition-colors [&:has(td):hover]:bg-muted/50 data-[state=selected]:bg-muted", className)}
      data-slot="table-row"
      {...props}
    />
  );
}

export function MetronicTableHead({ className, ...props }: ComponentPropsWithoutRef<"th">) {
  return <th className={cn("h-12 px-4 text-left align-middle font-normal text-muted-foreground", className)} data-slot="table-head" {...props} />;
}

export function MetronicTableCell({ className, ...props }: ComponentPropsWithoutRef<"td">) {
  return <td className={cn("p-4 align-middle", className)} data-slot="table-cell" {...props} />;
}

export function MetronicTableCaption({ className, ...props }: ComponentPropsWithoutRef<"caption">) {
  return <caption className={cn("mt-4 text-sm text-muted-foreground", className)} data-slot="table-caption" {...props} />;
}
