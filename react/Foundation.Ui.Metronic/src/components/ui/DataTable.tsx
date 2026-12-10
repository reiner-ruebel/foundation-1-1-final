import { useState, type CSSProperties, type MouseEvent, type ReactNode } from "react";
import {
  ArrowDown,
  ArrowLeft,
  ArrowRight,
  ArrowUp,
  ArrowUpDown,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  ChevronsLeft,
  ChevronsRight,
  EyeOff,
  MoreVertical,
  Pin,
  PinOff,
  RotateCcw
} from "lucide-react";
import { cn } from "../../lib/cn";
import { useFoundationMetronicDateTime } from "../../dateTime/MetronicDateTime";
import { MetronicActionButton } from "./ActionButton";
import { MetronicEntityActionMenu, type MetronicEntityActionMenuItem } from "./ActionMenu";
import { MetronicButton } from "./Button";
import { MetronicCheckbox } from "./Checkbox";
import {
  MetronicCard,
  MetronicCardContent,
  MetronicCardDescription,
  MetronicCardHeader,
  MetronicCardHeading,
  MetronicCardTitle
} from "./Card";
import {
  MetronicDropdownMenu,
  MetronicDropdownMenuCheckboxItem,
  MetronicDropdownMenuContent,
  MetronicDropdownMenuHeading,
  MetronicDropdownMenuItem,
  MetronicDropdownMenuSeparator,
  MetronicDropdownMenuTrigger
} from "./DropdownMenu";
import { MetronicSearchInput } from "./Input";
import { MetronicSelectField } from "./Select";
import { MetronicStateNotice } from "./StateNotice";
import { MetronicTooltip, MetronicTooltipContent, MetronicTooltipProvider, MetronicTooltipTrigger } from "./Tooltip";

export type MetronicDataTableDataType =
  | "string"
  | "integer"
  | "long"
  | "decimal"
  | "boolean"
  | "date"
  | "dateTime"
  | "guid"
  | "json"
  | "other";

export type MetronicDataTableSortDirection = "asc" | "desc";
export type MetronicDataTableColumnPin = "left" | "right";

export type MetronicDataTableSort = {
  field: string;
  direction: MetronicDataTableSortDirection;
};

export type MetronicDataTableToolbarLayout = "default" | "stacked";
export type MetronicDataTableToolbarGroupBehavior = "fluid" | "ordered" | "heading";
export type MetronicDataTableToolbarToolsPlacement = "primary" | "secondary";

export type MetronicDataTableLayoutState = {
  columnOrder?: string[];
  hiddenColumnKeys?: string[];
  pinnedColumnKeys?: Record<string, MetronicDataTableColumnPin | null | undefined>;
};

export type MetronicDataTableRow = Record<string, unknown>;

export type MetronicDataTableColumn<TRow extends MetronicDataTableRow = MetronicDataTableRow> = {
  key: string;
  title: ReactNode;
  dataType?: MetronicDataTableDataType;
  visible?: boolean;
  sortable?: boolean;
  sortField?: string;
  width?: number | string;
  align?: "start" | "center" | "end";
  isKey?: boolean;
  fixed?: boolean;
  hideable?: boolean;
  movable?: boolean;
  pinnable?: boolean;
  pin?: MetronicDataTableColumnPin | null;
  defaultPin?: MetronicDataTableColumnPin | null;
  className?: string;
  headerClassName?: string;
  cellClassName?: string | ((row: TRow, rowIndex: number) => string | undefined);
  accessor?: (row: TRow) => unknown;
  render?: (value: unknown, row: TRow, column: MetronicDataTableColumn<TRow>) => ReactNode;
  format?: string | null;
  rendererKey?: string | null;
};

export type MetronicDataTableState = {
  pageIndex: number;
  pageSize: number;
  sortField?: string | null;
  sortDirection?: MetronicDataTableSortDirection;
  sorts?: MetronicDataTableSort[];
  layout?: MetronicDataTableLayoutState;
  search?: string;
};

export type MetronicDataTablePage<TRow extends MetronicDataTableRow = MetronicDataTableRow> = {
  rows: TRow[];
  totalCount: number;
  unfilteredTotalCount?: number | null;
};

export type MetronicDataTableStateChangeReason =
  | "page"
  | "pageSize"
  | "sort"
  | "search"
  | "refresh"
  | "layout"
  | "reset";

/** Context for a row-selection gesture without any feature-specific meaning. */
export type MetronicDataTableSelectionChange = {
  isRangeSelection: boolean;
  rowKey: string;
};

export type MetronicDataTableRowAction = {
  disabled?: boolean;
  icon?: ReactNode;
  key: string;
  label: ReactNode;
  onSelect: () => void;
  variant?: "default" | "destructive";
};

export type MetronicDataTableProps<TRow extends MetronicDataTableRow = MetronicDataTableRow> = {
  columns: MetronicDataTableColumn<TRow>[];
  page: MetronicDataTablePage<TRow>;
  state: MetronicDataTableState;
  defaultState?: Partial<MetronicDataTableState>;
  onStateChange?: (state: MetronicDataTableState, reason: MetronicDataTableStateChangeReason) => void;
  getRowKey?: (row: TRow, rowIndex: number) => string;
  selectedRowKeys?: string[];
  onSelectedRowKeysChange?: (keys: string[], change: MetronicDataTableSelectionChange) => void;
  onRowActivate?: (row: TRow, rowIndex: number) => void;
  rowActions?: (row: TRow, rowIndex: number) => readonly MetronicDataTableRowAction[];
  rowActionsLabel?: string | ((row: TRow, rowIndex: number) => string);
  rowActionsTitle?: ReactNode | false;
  rowActionsShowTitleSeparator?: boolean;
  rowActionsSeparateDestructive?: boolean;
  selectionLabel?: string;
  title?: ReactNode;
  description?: ReactNode;
  /** Optional context rendered between the toolbar and table body. */
  context?: ReactNode;
  toolbar?: ReactNode;
  toolbarActions?: ReactNode;
  toolbarUtilities?: ReactNode;
  toolbarLayout?: MetronicDataTableToolbarLayout;
  toolbarGroupBehavior?: MetronicDataTableToolbarGroupBehavior;
  frame?: "card" | "bare";
  isLoading?: boolean;
  errorMessage?: ReactNode;
  emptyTitle?: string;
  emptyDescription?: ReactNode;
  searchPlaceholder?: string;
  searchLabel?: string;
  searchId?: string;
  searchName?: string;
  showSearch?: boolean;
  showPageSize?: boolean;
  showRefresh?: boolean;
  refreshLabel?: string;
  refreshButtonLabel?: string;
  refreshDescription?: string;
  showColumnSelector?: boolean;
  showResetLayout?: boolean;
  resetLayoutLabel?: string;
  resetLayoutButtonLabel?: string;
  resetLayoutDescription?: string;
  toolbarToolsPlacement?: MetronicDataTableToolbarToolsPlacement;
  onRefresh?: () => void;
  pageSizeOptions?: number[];
  className?: string;
  tableClassName?: string;
  rowClassName?: string | ((row: TRow, rowIndex: number) => string | undefined);
  "aria-label"?: string;
};

export type MetronicTableQueryFieldDataType = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 99;
export type MetronicTableQueryFilterOperator = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 | 13 | 14;
export type MetronicTableQuerySortDirection = 1 | 2;

export type MetronicTableQueryColumnDefinition = {
  field: string;
  title: string;
  dataType: MetronicTableQueryFieldDataType | MetronicDataTableDataType;
  filterable?: boolean;
  sortable?: boolean;
  visibleByDefault?: boolean;
  rendererKey?: string | null;
  format?: string | null;
  group?: string | null;
  width?: number | null;
  isKey?: boolean;
  isEditable?: boolean;
  sortField?: string | null;
  hideable?: boolean;
  movable?: boolean;
  pinnable?: boolean;
  pin?: MetronicDataTableColumnPin | null;
  defaultPin?: MetronicDataTableColumnPin | null;
  fixed?: boolean;
  valueOptions?: Array<{ value: string; label: string }> | null;
};

export type MetronicTableQueryFilterCondition = {
  field: string;
  operator: MetronicTableQueryFilterOperator;
  value?: string | null;
  valueTo?: string | null;
  values?: string[];
};

export type MetronicTableQuerySortCondition = {
  field: string;
  direction: MetronicTableQuerySortDirection;
};

export type MetronicTableQueryRequest = {
  filters: MetronicTableQueryFilterCondition[];
  sort: MetronicTableQuerySortCondition[];
  skip: number;
  take: number;
};

export type MetronicTableQueryResult<TRow extends MetronicDataTableRow = MetronicDataTableRow> = {
  tableKey: string;
  title: string;
  columns: MetronicTableQueryColumnDefinition[];
  rows: TRow[];
  totalCount: number;
  unfilteredTotalCount?: number | null;
  skip: number;
  take: number;
};

