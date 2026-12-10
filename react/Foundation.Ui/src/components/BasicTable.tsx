import type { ReactNode } from "react";
import { EmptyState } from "./EmptyState";
import { cn } from "../utilities/cn";
import { foundationScrollbarClassName } from "./ScrollArea";

export type BasicTableSortDirection = "asc" | "desc";

export type BasicTableColumn<TRow> = {
  key: string;
  header: string;
  sortable?: boolean;
  sortField?: string;
  render: (row: TRow) => ReactNode;
};

type BasicTableProps<TRow> = {
  columns: BasicTableColumn<TRow>[];
  rows: TRow[];
  getRowKey: (row: TRow, index: number) => string;
  emptyDescription?: string;
  emptyTitle?: string;
  sortField?: string | null;
  sortDirection?: BasicTableSortDirection | null;
  onSortChange?: (field: string) => void;
};

export function BasicTable<TRow>({
  columns,
  rows,
  getRowKey,
  emptyDescription = "This table will show data once a workflow supplies rows.",
  emptyTitle = "No rows yet",
  sortField,
  sortDirection,
  onSortChange
}: BasicTableProps<TRow>) {
  if (!rows.length) {
    return <EmptyState title={emptyTitle} description={emptyDescription} />;
  }

  return (
    <div className={cn("overflow-x-auto rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)]", foundationScrollbarClassName)}>
      <table className="min-w-full divide-y divide-[var(--foundation-color-border)] text-left text-sm">
        <thead className="bg-[var(--foundation-color-surface-muted)] text-xs font-semibold uppercase text-[var(--foundation-color-text-subtle)]">
          <tr>
            {columns.map((column) => {
              const columnSortField = column.sortField ?? column.key;
              const canSort = Boolean(column.sortable && onSortChange);
              const isSorted = canSort && sortField === columnSortField;

              return (
                <th
                  className="px-[var(--foundation-table-cell-padding-x)] py-[var(--foundation-table-cell-padding-y)]"
                  key={column.key}
                  aria-sort={isSorted ? (sortDirection === "desc" ? "descending" : "ascending") : "none"}
                >
                  {canSort ? (
                    <button
                      type="button"
                      className={cn(
                        "inline-flex min-h-6 items-center gap-2 rounded-[var(--foundation-radius-control)] text-left font-semibold uppercase text-[var(--foundation-color-text-subtle)] outline-none transition hover:text-[var(--foundation-color-text)] focus-visible:ring-2 focus-visible:ring-[var(--foundation-color-focus-ring)]"
                      )}
                      onClick={() => onSortChange?.(columnSortField)}
                    >
                      <span>{column.header}</span>
                      {isSorted ? (
                        <span className="rounded-sm bg-[var(--foundation-color-surface)] px-1.5 py-0.5 text-[10px] normal-case text-[var(--foundation-color-text-muted)]">
                          {sortDirection === "desc" ? "Desc" : "Asc"}
                        </span>
                      ) : null}
                    </button>
                  ) : (
                    column.header
                  )}
                </th>
              );
            })}
          </tr>
        </thead>
        <tbody className="divide-y divide-[var(--foundation-color-neutral-border)] bg-[var(--foundation-color-surface)]">
          {rows.map((row, index) => (
            <tr key={getRowKey(row, index)}>
              {columns.map((column) => (
                <td
                  className="px-[var(--foundation-table-cell-padding-x)] py-[var(--foundation-table-cell-padding-y)] text-[var(--foundation-color-text-muted)]"
                  key={column.key}
                >
                  {column.render(row)}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