export type MetronicTableQueryRequestOptions = {
  filters?: MetronicTableQueryFilterCondition[];
  searchField?: string;
  searchOperator?: MetronicTableQueryFilterOperator;
};

const defaultPageSizeOptions = [10, 25, 50, 100];
const fallbackColumnWidth = 160;

const dataTypeMap: Record<MetronicTableQueryFieldDataType, MetronicDataTableDataType> = {
  1: "string",
  2: "integer",
  3: "long",
  4: "decimal",
  5: "boolean",
  6: "date",
  7: "dateTime",
  8: "guid",
  9: "json",
  99: "other"
};

type MetronicDataTableColumnConfig = {
  defaultPin?: MetronicDataTableColumnPin | null;
  fixed?: boolean;
  hideable?: boolean;
  isKey?: boolean;
  key: string;
  movable?: boolean;
  pin?: MetronicDataTableColumnPin | null;
  pinnable?: boolean;
  sortField?: string;
  title?: ReactNode;
  visible?: boolean;
  width?: number | string;
};

export function MetronicDataTable<TRow extends MetronicDataTableRow = MetronicDataTableRow>({
  columns,
  page,
  state,
  defaultState,
  onStateChange,
  getRowKey,
  selectedRowKeys,
  onSelectedRowKeysChange,
  onRowActivate,
  rowActions,
  rowActionsLabel = "Actions for row",
  rowActionsTitle = false,
  rowActionsShowTitleSeparator = false,
  rowActionsSeparateDestructive = false,
  selectionLabel = "Select row",
  title,
  description,
  context,
  toolbar,
  toolbarActions,
  toolbarUtilities,
  toolbarLayout = "default",
  toolbarGroupBehavior = "fluid",
  frame = "card",
  isLoading = false,
  errorMessage,
  emptyTitle = "No rows returned",
  emptyDescription = "The table query completed but did not return rows for this page.",
  searchPlaceholder = "Search...",
  searchLabel = "Search table rows",
  searchId,
  searchName,
  showSearch = true,
  showPageSize = true,
  showRefresh = false,
  refreshLabel,
  refreshButtonLabel,
  refreshDescription,
  showColumnSelector = true,
  showResetLayout = true,
  resetLayoutLabel,
  resetLayoutButtonLabel,
  resetLayoutDescription,
  toolbarToolsPlacement = "primary",
  onRefresh,
  pageSizeOptions = defaultPageSizeOptions,
  className,
  tableClassName,
  rowClassName,
  "aria-label": ariaLabel
}: MetronicDataTableProps<TRow>) {
  const resolvedColumns = columns.map(applyMetronicDataTableColumnDefaults);
  const layout = normalizeMetronicDataTableLayout(resolvedColumns, state.layout);
  const sorts = normalizeMetronicDataTableSorts(state);
  const orderedColumns = orderColumns(resolvedColumns, layout);
  const visibleColumns = orderPinnedColumns(orderedColumns.filter((column) => isColumnVisible(column, layout)), layout);
  const pinnedOffsets = createPinnedOffsets(visibleColumns, layout, rowActions ? 64 : 0);
  const pageCount = Math.max(1, Math.ceil(page.totalCount / Math.max(1, state.pageSize)));
  const currentPageIndex = Math.min(Math.max(0, state.pageIndex), pageCount - 1);
  const canPrevious = currentPageIndex > 0 && !isLoading;
  const canNext = currentPageIndex < pageCount - 1 && !isLoading;
  const startRow = page.totalCount === 0 ? 0 : currentPageIndex * state.pageSize + 1;
  const endRow = Math.min(page.totalCount, currentPageIndex * state.pageSize + page.rows.length);
  const selectionEnabled = selectedRowKeys !== undefined || onSelectedRowKeysChange !== undefined;
  const selectedRowKeySet = new Set(selectedRowKeys ?? []);
  const pageRowKeys = page.rows.map((row, rowIndex) => resolveRowKey(row, rowIndex, visibleColumns, getRowKey));
  const selectedPageRowCount = pageRowKeys.filter((rowKey) => selectedRowKeySet.has(rowKey)).length;
  const areAllPageRowsSelected = pageRowKeys.length > 0 && selectedPageRowCount === pageRowKeys.length;
  const isPageSelectionIndeterminate = selectedPageRowCount > 0 && !areAllPageRowsSelected;

  const togglePageSelection = () => {
    const next = new Set(selectedRowKeys ?? []);
    if (areAllPageRowsSelected) {
      pageRowKeys.forEach((rowKey) => next.delete(rowKey));
    } else {
      pageRowKeys.forEach((rowKey) => next.add(rowKey));
    }
    onSelectedRowKeysChange?.([...next], { isRangeSelection: false, rowKey: "__page__" });
  };

  const emitState = (nextState: MetronicDataTableState, reason: MetronicDataTableStateChangeReason) => {
    onStateChange?.(nextState, reason);
  };

  const updateLayout = (nextLayout: MetronicDataTableLayoutState, reason: MetronicDataTableStateChangeReason = "layout") => {
    emitState(
      {
        ...state,
        layout: normalizeMetronicDataTableLayout(resolvedColumns, nextLayout),
        pageIndex: 0
      },
      reason
    );
  };

  const updateSorts = (nextSorts: MetronicDataTableSort[]) => {
    emitState(withSorts({ ...state, pageIndex: 0 }, nextSorts), "sort");
  };

  const resetTableLayout = () => {
    const resetSorts = normalizeMetronicDataTableSorts(defaultState ?? {});
    emitState(
      withSorts(
        {
          ...state,
          layout: defaultState?.layout
            ? normalizeMetronicDataTableLayout(resolvedColumns, defaultState.layout)
            : createDefaultMetronicDataTableLayout(resolvedColumns),
          pageIndex: 0
        },
        resetSorts
      ),
      "reset"
    );
  };

  const content = (
    <div
      className={cn("grid gap-0", className)}
      data-kt-datatable="react"
      data-kt-datatable-page-size={state.pageSize}
      data-slot="datatable"
    >
      <DataTableToolbar
        columns={orderedColumns}
        isLoading={isLoading}
        layout={layout}
        onRefresh={onRefresh}
        onResetLayout={resetTableLayout}
        onShowAllColumns={() => updateLayout(setAllSelectorColumnVisibility(resolvedColumns, layout, true))}
        onShowDefaultColumns={() => updateLayout(normalizeMetronicDataTableLayout(resolvedColumns), "reset")}
        onStateChange={onStateChange}
        onToggleColumn={(columnKey, visible) => updateLayout(setColumnVisibility(resolvedColumns, layout, columnKey, visible))}
        searchId={searchId}
        searchLabel={searchLabel}
        searchName={searchName}
        searchPlaceholder={searchPlaceholder}
        resetLayoutLabel={resetLayoutLabel}
        resetLayoutButtonLabel={resetLayoutButtonLabel}
        resetLayoutDescription={resetLayoutDescription}
        refreshLabel={refreshLabel}
        refreshButtonLabel={refreshButtonLabel}
        refreshDescription={refreshDescription}
        showColumnSelector={showColumnSelector}
        showRefresh={showRefresh}
        showResetLayout={showResetLayout}
        showSearch={showSearch}
        state={state}
        toolbar={toolbar}
        toolbarActions={toolbarActions}
        toolbarUtilities={toolbarUtilities}
        toolbarLayout={toolbarLayout}
        toolbarGroupBehavior={toolbarGroupBehavior}
        toolbarToolsPlacement={toolbarToolsPlacement}
      />
      {context ? <div data-slot="datatable-context">{context}</div> : null}
      {errorMessage ? (
        <MetronicStateNotice kind="error" title="Table query failed" className="m-5">
          {errorMessage}
        </MetronicStateNotice>
      ) : (
        <div className="kt-card-table">
          <div className="kt-table-wrapper kt-scrollable">
            <table className={cn("kt-table", tableClassName)} data-kt-datatable-table="true" aria-label={ariaLabel}>
              <thead>
                <tr>
                  {selectionEnabled ? (
                    <th aria-label="Selection" className="w-11" scope="col" data-slot="datatable-selection-header">
                      <MetronicCheckbox
                        aria-label={areAllPageRowsSelected ? "Clear selection on this page" : "Select all items on this page"}
                        checked={isPageSelectionIndeterminate ? "indeterminate" : areAllPageRowsSelected}
                        disabled={isLoading || pageRowKeys.length === 0}
                        size="sm"
                        onClick={(event) => {
                          event.stopPropagation();
                          togglePageSelection();
                        }}
                      />
                    </th>
                  ) : null}
                  {visibleColumns.map((column) => (
                    <TableHeaderCell
                      column={column}
                      isLoading={isLoading}
                      key={column.key}
                      layout={layout}
                      onHideColumn={(columnKey) => updateLayout(setColumnVisibility(resolvedColumns, layout, columnKey, false))}
                      onMoveColumn={(columnKey, direction) => updateLayout(moveColumn(visibleColumns, layout, columnKey, direction))}
                      onPinColumn={(columnKey, pin) => updateLayout(pinColumn(layout, columnKey, pin))}
                      onResetLayout={resetTableLayout}
                      onSortsChange={updateSorts}
                      onStateChange={onStateChange}
                      pinnedOffsets={pinnedOffsets}
                      sorts={sorts}
                      visibleColumns={visibleColumns}
                    />
                  ))}
                  {rowActions ? (
                    <th
                      className="sticky right-0 z-30 w-16 min-w-16 max-w-16 overflow-hidden border-s border-border bg-muted px-1 text-center"
                      data-slot="datatable-row-actions-header"
                      scope="col"
                    >
                      <div className="kt-table-col w-full justify-center">
                        <span className="kt-table-col-label">Actions</span>
                      </div>
                    </th>
                  ) : null}
                </tr>
              </thead>
              <tbody>
                {isLoading ? (
                  <tr>
                    <td colSpan={Math.max(1, visibleColumns.length + (selectionEnabled ? 1 : 0) + (rowActions ? 1 : 0))}>
                      <MetronicStateNotice kind="loading" title="Loading rows" className="m-4 min-h-24">
                        Table rows are being loaded.
                      </MetronicStateNotice>
                    </td>
                  </tr>
                ) : page.rows.length === 0 ? (
                  <tr>
                    <td colSpan={Math.max(1, visibleColumns.length + (selectionEnabled ? 1 : 0) + (rowActions ? 1 : 0))}>
                      <MetronicStateNotice kind="empty" title={emptyTitle} className="m-4 min-h-24">
                        {emptyDescription}
                      </MetronicStateNotice>
                    </td>
                  </tr>
                ) : (
                  page.rows.map((row, rowIndex) => {
                    const rowKey = resolveRowKey(row, rowIndex, visibleColumns, getRowKey);
                    const selected = selectedRowKeySet.has(rowKey);
                    const resolvedRowActions = rowActions?.(row, rowIndex) ?? [];

                    return (
                    <tr
                      aria-selected={selectionEnabled ? selected : undefined}
                      className={cn(resolveRowClassName(rowClassName, row, rowIndex), selected && "bg-primary/10", onRowActivate && "cursor-pointer")}
                      data-selected={selected || undefined}
                      key={rowKey}
                      tabIndex={onRowActivate ? 0 : undefined}
                      onClick={(event) => {
                        if (!onRowActivate || isMetronicDataTableInteractiveTarget(event.target)) {
                          return;
                        }

                        onRowActivate(row, rowIndex);
                      }}
                      onKeyDown={(event) => {
                        if (onRowActivate && event.key === "Enter" && !isMetronicDataTableInteractiveTarget(event.target)) {
                          event.preventDefault();
                          onRowActivate(row, rowIndex);
                        }
                      }}
                    >
                      {selectionEnabled ? (
                        <td className="align-top" data-slot="datatable-selection-cell">
                          <MetronicCheckbox
                            aria-label={`${selectionLabel} ${rowKey}`}
                            checked={selected}
                            size="sm"
                            onClick={(event) => {
                              event.stopPropagation();
                              const next = new Set(selectedRowKeys ?? []);
                              if (next.has(rowKey)) {
                                next.delete(rowKey);
                              } else {
                                next.add(rowKey);
                              }
                              onSelectedRowKeysChange?.([...next], { isRangeSelection: event.shiftKey, rowKey });
                            }}
                          />
                        </td>
                      ) : null}
                      {visibleColumns.map((column) => {
                        const pin = getColumnPin(column, layout);

                        return (
                          <td
                            className={cn(
                              "align-top",
                              alignClassName(column.align),
                              pinnedCellClassName(pin, false),
                              column.className,
                              typeof column.cellClassName === "function"
                                ? column.cellClassName(row, rowIndex)
                                : column.cellClassName
                            )}
                            key={column.key}
                            style={{
                              ...widthStyle(column.width),
                              ...pinnedStyle(column, layout, pinnedOffsets)
                            }}
                          >
                            {renderCellValue(row, column)}
                          </td>
                        );
                      })}
                      {rowActions ? (
                        <td
                          className="sticky right-0 z-20 w-16 min-w-16 max-w-16 border-s border-border bg-background align-top text-center"
                          data-slot="datatable-row-actions"
                        >
                          {resolvedRowActions.length > 0 ? (
                            <DataTableRowActions
                              actions={resolvedRowActions}
                              label={typeof rowActionsLabel === "function"
                                ? rowActionsLabel(row, rowIndex)
                                : `${rowActionsLabel} ${rowKey}`}
                              separateDestructive={rowActionsSeparateDestructive}
                              showTitleSeparator={rowActionsShowTitleSeparator}
                              title={rowActionsTitle}
                            />
                          ) : null}
                        </td>
                      ) : null}
                    </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}
      <DataTableFooter
        canNext={canNext}
        canPrevious={canPrevious}
        endRow={endRow}
        isLoading={isLoading}
        onStateChange={onStateChange}
        pageCount={pageCount}
        pageSizeOptions={pageSizeOptions}
        showPageSize={showPageSize}
        startRow={startRow}
        state={state}
        totalCount={page.totalCount}
        unfilteredTotalCount={page.unfilteredTotalCount}
      />
    </div>
  );

  if (frame === "bare") {
    return content;
  }

  return (
    <MetronicCard clip>
      {title || description ? (
        <MetronicCardHeader>
          <MetronicCardHeading>
            {title ? <MetronicCardTitle>{title}</MetronicCardTitle> : null}
            {description ? <MetronicCardDescription>{description}</MetronicCardDescription> : null}
          </MetronicCardHeading>
        </MetronicCardHeader>
      ) : null}
      <MetronicCardContent className="p-0">{content}</MetronicCardContent>
    </MetronicCard>
  );
}

function DataTableRowActions({
  actions,
  label,
  separateDestructive,
  showTitleSeparator,
  title
}: {
  actions: readonly MetronicDataTableRowAction[];
  label: string;
  separateDestructive: boolean;
  showTitleSeparator: boolean;
  title: ReactNode | false;
}) {
  const items: MetronicEntityActionMenuItem[] = [];
  actions.forEach((action, index) => {
    if (separateDestructive && action.variant === "destructive"
      && index > 0 && actions[index - 1]?.variant !== "destructive") {
      items.push({ id: `destructive-${action.key}`, type: "separator" });
    }
    items.push({
      destructive: action.variant === "destructive",
      disabled: action.disabled,
      icon: action.icon,
      id: action.key,
      label: action.label,
      onSelect: action.onSelect
    });
  });
  return (
    <MetronicEntityActionMenu
      contentClassName="min-w-44"
      items={items}
      title={title || undefined}
      titleSeparator={Boolean(title) && showTitleSeparator}
      trigger={(
        <MetronicButton
          aria-label={label}
          disabled={actions.length === 0}
          mode="icon"
          size="sm"
          type="button"
          variant="ghost"
        >
          <MoreVertical aria-hidden="true" />
        </MetronicButton>
      )}
      triggerLabel={label}
    />
  );
}

function DataTableToolbar<TRow extends MetronicDataTableRow>({
  columns,
  isLoading,
  layout,
  onRefresh,
  onResetLayout,
  onShowAllColumns,
  onShowDefaultColumns,
  onStateChange,
  onToggleColumn,
  refreshLabel,
  refreshButtonLabel,
  refreshDescription,
  resetLayoutLabel,
  resetLayoutButtonLabel,
  resetLayoutDescription,
  searchId,
  searchLabel,
  searchName,
  searchPlaceholder,
  showColumnSelector,
  showRefresh,
  showResetLayout,
  showSearch,
  state,
  toolbar,
  toolbarActions,
  toolbarUtilities,
  toolbarLayout,
  toolbarGroupBehavior,
  toolbarToolsPlacement
}: {
  columns: MetronicDataTableColumn<TRow>[];
  isLoading: boolean;
  layout: MetronicDataTableLayoutState;
  onRefresh?: () => void;
  onResetLayout: () => void;
  onShowAllColumns: () => void;
  onShowDefaultColumns: () => void;
  onStateChange?: (state: MetronicDataTableState, reason: MetronicDataTableStateChangeReason) => void;
  onToggleColumn: (columnKey: string, visible: boolean) => void;
  refreshLabel?: string;
  refreshButtonLabel?: string;
  refreshDescription?: string;
  resetLayoutLabel?: string;
  resetLayoutButtonLabel?: string;
  resetLayoutDescription?: string;
  searchId?: string;
  searchLabel: string;
  searchName?: string;
  searchPlaceholder: string;
  showColumnSelector: boolean;
  showRefresh: boolean;
  showResetLayout: boolean;
  showSearch: boolean;
  state: MetronicDataTableState;
  toolbar?: ReactNode;
  toolbarActions?: ReactNode;
  toolbarUtilities?: ReactNode;
  toolbarLayout: MetronicDataTableToolbarLayout;
  toolbarGroupBehavior: MetronicDataTableToolbarGroupBehavior;
  toolbarToolsPlacement: MetronicDataTableToolbarToolsPlacement;
}) {
  const selectorColumns = columns.filter((column) => canAppearInColumnSelector(column));
  const [columnSearch, setColumnSearch] = useState("");
  const [columnSelectorOpen, setColumnSelectorOpen] = useState(false);
  const normalizedColumnSearch = columnSearch.trim().toLocaleLowerCase();
  const filteredSelectorColumns = selectorColumns.filter((column) =>
    !normalizedColumnSearch || getColumnLabel(column).toLocaleLowerCase().includes(normalizedColumnSearch)
  );
  const hasToolbar = showSearch || showColumnSelector || showResetLayout || showRefresh || toolbar || toolbarActions || toolbarUtilities;
  const refreshUnavailableReason = isLoading ? "Refresh unavailable while the table is loading" : null;
  const resetUnavailableReason = isLoading
    ? "Reset table layout unavailable while the table is loading"
    : !onStateChange ? "Reset table layout unavailable because this table does not manage its layout" : null;

  if (!hasToolbar) {
    return null;
  }

  const searchControl = showSearch ? (
    <MetronicSearchInput
      className="max-w-72"
      data-kt-datatable-search="react"
      disabled={!onStateChange}
      id={searchId}
      label={searchLabel}
      name={searchName}
      onChange={(event) =>
        onStateChange?.(
          {
            ...state,
            pageIndex: 0,
            search: event.currentTarget.value
          },
          "search"
        )
      }
      placeholder={searchPlaceholder}
      value={state.search ?? ""}
      variant="sm"
    />
  ) : null;

  const refreshControl = showRefresh ? (
    <MetronicTooltipProvider>
      <MetronicTooltip>
        <MetronicTooltipTrigger asChild>
          <span aria-label={refreshUnavailableReason ?? undefined} className="inline-flex" tabIndex={refreshUnavailableReason ? 0 : undefined}>
            <MetronicActionButton
              action="refresh"
              aria-label={refreshDescription ?? refreshLabel ?? "Refresh table"}
              disabled={isLoading}
              iconClassName={cn(isLoading && "animate-spin")}
              label={refreshButtonLabel ?? refreshLabel ?? "Refresh"}
              onClick={() => {
                onRefresh?.();
                onStateChange?.(state, "refresh");
              }}
              size="sm"
              type="button"
            />
          </span>
        </MetronicTooltipTrigger>
        <MetronicTooltipContent>{refreshUnavailableReason ?? refreshDescription ?? refreshLabel ?? "Refresh table"}</MetronicTooltipContent>
      </MetronicTooltip>
    </MetronicTooltipProvider>
  ) : null;

  const resetLayoutControl = showResetLayout ? (
    <MetronicTooltipProvider>
      <MetronicTooltip>
        <MetronicTooltipTrigger asChild>
          <span aria-label={resetUnavailableReason ?? undefined} className="inline-flex" tabIndex={resetUnavailableReason ? 0 : undefined}>
            <MetronicActionButton
              action="reset"
              aria-label={resetLayoutDescription ?? resetLayoutLabel ?? "Reset table layout"}
              disabled={!onStateChange || isLoading}
              label={resetLayoutButtonLabel ?? resetLayoutLabel ?? "Reset layout"}
              onClick={onResetLayout}
              size="sm"
              type="button"
            />
          </span>
        </MetronicTooltipTrigger>
        <MetronicTooltipContent>{resetUnavailableReason ?? resetLayoutDescription ?? resetLayoutLabel ?? "Reset table layout"}</MetronicTooltipContent>
      </MetronicTooltip>
    </MetronicTooltipProvider>
  ) : null;

  const columnSelectorControl =
    showColumnSelector && selectorColumns.length ? (
      <MetronicDropdownMenu open={columnSelectorOpen} onOpenChange={(open) => {
        setColumnSelectorOpen(open);
        if (!open) setColumnSearch("");
      }}>
        <MetronicDropdownMenuTrigger asChild>
          <MetronicActionButton action="columns" disabled={!onStateChange || isLoading} label="Columns" size="sm" type="button" />
        </MetronicDropdownMenuTrigger>
        <MetronicDropdownMenuContent
          align="end"
          className="flex w-72 flex-col overflow-hidden"
          style={{ maxHeight: "min(32rem, var(--radix-dropdown-menu-content-available-height))" }}
        >
          <MetronicDropdownMenuHeading>Toggle columns</MetronicDropdownMenuHeading>
          {selectorColumns.length > 10 ? (
            <div className="px-2 pb-2">
              <MetronicSearchInput
                autoFocus
                label="Search columns"
                onChange={(event) => setColumnSearch(event.currentTarget.value)}
                onKeyDown={(event) => {
                  if (!["ArrowDown", "ArrowUp", "Escape", "Tab"].includes(event.key)) event.stopPropagation();
                }}
                placeholder="Search columns"
                value={columnSearch}
                variant="sm"
              />
            </div>
          ) : null}
          <div className="foundation-scroll-area foundation-scroll-boundary min-h-0 overflow-y-auto" role="group" aria-label="Available columns">
            {filteredSelectorColumns.length === 0 ? (
              <p className="px-3 py-4 text-sm text-muted-foreground">No columns match your search.</p>
            ) : filteredSelectorColumns.map((column) => {
              const visible = isColumnVisible(column, layout);
              const canToggle = canHideColumn(column) || !visible;

              return (
                <MetronicDropdownMenuCheckboxItem
                  checked={visible}
                  disabled={!canToggle}
                  key={column.key}
                  onCheckedChange={(checked) => onToggleColumn(column.key, checked === true)}
                  onSelect={(event) => event.preventDefault()}
                >
                  <span className="truncate">{column.title}</span>
                </MetronicDropdownMenuCheckboxItem>
              );
            })}
          </div>
          <MetronicDropdownMenuSeparator />
          <MetronicDropdownMenuItem onSelect={(event) => {
            event.preventDefault();
            onShowDefaultColumns();
          }}>Show defaults</MetronicDropdownMenuItem>
          <MetronicDropdownMenuItem onSelect={(event) => {
            event.preventDefault();
            onShowAllColumns();
          }}>Show all</MetronicDropdownMenuItem>
        </MetronicDropdownMenuContent>
      </MetronicDropdownMenu>
    ) : null;
  const secondaryTools =
    toolbarToolsPlacement === "secondary" ? (
      <>
        {columnSelectorControl}
        {resetLayoutControl}
        {refreshControl}
        {toolbarUtilities}
      </>
    ) : (
      columnSelectorControl
    );

  if (toolbarLayout === "stacked") {
    return (
      <div className="grid gap-3 border-b border-border px-5 py-4" data-slot="datatable-toolbar">
        <div className="grid min-h-8 gap-3 sm:grid-cols-[minmax(0,18rem)_1fr] sm:items-center">
          <div className="flex min-w-0 flex-wrap items-center gap-3">{searchControl}</div>
          <div className="flex min-w-0 flex-wrap items-center justify-start gap-2 sm:justify-end">
            {toolbarActions}
            {toolbarToolsPlacement === "primary" ? (
              <>
                {refreshControl}
                {resetLayoutControl}
                {toolbarUtilities}
              </>
            ) : null}
          </div>
        </div>
        <div className="grid min-h-8 gap-3 sm:grid-cols-[1fr_auto] sm:items-center">
          <div className="flex min-w-0 flex-wrap items-center gap-2">{toolbar}</div>
          <div className="flex min-w-0 flex-wrap items-center justify-start gap-2 sm:justify-end">{secondaryTools}</div>
        </div>
      </div>
    );
  }

  return (
    <div className="flex min-h-16 flex-wrap items-center justify-between gap-3 border-b border-border px-5 py-4" data-slot="datatable-toolbar">
      <div className={cn(
        "flex min-w-0 flex-wrap items-center gap-3",
        toolbarGroupBehavior === "ordered"
          ? "w-full max-w-full basis-full sm:w-auto sm:basis-auto sm:shrink-0"
          : toolbarGroupBehavior === "heading" ? "w-full basis-full sm:w-auto sm:basis-0 sm:flex-1" : "flex-1"
      )}>
        {searchControl}
        {toolbar}
      </div>
      <div className={cn(
        "flex min-w-0 flex-wrap items-center justify-end gap-2",
        toolbarGroupBehavior === "ordered" || toolbarGroupBehavior === "heading"
          ? "w-full max-w-full basis-full sm:w-auto sm:basis-auto sm:shrink-0"
          : "shrink-0"
      )}>
        {toolbarActions}
        {toolbarToolsPlacement === "secondary" ? (
          <>
            {columnSelectorControl}
            {resetLayoutControl}
            {refreshControl}
            {toolbarUtilities}
          </>
        ) : (
          <>
            {refreshControl}
            {resetLayoutControl}
            {columnSelectorControl}
            {toolbarUtilities}
          </>
        )}
      </div>
    </div>
  );
}

function TableHeaderCell<TRow extends MetronicDataTableRow>({
  column,
  isLoading,
  layout,
  onHideColumn,
  onMoveColumn,
  onPinColumn,
  onResetLayout,
  onSortsChange,
  onStateChange,
  pinnedOffsets,
  sorts,
  visibleColumns
}: {
  column: MetronicDataTableColumn<TRow>;
  isLoading: boolean;
  layout: MetronicDataTableLayoutState;
  onHideColumn: (columnKey: string) => void;
  onMoveColumn: (columnKey: string, direction: "left" | "right") => void;
  onPinColumn: (columnKey: string, pin: MetronicDataTableColumnPin | null) => void;
  onResetLayout: () => void;
  onSortsChange: (sorts: MetronicDataTableSort[]) => void;
  onStateChange?: (state: MetronicDataTableState, reason: MetronicDataTableStateChangeReason) => void;
  pinnedOffsets: PinnedOffsets;
  sorts: MetronicDataTableSort[];
  visibleColumns: MetronicDataTableColumn<TRow>[];
}) {
  const actionColumn = isConventionalMetronicActionColumn(column);
  const sortable = column.sortable !== false;
  const columnSortField = getColumnSortField(column);
  const sortIndex = sorts.findIndex((sort) => sort.field === columnSortField);
  const sortPriority = sortIndex >= 0 ? sortIndex + 1 : null;
  const sortDirection = sortIndex >= 0 ? sorts[sortIndex]?.direction : undefined;
  const ariaSort = sortIndex === 0 ? (sortDirection === "desc" ? "descending" : "ascending") : sortIndex > 0 ? "other" : "none";
  const pin = getColumnPin(column, layout);
  const canMoveLeft = canMoveColumn(column) && canMoveColumnInDirection(visibleColumns, layout, column.key, "left");
  const canMoveRight = canMoveColumn(column) && canMoveColumnInDirection(visibleColumns, layout, column.key, "right");
  const canUsePinning = canPinColumn(column);

  const handleSortClick = (event: MouseEvent<HTMLButtonElement>) => {
    if (!onStateChange || isLoading || !sortable) {
      return;
    }

    onSortsChange(event.shiftKey ? toggleSortInList(sorts, columnSortField) : togglePrimarySort(sorts, columnSortField));
  };

  const setColumnSort = (direction: MetronicDataTableSortDirection) => {
    onSortsChange(setSortInList(sorts, columnSortField, direction));
  };

  const removeFromSort = () => {
    onSortsChange(sorts.filter((sort) => sort.field !== columnSortField));
  };

  return (
    <th
      aria-sort={sortable ? ariaSort : undefined}
      className={cn(
        "align-middle",
        actionColumn && "min-w-16 max-w-16 overflow-hidden px-1",
        alignClassName(column.align),
        pinnedCellClassName(pin, true),
        column.headerClassName
      )}
      data-kt-datatable-column={column.key}
      data-kt-datatable-column-sort={sortable ? undefined : "false"}
      data-kt-datatable-column-pin={pin ?? undefined}
      scope="col"
      style={{
        ...widthStyle(column.width),
        ...pinnedStyle(column, layout, pinnedOffsets)
      }}
    >
      <div className={cn("kt-table-col w-full", actionColumn ? "justify-center" : "justify-between")}>
        {sortable ? (
          <button
            className="inline-flex min-w-0 flex-1 items-center gap-2 rounded-sm text-left hover:text-primary disabled:cursor-not-allowed disabled:opacity-70"
            disabled={!onStateChange || isLoading}
            onClick={handleSortClick}
            type="button"
          >
            <span className="kt-table-col-label">{column.title}</span>
            <span className="kt-table-col-sort">
              {sortPriority && sorts.length > 1 ? (
                <span className="me-1 inline-flex size-4 items-center justify-center rounded bg-primary/10 text-[10px] font-semibold text-primary">
                  {sortPriority}
                </span>
              ) : null}
              {sortIcon(sortDirection)}
            </span>
          </button>
        ) : (
          <span className={cn("kt-table-col-label", actionColumn && "block min-w-0 truncate")}>{column.title}</span>
        )}
        {actionColumn ? null : <MetronicDropdownMenu>
          <MetronicDropdownMenuTrigger asChild>
            <button
              aria-label={`Column options for ${getColumnLabel(column)}`}
              className="inline-flex size-7 shrink-0 items-center justify-center rounded-md text-muted-foreground transition hover:bg-accent hover:text-foreground disabled:pointer-events-none disabled:opacity-50"
              disabled={!onStateChange || isLoading}
              type="button"
            >
              <ChevronDown aria-hidden="true" className="size-3.5" />
            </button>
          </MetronicDropdownMenuTrigger>
          <MetronicDropdownMenuContent align="start" className="w-44">
            {sortable ? (
              <>
                <MetronicDropdownMenuItem onSelect={() => setColumnSort("asc")}>
                  <ArrowUp aria-hidden="true" />
                  Sort ascending
                </MetronicDropdownMenuItem>
                <MetronicDropdownMenuItem onSelect={() => setColumnSort("desc")}>
                  <ArrowDown aria-hidden="true" />
                  Sort descending
                </MetronicDropdownMenuItem>
                <MetronicDropdownMenuItem disabled={sortIndex < 0} onSelect={removeFromSort}>
                  <RotateCcw aria-hidden="true" />
                  Remove from sort
                </MetronicDropdownMenuItem>
                <MetronicDropdownMenuSeparator />
              </>
            ) : null}
            <MetronicDropdownMenuItem disabled={!canUsePinning || pin === "left"} onSelect={() => onPinColumn(column.key, "left")}>
              <Pin aria-hidden="true" />
              Pin to left
            </MetronicDropdownMenuItem>
            <MetronicDropdownMenuItem disabled={!canUsePinning || pin === "right"} onSelect={() => onPinColumn(column.key, "right")}>
              <Pin aria-hidden="true" />
              Pin to right
            </MetronicDropdownMenuItem>
            <MetronicDropdownMenuItem disabled={!canUsePinning || !pin} onSelect={() => onPinColumn(column.key, null)}>
              <PinOff aria-hidden="true" />
              Unpin
            </MetronicDropdownMenuItem>
            <MetronicDropdownMenuSeparator />
            <MetronicDropdownMenuItem disabled={!canMoveLeft} onSelect={() => onMoveColumn(column.key, "left")}>
              <ArrowLeft aria-hidden="true" />
              Move to Left
            </MetronicDropdownMenuItem>
            <MetronicDropdownMenuItem disabled={!canMoveRight} onSelect={() => onMoveColumn(column.key, "right")}>
              <ArrowRight aria-hidden="true" />
              Move to Right
            </MetronicDropdownMenuItem>
            <MetronicDropdownMenuSeparator />
            <MetronicDropdownMenuItem disabled={!canHideColumn(column)} onSelect={() => onHideColumn(column.key)}>
              <EyeOff aria-hidden="true" />
              Hide column
            </MetronicDropdownMenuItem>
            <MetronicDropdownMenuItem onSelect={onResetLayout}>
              <RotateCcw aria-hidden="true" />
              Reset layout
            </MetronicDropdownMenuItem>
          </MetronicDropdownMenuContent>
        </MetronicDropdownMenu>}
      </div>
    </th>
  );
}

function DataTableFooter({
  canNext,
  canPrevious,
  endRow,
  isLoading,
  onStateChange,
  pageCount,
  pageSizeOptions,
  showPageSize,
  startRow,
  state,
  totalCount,
  unfilteredTotalCount
}: {
  canNext: boolean;
  canPrevious: boolean;
  endRow: number;
  isLoading: boolean;
  onStateChange?: (state: MetronicDataTableState, reason: MetronicDataTableStateChangeReason) => void;
  pageCount: number;
  pageSizeOptions: number[];
  showPageSize: boolean;
  startRow: number;
  state: MetronicDataTableState;
  totalCount: number;
  unfilteredTotalCount?: number | null;
}) {
  const disabled = !onStateChange || isLoading;
  const numberLocale = useFoundationMetronicDateTime().policy.locale;
  const formatCount = (value: number) => value.toLocaleString(numberLocale);
  const reducedFromTotal = typeof unfilteredTotalCount === "number" &&
    Number.isSafeInteger(unfilteredTotalCount) && unfilteredTotalCount > totalCount
      ? unfilteredTotalCount
      : null;
  const currentPageIndex = Math.min(Math.max(0, state.pageIndex), pageCount - 1);
  const goToPage = (pageIndex: number) => {
    onStateChange?.(
      {
        ...state,
        pageIndex: Math.min(Math.max(0, pageIndex), pageCount - 1)
      },
      "page"
    );
  };

  return (
    <div className="flex min-h-14 flex-wrap items-center justify-between gap-3 border-t border-border px-5 py-3" data-slot="datatable-footer">
      <div className="flex flex-wrap items-center gap-3 text-sm text-muted-foreground" data-kt-datatable-info="true">
        {showPageSize ? (
          <label className="flex items-center gap-2">
            <span>Rows per page</span>
            <MetronicSelectField
              aria-label="Rows per page"
              className="w-20"
              items={pageSizeOptions.map((size) => ({ label: String(size), value: String(size) }))}
              onValueChange={(value) =>
                onStateChange?.(
                  {
                    ...state,
                    pageIndex: 0,
                    pageSize: Number(value)
                  },
                  "pageSize"
                )
              }
              size="sm"
              value={String(state.pageSize)}
            />
          </label>
        ) : null}
        <span>{totalCount === 0
          ? `No records found${reducedFromTotal !== null ? ` (total ${formatCount(reducedFromTotal)})` : ""}`
          : `${formatCount(startRow)}–${formatCount(endRow)} of ${formatCount(totalCount)}${reducedFromTotal !== null ? ` (total ${formatCount(reducedFromTotal)})` : ""}`}</span>
      </div>
      <div className="flex items-center gap-1" data-kt-datatable-pagination="true">
        <MetronicButton
          aria-label="First page"
          disabled={disabled || !canPrevious}
          mode="icon"
          onClick={() => goToPage(0)}
          size="sm"
          type="button"
          variant="ghost"
        >
          <ChevronsLeft aria-hidden="true" />
        </MetronicButton>
        <MetronicButton
          aria-label="Previous page"
          disabled={disabled || !canPrevious}
          mode="icon"
          onClick={() => goToPage(state.pageIndex - 1)}
          size="sm"
          type="button"
          variant="ghost"
        >
          <ChevronLeft aria-hidden="true" />
        </MetronicButton>
        {createPaginationItems(currentPageIndex, pageCount).map((item, index) =>
          item === "ellipsis" ? (
            <span className="px-2 text-sm text-muted-foreground" key={`${item}-${index}`}>
              ...
            </span>
          ) : (
            <MetronicButton
              aria-current={item === currentPageIndex ? "page" : undefined}
              aria-label={`Page ${item + 1}`}
              disabled={disabled || item === currentPageIndex}
              key={item}
              onClick={() => goToPage(item)}
              size="sm"
              type="button"
              variant={item === currentPageIndex ? "secondary" : "ghost"}
            >
              {item + 1}
            </MetronicButton>
          )
        )}
        <MetronicButton
          aria-label="Next page"
          disabled={disabled || !canNext}
          mode="icon"
          onClick={() => goToPage(state.pageIndex + 1)}
          size="sm"
          type="button"
          variant="ghost"
        >
          <ChevronRight aria-hidden="true" />
        </MetronicButton>
        <MetronicButton
          aria-label="Last page"
          disabled={disabled || !canNext}
          mode="icon"
          onClick={() => goToPage(pageCount - 1)}
          size="sm"
          type="button"
          variant="ghost"
        >
          <ChevronsRight aria-hidden="true" />
        </MetronicButton>
      </div>
    </div>
  );
}

export function MetronicDataTableDateDetailCell({
  dataType = "dateTime",
  value
}: {
  dataType?: "date" | "dateTime";
  value: unknown;
}) {
  const dateTime = useFoundationMetronicDateTime();

  if (value === null || value === undefined || value === "") {
    return <span className="block text-muted-foreground">-</span>;
  }

  const date = value instanceof Date ? value : new Date(String(value));
  if (Number.isNaN(date.getTime())) {
    return <span className="block break-words text-muted-foreground">{String(value)}</span>;
  }

  const compactValue = dataType === "date" ? dateTime.formatDate(date) : dateTime.formatDateTime(date);
  const timeZone = dateTime.policy.timeZone?.trim();

  if (!timeZone) {
    return <span className="block text-muted-foreground">{compactValue}</span>;
  }

  const fullValue = `${compactValue} (${timeZone})`;

  return (
    <MetronicTooltipProvider>
      <MetronicTooltip>
        <MetronicTooltipTrigger asChild>
          <span
            aria-label={fullValue}
            className="inline-flex cursor-help rounded-sm text-muted-foreground underline decoration-dotted underline-offset-4 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
            tabIndex={0}
          >
            {compactValue}
          </span>
        </MetronicTooltipTrigger>
        <MetronicTooltipContent variant="light">{fullValue}</MetronicTooltipContent>
      </MetronicTooltip>
    </MetronicTooltipProvider>
  );
}

function renderCellValue<TRow extends MetronicDataTableRow>(
  row: TRow,
  column: MetronicDataTableColumn<TRow>
) {
  const value = column.accessor ? column.accessor(row) : row[column.key];

  if (column.render) {
    return column.render(value, row, column);
  }

  if (column.dataType === "date" || column.dataType === "dateTime" || column.rendererKey === "date-detail") {
    return <MetronicDataTableDateDetailCell dataType={column.dataType === "date" ? "date" : "dateTime"} value={value} />;
  }

  return <span className="block break-words text-muted-foreground">{formatCellValue(value, column.dataType, column.format)}</span>;
}

function formatCellValue(value: unknown, dataType: MetronicDataTableDataType = "string", format?: string | null) {
  if (value === null || value === undefined || value === "") {
    return "-";
  }

  if (dataType === "boolean") {
    return value === true || String(value).toLowerCase() === "true" ? "Yes" : "No";
  }

  if (dataType === "integer" || dataType === "long") {
    const number = Number(value);
    return Number.isFinite(number) ? number.toLocaleString(undefined, { maximumFractionDigits: 0 }) : String(value);
  }

  if (dataType === "decimal") {
    const exact = formatExactDecimalText(value, format);
    if (exact !== null) {
      return exact;
    }
    const number = Number(value);
    return Number.isFinite(number)
      ? number.toLocaleString(undefined, {
          maximumFractionDigits: format === "integer" ? 0 : format === "0.########" ? 8 : 2
        })
      : String(value);
  }

  if (dataType === "json") {
    if (typeof value === "string") {
      return value;
    }

    try {
      return JSON.stringify(value);
    } catch {
      return String(value);
    }
  }

  return String(value);
}

function formatExactDecimalText(value: unknown, format?: string | null) {
  if (typeof value !== "string" || !format) {
    return null;
  }

  const formatMatch = /^0\.(0*)(#+)$/.exec(format);
  const valueMatch = /^([+-]?)(\d+)(?:\.(\d+))?$/.exec(value.trim());
  if (!formatMatch || !valueMatch) {
    return null;
  }

  const minimumFractionDigits = formatMatch[1]?.length ?? 0;
  const maximumFractionDigits = minimumFractionDigits + (formatMatch[2]?.length ?? 0);
  const fraction = valueMatch[3] ?? "";
  if (fraction.length > maximumFractionDigits) {
    return value.trim();
  }

  const retainedFraction = fraction.replace(/0+$/, "").padEnd(minimumFractionDigits, "0");
  return `${valueMatch[1] ?? ""}${valueMatch[2]}${retainedFraction ? `.${retainedFraction}` : ""}`;
}

function resolveRowKey<TRow extends MetronicDataTableRow>(
  row: TRow,
  rowIndex: number,
  columns: MetronicDataTableColumn<TRow>[],
  getRowKey?: (row: TRow, rowIndex: number) => string
) {
  if (getRowKey) {
    return getRowKey(row, rowIndex);
  }

  const keyColumns = columns.filter((column) => column.isKey);
  const key = keyColumns
    .map((column) => {
      const value = column.accessor ? column.accessor(row) : row[column.key];
      return value === null || value === undefined ? "" : String(value);
    })
    .filter(Boolean)
    .join(":");

  if (key) {
    return key;
  }

  const id = row.id ?? row.Id;
  return id === null || id === undefined ? String(rowIndex) : String(id);
}

function isMetronicDataTableInteractiveTarget(target: EventTarget | null) {
  return target instanceof Element && Boolean(target.closest("button, a, input, select, textarea, [role='menuitem'], [role='checkbox']"));
}

function resolveRowClassName<TRow extends MetronicDataTableRow>(
  rowClassName: MetronicDataTableProps<TRow>["rowClassName"],
  row: TRow,
  rowIndex: number
) {
  return typeof rowClassName === "function" ? rowClassName(row, rowIndex) : rowClassName;
}

function sortIcon(direction?: MetronicDataTableSortDirection) {
  if (direction === "asc") {
    return <ArrowUp aria-hidden="true" className="size-3.5" />;
  }

  if (direction === "desc") {
    return <ArrowDown aria-hidden="true" className="size-3.5" />;
  }

  return <ArrowUpDown aria-hidden="true" className="size-3.5 opacity-50" />;
}

function alignClassName(align: MetronicDataTableColumn["align"]) {
  if (align === "center") {
    return "text-center";
  }

  if (align === "end") {
    return "text-right";
  }

  return "text-left";
}

function widthStyle(width: MetronicDataTableColumn["width"]): CSSProperties | undefined {
  if (width === undefined || width === null) {
    return undefined;
  }

  return {
    width: typeof width === "number" ? `${width}px` : width
  };
}

function pinnedCellClassName(pin: MetronicDataTableColumnPin | null, header: boolean) {
  if (!pin) {
    return undefined;
  }

  return cn(
    "sticky z-10",
    header ? "z-20 bg-muted" : "bg-background",
    pin === "left" ? "border-e border-border" : "border-s border-border"
  );
}

function pinnedStyle<TRow extends MetronicDataTableRow>(
  column: MetronicDataTableColumn<TRow>,
  layout: MetronicDataTableLayoutState,
  pinnedOffsets: PinnedOffsets
): CSSProperties | undefined {
  const pin = getColumnPin(column, layout);
  if (!pin) {
    return undefined;
  }

  if (pin === "left") {
    return { left: `${pinnedOffsets.left[column.key] ?? 0}px` };
  }

  return { right: `${pinnedOffsets.right[column.key] ?? 0}px` };
}

function getColumnSortField(column: Pick<MetronicDataTableColumnConfig, "key" | "sortField">) {
  return column.sortField ?? column.key;
}

function isConventionalMetronicActionColumn(column: Pick<MetronicDataTableColumnConfig, "key">) {
  return column.key.trim().toLocaleLowerCase() === "actions";
}

function applyMetronicDataTableColumnDefaults<TRow extends MetronicDataTableRow>(
  column: MetronicDataTableColumn<TRow>
): MetronicDataTableColumn<TRow> {
  if (!isConventionalMetronicActionColumn(column)) return column;

  return {
    ...column,
    align: "center",
    defaultPin: column.defaultPin === undefined ? "right" : column.defaultPin,
    fixed: column.fixed ?? true,
    hideable: column.hideable ?? false,
    movable: column.movable ?? false,
    pinnable: column.pinnable ?? false,
    pin: column.pin === undefined ? "right" : column.pin,
    sortable: column.sortable ?? false,
    width: column.width ?? 64
  };
}

function getColumnLabel(column: Pick<MetronicDataTableColumnConfig, "key" | "title">) {
  return typeof column.title === "string" ? column.title : column.key;
}

function canHideColumn(column: Pick<MetronicDataTableColumnConfig, "fixed" | "hideable" | "isKey">) {
  return column.hideable !== false && !column.fixed && !column.isKey;
}

function canMoveColumn(column: Pick<MetronicDataTableColumnConfig, "fixed" | "movable">) {
  return column.movable !== false && !column.fixed;
}

function canPinColumn(column: Pick<MetronicDataTableColumnConfig, "fixed" | "pinnable">) {
  return column.pinnable !== false && !column.fixed;
}

function canAppearInColumnSelector(column: MetronicDataTableColumnConfig) {
  return canHideColumn(column);
}

function isColumnVisible(column: MetronicDataTableColumnConfig, layout: MetronicDataTableLayoutState) {
  const hidden = new Set(layout.hiddenColumnKeys ?? []);
  return !hidden.has(column.key);
}

function orderColumns<TRow extends MetronicDataTableRow>(
  columns: MetronicDataTableColumn<TRow>[],
  layout: MetronicDataTableLayoutState
) {
  const byKey = new Map(columns.map((column) => [column.key, column]));
  const orderedKeys = [...(layout.columnOrder ?? []), ...columns.map((column) => column.key)].filter(
    (key, index, allKeys) => byKey.has(key) && allKeys.indexOf(key) === index
  );

  return orderedKeys.map((key) => byKey.get(key)).filter(Boolean) as MetronicDataTableColumn<TRow>[];
}

function orderPinnedColumns<TRow extends MetronicDataTableRow>(
  columns: MetronicDataTableColumn<TRow>[],
  layout: MetronicDataTableLayoutState
) {
  const left: MetronicDataTableColumn<TRow>[] = [];
  const center: MetronicDataTableColumn<TRow>[] = [];
  const right: MetronicDataTableColumn<TRow>[] = [];

  for (const column of columns) {
    const pin = getColumnPin(column, layout);
    if (pin === "left") {
      left.push(column);
    } else if (pin === "right") {
      right.push(column);
    } else {
      center.push(column);
    }
  }

  return [...left, ...center, ...right];
}

function getColumnPin(column: Pick<MetronicDataTableColumnConfig, "defaultPin" | "key" | "pin">, layout: MetronicDataTableLayoutState) {
  const statePin = layout.pinnedColumnKeys?.[column.key];
  if (statePin === "left" || statePin === "right" || statePin === null) {
    return statePin;
  }

  return column.pin ?? column.defaultPin ?? null;
}

type PinnedOffsets = {
  left: Record<string, number>;
  right: Record<string, number>;
};

function createPinnedOffsets<TRow extends MetronicDataTableRow>(
  visibleColumns: MetronicDataTableColumn<TRow>[],
  layout: MetronicDataTableLayoutState,
  rightBaseOffset = 0
): PinnedOffsets {
  const left: Record<string, number> = {};
  const right: Record<string, number> = {};
  let leftOffset = 0;
  let rightOffset = rightBaseOffset;

  for (const column of visibleColumns) {
    if (getColumnPin(column, layout) === "left") {
      left[column.key] = leftOffset;
      leftOffset += estimateColumnWidth(column);
    }
  }

  for (const column of [...visibleColumns].reverse()) {
    if (getColumnPin(column, layout) === "right") {
      right[column.key] = rightOffset;
      rightOffset += estimateColumnWidth(column);
    }
  }

  return { left, right };
}

function estimateColumnWidth(column: Pick<MetronicDataTableColumnConfig, "width">) {
  if (typeof column.width === "number") {
    return column.width;
  }

  if (typeof column.width === "string" && /^\d+px$/.test(column.width)) {
    return Number(column.width.replace("px", ""));
  }

  return fallbackColumnWidth;
}

export function createDefaultMetronicDataTableLayout<TRow extends MetronicDataTableRow = MetronicDataTableRow>(
  columns: MetronicDataTableColumn<TRow>[]
): MetronicDataTableLayoutState {
  return {
    columnOrder: columns.map((column) => column.key),
    hiddenColumnKeys: columns.filter((column) => column.visible === false).map((column) => column.key),
    pinnedColumnKeys: Object.fromEntries(
      columns
        .map((column) => [column.key, column.pin ?? column.defaultPin ?? null] as const)
        .filter(([, pin]) => pin === "left" || pin === "right")
    )
  };
}

export function normalizeMetronicDataTableLayout<TRow extends MetronicDataTableRow = MetronicDataTableRow>(
  columns: MetronicDataTableColumn<TRow>[],
  layout?: MetronicDataTableLayoutState
): MetronicDataTableLayoutState {
  const columnKeys = new Set(columns.map((column) => column.key));
  const defaultLayout = createDefaultMetronicDataTableLayout(columns);
  const columnOrder = [...(layout?.columnOrder ?? defaultLayout.columnOrder ?? []), ...columns.map((column) => column.key)].filter(
    (key, index, allKeys) => columnKeys.has(key) && allKeys.indexOf(key) === index
  );
  const hiddenColumnKeys = [...new Set(layout?.hiddenColumnKeys ?? defaultLayout.hiddenColumnKeys ?? [])].filter((key) => {
    const column = columns.find((candidate) => candidate.key === key);
    return column && columnKeys.has(key) && (canHideColumn(column) || column.visible === false);
  });
  const pinnedColumnKeys: Record<string, MetronicDataTableColumnPin | null | undefined> = {};

  for (const column of columns) {
    const configuredPin = layout?.pinnedColumnKeys?.[column.key] ?? defaultLayout.pinnedColumnKeys?.[column.key] ?? null;
    if ((configuredPin === "left" || configuredPin === "right") && (canPinColumn(column) || column.fixed)) {
      pinnedColumnKeys[column.key] = configuredPin;
    }
  }

  return {
    columnOrder,
    hiddenColumnKeys,
    pinnedColumnKeys
  };
}

function setColumnVisibility<TRow extends MetronicDataTableRow>(
  columns: MetronicDataTableColumn<TRow>[],
  layout: MetronicDataTableLayoutState,
  columnKey: string,
  visible: boolean
): MetronicDataTableLayoutState {
  const hidden = new Set(layout.hiddenColumnKeys ?? []);
  const column = columns.find((candidate) => candidate.key === columnKey);
  if (!column || (!visible && !canHideColumn(column))) {
    return layout;
  }

  if (visible) {
    hidden.delete(columnKey);
  } else {
    hidden.add(columnKey);
  }

  return {
    ...layout,
    hiddenColumnKeys: [...hidden]
  };
}

function setAllSelectorColumnVisibility<TRow extends MetronicDataTableRow>(
  columns: MetronicDataTableColumn<TRow>[],
  layout: MetronicDataTableLayoutState,
  visible: boolean
) {
  return columns
    .filter(canAppearInColumnSelector)
    .reduce((next, column) => setColumnVisibility(columns, next, column.key, visible), layout);
}

function moveColumn<TRow extends MetronicDataTableRow>(
  visibleColumns: MetronicDataTableColumn<TRow>[],
  layout: MetronicDataTableLayoutState,
  columnKey: string,
  direction: "left" | "right"
): MetronicDataTableLayoutState {
  const column = visibleColumns.find((candidate) => candidate.key === columnKey);
  if (!column || !canMoveColumn(column)) {
    return layout;
  }

  const pin = getColumnPin(column, layout);
  const group = visibleColumns.filter((candidate) => getColumnPin(candidate, layout) === pin && canMoveColumn(candidate));
  const groupIndex = group.findIndex((candidate) => candidate.key === columnKey);
  const swapWith = direction === "left" ? group[groupIndex - 1] : group[groupIndex + 1];
  if (!swapWith) {
    return layout;
  }

  const order = [...(layout.columnOrder ?? visibleColumns.map((candidate) => candidate.key))];
  const from = order.indexOf(column.key);
  const to = order.indexOf(swapWith.key);
  if (from < 0 || to < 0) {
    return layout;
  }

  order[from] = swapWith.key;
  order[to] = column.key;

  return {
    ...layout,
    columnOrder: order
  };
}

function canMoveColumnInDirection<TRow extends MetronicDataTableRow>(
  columns: MetronicDataTableColumn<TRow>[],
  layout: MetronicDataTableLayoutState,
  columnKey: string,
  direction: "left" | "right"
) {
  const column = columns.find((candidate) => candidate.key === columnKey);
  if (!column || !canMoveColumn(column)) {
    return false;
  }

  const pin = getColumnPin(column, layout);
  const group = columns.filter((candidate) => getColumnPin(candidate, layout) === pin && canMoveColumn(candidate));
  const groupIndex = group.findIndex((candidate) => candidate.key === columnKey);

  return direction === "left" ? groupIndex > 0 : groupIndex >= 0 && groupIndex < group.length - 1;
}

function pinColumn(
  layout: MetronicDataTableLayoutState,
  columnKey: string,
  pin: MetronicDataTableColumnPin | null
): MetronicDataTableLayoutState {
  return {
    ...layout,
    pinnedColumnKeys: {
      ...(layout.pinnedColumnKeys ?? {}),
      [columnKey]: pin
    }
  };
}

export function normalizeMetronicDataTableSorts(
  state: Pick<MetronicDataTableState, "sortDirection" | "sortField" | "sorts">
): MetronicDataTableSort[] {
  const seen = new Set<string>();
  const sorts = (state.sorts?.length
    ? state.sorts
    : state.sortField
      ? [{ field: state.sortField, direction: state.sortDirection ?? "asc" }]
      : []
  ).filter((sort) => {
    if (!sort.field || seen.has(sort.field)) {
      return false;
    }

    seen.add(sort.field);
    return true;
  });

  return sorts.map((sort) => ({
    direction: sort.direction === "desc" ? "desc" : "asc",
    field: sort.field
  }));
}

function withSorts(state: MetronicDataTableState, sorts: MetronicDataTableSort[]): MetronicDataTableState {
  const normalizedSorts = normalizeMetronicDataTableSorts({ sorts });
  const primarySort = normalizedSorts[0];

  return {
    ...state,
    sortDirection: primarySort?.direction,
    sortField: primarySort?.field ?? null,
    sorts: normalizedSorts
  };
}

function togglePrimarySort(sorts: MetronicDataTableSort[], field: string): MetronicDataTableSort[] {
  const current = sorts[0]?.field === field ? sorts[0] : null;
  return [
    {
      direction: current?.direction === "asc" ? "desc" : "asc",
      field
    }
  ] satisfies MetronicDataTableSort[];
}

function toggleSortInList(sorts: MetronicDataTableSort[], field: string): MetronicDataTableSort[] {
  const existing = sorts.find((sort) => sort.field === field);
  if (!existing) {
    return [...sorts, { field, direction: "asc" }] satisfies MetronicDataTableSort[];
  }

  return sorts.map((sort) =>
    sort.field === field
      ? {
          ...sort,
          direction: sort.direction === "asc" ? "desc" : "asc"
        }
      : sort
  );
}

function setSortInList(
  sorts: MetronicDataTableSort[],
  field: string,
  direction: MetronicDataTableSortDirection
): MetronicDataTableSort[] {
  if (!sorts.some((sort) => sort.field === field)) {
    return [...sorts, { field, direction }] satisfies MetronicDataTableSort[];
  }

  return sorts.map((sort) => (sort.field === field ? { ...sort, direction } : sort));
}

type PaginationItem = number | "ellipsis";

function createPaginationItems(currentPageIndex: number, pageCount: number): PaginationItem[] {
  if (pageCount <= 7) {
    return Array.from({ length: pageCount }, (_, index) => index);
  }

  const pages = new Set([0, pageCount - 1, currentPageIndex - 1, currentPageIndex, currentPageIndex + 1]);
  if (currentPageIndex <= 2) {
    [1, 2, 3].forEach((page) => pages.add(page));
  }

  if (currentPageIndex >= pageCount - 3) {
    [pageCount - 4, pageCount - 3, pageCount - 2].forEach((page) => pages.add(page));
  }

  const sortedPages = [...pages].filter((page) => page >= 0 && page < pageCount).sort((left, right) => left - right);
  const items: PaginationItem[] = [];

  sortedPages.forEach((page, index) => {
    const previousPage = sortedPages[index - 1];
    if (previousPage !== undefined && page - previousPage > 1) {
      items.push("ellipsis");
    }

    items.push(page);
  });

  return items;
}

export function createMetronicDataTableColumns<TRow extends MetronicDataTableRow = MetronicDataTableRow>(
  columns: MetronicTableQueryColumnDefinition[],
  formatDateTimeFieldTitle: (title: string) => string = (title) => title
): MetronicDataTableColumn<TRow>[] {
  return columns.map((column) => {
    const dataType = normalizeMetronicDataTableDataType(column.dataType);
    const title = column.title || column.field;
    const valueLabels = new Map(
      (column.valueOptions ?? []).map((option) => [option.value.toLocaleLowerCase(), option.label])
    );

    return {
      accessor: valueLabels.size > 0
        ? (row) => {
            const value = row[column.field];
            return value === null || value === undefined
              ? value
              : valueLabels.get(String(value).toLocaleLowerCase()) ?? value;
          }
        : undefined,
      dataType,
      defaultPin: column.defaultPin,
      fixed: column.fixed,
      format: column.format,
      hideable: column.hideable,
      isKey: column.isKey,
      key: column.field,
      movable: column.movable,
      pin: column.pin,
      pinnable: column.pinnable,
      rendererKey: column.rendererKey,
      sortable: column.sortable !== false,
      sortField: column.sortField ?? undefined,
      title: dataType === "date" || dataType === "dateTime" ? formatDateTimeFieldTitle(title) : title,
      visible: column.visibleByDefault !== false,
      width: column.width ?? undefined
    };
  });
}

export function createMetronicDataTablePage<TRow extends MetronicDataTableRow = MetronicDataTableRow>(
  result: MetronicTableQueryResult<TRow>
): MetronicDataTablePage<TRow> {
  return {
    rows: result.rows,
    totalCount: result.totalCount,
    unfilteredTotalCount: result.unfilteredTotalCount
  };
}

export function createMetronicTableQueryRequest(
  state: MetronicDataTableState,
  options: MetronicTableQueryRequestOptions = {}
): MetronicTableQueryRequest {
  const filters = [...(options.filters ?? [])];
  const search = state.search?.trim();

  if (search && options.searchField) {
    filters.push({
      field: options.searchField,
      operator: options.searchOperator ?? 3,
      value: search
    });
  }

  return {
    filters,
    skip: Math.max(0, state.pageIndex) * Math.max(1, state.pageSize),
    sort: normalizeMetronicDataTableSorts(state).map((sort) => ({
      direction: sort.direction === "desc" ? 2 : 1,
      field: sort.field
    })),
    take: Math.max(1, state.pageSize)
  };
}

export function createMetronicDataTableStateFromTableQueryResult(
  result: Pick<MetronicTableQueryResult, "skip" | "take">,
  current?: Pick<MetronicDataTableState, "layout" | "search" | "sortDirection" | "sortField" | "sorts">
): MetronicDataTableState {
  const pageSize = Math.max(1, result.take);
  const sorts = normalizeMetronicDataTableSorts(current ?? {});
  const primarySort = sorts[0];

  return {
    layout: current?.layout,
    pageIndex: Math.floor(Math.max(0, result.skip) / pageSize),
    pageSize,
    search: current?.search,
    sortDirection: primarySort?.direction,
    sortField: primarySort?.field ?? null,
    sorts
  };
}

export function normalizeMetronicDataTableDataType(
  dataType: MetronicTableQueryColumnDefinition["dataType"]
): MetronicDataTableDataType {
  if (typeof dataType === "number") {
    return dataTypeMap[dataType] ?? "other";
  }

  return dataType;
}
