import { useCallback, useEffect, useId, useMemo, useRef, useState, type KeyboardEvent, type MouseEvent, type ReactNode } from "react";
import { ArrowDownUp, CalendarDays, ChevronLeft, ChevronRight, ChevronsDown, ChevronsLeft, ChevronsRight, ChevronsUp, CircleHelp, Copy, Download, Eye, Folder, FolderOpen, FolderPlus, Grid2X2, List, MoreVertical, PanelLeftClose, PanelLeftOpen, Pencil, Scissors, Trash2 } from "lucide-react";
import { MetronicEntityActionMenu, type MetronicEntityActionMenuItem } from "../ui/ActionMenu";
import { MetronicActionButton } from "../ui/ActionButton";
import { MetronicButton } from "../ui/Button";
import { MetronicCheckbox } from "../ui/Checkbox";
import { MetronicCriticalConfirmationModal } from "../ui/Confirmation";
import { MetronicDataTable, type MetronicDataTableColumn, type MetronicDataTableLayoutState, type MetronicDataTableState } from "../ui/DataTable";
import { MetronicDisplayModeSelector } from "../ui/DisplayModeSelector";
import { MetronicEntityCard, MetronicEntityCardCollection } from "../ui/EntityCardCollection";
import { MetronicExplorer, type MetronicExplorerLeftPaneState, type MetronicExplorerRightPaneState } from "../ui/Explorer";
import { MetronicFaq, type MetronicFaqItem } from "../ui/Faq";
import { MetronicFileTypeIcon } from "../ui/FileTypeIcon";
import { MetronicInputField, MetronicSearchInput } from "../ui/Input";
import { MetronicModal, MetronicModalBody, MetronicModalContent, MetronicModalDescription, MetronicModalFooter, MetronicModalHeader, MetronicModalTitle } from "../ui/Modal";
import { MetronicPopover, MetronicPopoverContent, MetronicPopoverTrigger } from "../ui/Popover";
import { MetronicSelectField } from "../ui/Select";
import { MetronicSheet, MetronicSheetBody, MetronicSheetContent, MetronicSheetDescription, MetronicSheetFooter, MetronicSheetHeader, MetronicSheetTitle } from "../ui/Sheet";
import { MetronicStateNotice } from "../ui/StateNotice";
import { MetronicSwitchField } from "../ui/Switch";
import { MetronicToastProvider, useMetronicToast } from "../ui/Toast";
import { MetronicTooltip, MetronicTooltipContent, MetronicTooltipProvider, MetronicTooltipTrigger } from "../ui/Tooltip";
import { getMetronicTreeChildLoadState, getMetronicTreeExpandableNodeIds, MetronicTree, type MetronicTreeNode } from "../ui/Tree";
import { expandMetronicTreeRecursively } from "../ui/RecursiveTreeExpansion";
import { useFoundationMetronicDateTime } from "../../dateTime/MetronicDateTime";
import { cn } from "../../lib/cn";
import {
  useMetronicFileManagerInteraction,
  type MetronicFileManagerInteractionController
} from "./FileManagerInteractionController";
import {
  getMetronicFileManagerOperationFeedback,
  isSafeMetronicFileManagerName,
  useMetronicFileManagerOperationCommands,
  type MetronicFileManagerOperationCommands,
  type MetronicFileManagerOperationController,
  type MetronicFileManagerOperationRequest,
  type MetronicFileManagerOperationResult
} from "./FileManagerOperationCommands";

export type MetronicFileManagerItemKind = "file" | "folder";
export type MetronicFileManagerSearchScope = "current-folder" | "recursive";
export type MetronicFileManagerViewMode = "table" | "grid";
export type MetronicFileManagerSortField = "name" | "uploaded" | "type" | "size";
export type MetronicFileManagerSortDirection = "asc" | "desc";
export type MetronicFileManagerDatePreset = "today" | "yesterday" | "last-24-hours" | "last-7-days" | "last-30-days";

/** Safe, actor-scoped lifecycle data supplied by an authorized host. */
export type MetronicFileManagerRecycleActivityItem = {
  action: "recycled" | "restored";
  occurredAtUtc: string;
};

/**
 * Host-neutral session presentation for one just-recycled item. It carries no
 * identifier, retention information, actor, path, artifact, or provider data.
 */
export type MetronicFileManagerRecycleRecoveryPresentation = {
  activityItems?: readonly MetronicFileManagerRecycleActivityItem[];
  activityState?: "idle" | "loading" | "ready" | "unavailable";
  isUndoPending?: boolean;
  state: "recycled" | "restored";
  onRequestActivity?: () => void;
  onUndo?: () => void;
};

/**
 * Custom date values stay as DD/MM/YYYY strings. They are form input only;
 * the host's authorization/query service remains responsible for London date
 * parsing and trusted range boundaries.
 */
export type MetronicFileManagerQuery = {
  currentFolderId: string | null;
  customDateFrom?: string;
  customDateTo?: string;
  datePreset?: MetronicFileManagerDatePreset;
  pageIndex: number;
  pageSize: number;
  search: string;
  scope: MetronicFileManagerSearchScope;
  sortDirection: MetronicFileManagerSortDirection;
  sortField: MetronicFileManagerSortField;
};

export type MetronicFileManagerItem = {
  childCount?: number | null;
  extension?: string | null;
  id: string;
  kind: MetronicFileManagerItemKind;
  location?: string[];
  mimeType?: string | null;
  name: string;
  /** A host-provided presentation hint; the download host must reauthorize the exact item. */
  isDownloadable?: boolean;
  /** A host-provided presentation hint; folder ZIP requests are freshly server-authorized. */
  isArchiveDownloadable?: boolean;
  /** A host-provided presentation hint; preview requests are freshly server-authorized. */
  isPreviewable?: boolean;
  sizeBytes?: number | null;
  typeLabel?: string | null;
  uploadedAt?: string | null;
};

export type MetronicFileManagerProps = {
  breadcrumb?: Array<{ id: string; label: string }>;
  contentDescription?: ReactNode;
  contentError?: ReactNode;
  contentItems: readonly MetronicFileManagerItem[];
  /** Authorized result total, which may exceed the current server-paged rows. */
  contentTotalCount?: number;
  contentState?: MetronicExplorerRightPaneState;
  /** Host-provided presentation hint only; server authorization remains final. */
  canDownloadSelectionArchive?: boolean;
  /** Optional maximum distinct selected items for one archive request. */
  maxArchiveSelectionCount?: number;
  /** Optional host-owned commands rendered beside the standard creation commands. */
  commandBarActions?: ReactNode;
  /** When enabled, Help follows host commands in keyboard and visual order. */
  helpAfterCommandBarActions?: boolean;
  /** Safe host help topics rendered in the Foundation File Manager Help sheet. */
  helpItems?: readonly MetronicFaqItem[];
  currentFolderId?: string | null;
  /** Initial desktop folder-pane visibility for an uncontrolled Explorer. */
  defaultFoldersVisible?: boolean;
  defaultViewMode?: MetronicFileManagerViewMode;
  /** Optional host-controlled desktop folder-pane visibility. */
  foldersVisible?: boolean;
  hierarchyGuides?: boolean;
  onCreateFolder?: () => void;
  onCurrentFolderChange?: (folderId: string) => void;
  /** Reports an explicit desktop Hide/Show folders choice to the host. */
  onFoldersVisibleChange?: (visible: boolean) => void;
  /** Invoked only for a host-presented downloadable file. No UI result is implied. */
  onDownload?: (item: MetronicFileManagerItem) => void;
  /** Fetches one authenticated Blob. The Explorer owns the temporary object URL and cleanup. */
  onPreview?: (item: MetronicFileManagerItem, signal: AbortSignal) => Promise<Blob | null>;
  /** Invoked only for a host-presented archive-capable ordinary folder. */
  onDownloadFolderArchive?: (item: MetronicFileManagerItem) => void;
  /** Receives the current opaque selection; it conveys no archive authority. */
  onDownloadSelectionArchive?: (selectedIds: readonly string[]) => void;
  /** Receives every bounded terminal command result; it never grants authority. */
  onOperationTerminalResult?: (request: MetronicFileManagerOperationRequest, result: MetronicFileManagerOperationResult) => void;
  /** Receives raw UI query values after a 300 ms debounce with stale requests aborted. */
  onQueryChange?: (query: MetronicFileManagerQuery, signal: AbortSignal) => void | Promise<void>;
  onRefresh?: () => void;
  /** Reports the current opaque, in-memory result selection; it conveys no authority. */
  onSelectionChange?: (selectedIds: readonly string[]) => void;
  onRequestTreeChildren?: (node: MetronicTreeNode, context: { signal: AbortSignal }) =>
    void | readonly MetronicTreeNode[] | Promise<void | readonly MetronicTreeNode[]>;
  onUpload?: (event: MouseEvent<HTMLButtonElement>) => void;
  /** Prevents duplicate generation requests while the host awaits a terminal result. */
  isArchiveDownloadPending?: boolean;
  /** Generic command callback and presentation hints. Capability hints never grant authority. */
  operationCommands?: MetronicFileManagerOperationCommands;
  query?: Partial<MetronicFileManagerQuery>;
  /** Optional immediate, session-local recovery and actor activity presentation. */
  recycleRecovery?: MetronicFileManagerRecycleRecoveryPresentation;
  /** Opaque host session token used only to clear in-memory clipboard intent when it changes. */
  sessionIdentity?: string | null;
  treeError?: ReactNode;
  treeItems: MetronicTreeNode[];
  treeState?: MetronicExplorerLeftPaneState;
};

const defaultTableState: MetronicDataTableState = {
  pageIndex: 0,
  pageSize: 25,
  search: "",
  sortField: "name",
  sortDirection: "asc"
};

/**
 * A host-neutral File Manager workspace. It owns view, query, controlled
 * selection and responsive presentation; hosts provide only authorized logical
 * labels and result data through the supplied contract.
 */
export function MetronicFileManagerExplorer(props: MetronicFileManagerProps) {
  return <MetronicTooltipProvider><MetronicToastProvider><MetronicFileManagerExplorerContent {...props} /></MetronicToastProvider></MetronicTooltipProvider>;
}

function MetronicFileManagerExplorerContent({
  breadcrumb = [],
  canDownloadSelectionArchive = false,
  commandBarActions,
  contentDescription,
  contentError,
  contentItems,
  contentTotalCount,
  contentState = "ready",
  currentFolderId: controlledCurrentFolderId,
  defaultFoldersVisible = true,
  defaultViewMode = "table",
  foldersVisible: controlledFoldersVisible,
  helpAfterCommandBarActions = false,
  helpItems = [],
  hierarchyGuides = true,
  isArchiveDownloadPending = false,
  maxArchiveSelectionCount,
  onCreateFolder,
  onCurrentFolderChange,
  onFoldersVisibleChange,
  onDownload,
  onDownloadFolderArchive,
  onDownloadSelectionArchive,
  onPreview,
  onOperationTerminalResult,
  onQueryChange,
  onRefresh,
  onSelectionChange,
  onRequestTreeChildren,
  onUpload,
  operationCommands,
  query,
  recycleRecovery,
  sessionIdentity,
  treeError,
  treeItems,
  treeState = "ready"
}: MetronicFileManagerProps) {
  const [viewMode, setViewMode] = useState<MetronicFileManagerViewMode>(defaultViewMode);
  const [uncontrolledFoldersVisible, setUncontrolledFoldersVisible] = useState(defaultFoldersVisible);
  const foldersVisible = controlledFoldersVisible ?? uncontrolledFoldersVisible;
  const changeFoldersVisible = useCallback((visible: boolean) => {
    if (controlledFoldersVisible === undefined) setUncontrolledFoldersVisible(visible);
    onFoldersVisibleChange?.(visible);
  }, [controlledFoldersVisible, onFoldersVisibleChange]);
  const [foldersSheetOpen, setFoldersSheetOpen] = useState(false);
  const [helpOpen, setHelpOpen] = useState(false);
  const [expandedNodeIds, setExpandedNodeIds] = useState<string[]>([]);
  const [recursiveExpansion, setRecursiveExpansion] = useState<{
    failed: boolean;
    limitReached: boolean;
    loadedCount: number;
    status: "idle" | "running" | "partial";
  }>({ failed: false, limitReached: false, loadedCount: 0, status: "idle" });
  const recursiveExpansionController = useRef<AbortController | null>(null);
  const [treeFocusNodeId, setTreeFocusNodeId] = useState<string | null>(controlledCurrentFolderId ?? query?.currentFolderId ?? null);
  const [selectionNotice, setSelectionNotice] = useState<{
    message: string;
    reconciledSelectionIds: string[];
  } | null>(null);
  const [previewItem, setPreviewItem] = useState<MetronicFileManagerItem | null>(null);
  const [tableLayout, setTableLayout] = useState<MetronicDataTableLayoutState | undefined>(undefined);
  const [uncontrolledCurrentFolderId, setUncontrolledCurrentFolderId] = useState<string | null>(query?.currentFolderId ?? null);
  const [uncontrolledQuery, setUncontrolledQuery] = useState<MetronicFileManagerQuery>({
    currentFolderId: query?.currentFolderId ?? null,
    customDateFrom: query?.customDateFrom,
    customDateTo: query?.customDateTo,
    datePreset: query?.datePreset,
    pageIndex: query?.pageIndex ?? defaultTableState.pageIndex,
    pageSize: query?.pageSize ?? defaultTableState.pageSize,
    search: query?.search ?? "",
    scope: query?.scope ?? "current-folder",
    sortDirection: query?.sortDirection ?? "asc",
    sortField: query?.sortField ?? "name"
  });
  const foldersControlId = useId();
  const currentFolderId = controlledCurrentFolderId ?? uncontrolledCurrentFolderId;
  const selectionScopeRef = useRef({ currentFolderId, sessionIdentity });
  const selectionScopeIsCurrent = selectionScopeRef.current.currentFolderId === currentFolderId &&
    selectionScopeRef.current.sessionIdentity === sessionIdentity;
  const effectiveQuery: MetronicFileManagerQuery = { ...uncontrolledQuery, ...query, currentFolderId };
  const authorizedResourceIds = useMemo(() => contentItems.map((item) => item.id), [contentItems]);
  const selection = useMetronicFileManagerInteraction({
    authorizedResourceIds,
    currentFolderId,
    sessionIdentity
  });
  useEffect(() => {
    onSelectionChange?.(selection.selectedIds);
  }, [onSelectionChange, selection.selectedIds]);
  const { toast } = useMetronicToast();
  const operations = useMetronicFileManagerOperationCommands(
    operationCommands,
    selection,
    (request, result) => {
      const feedback = getMetronicFileManagerOperationFeedback(request, result);
      toast(feedback);
      onOperationTerminalResult?.(request, result);
      onRefresh?.();
    }
  );
  const selectedIds = selection.selectedIds;
  const expandableNodeIds = useMemo(() => getMetronicTreeExpandableNodeIds(treeItems), [treeItems]);
  const hasLoadedExpandedBranch = expandedNodeIds.some((id) => treeHasLoadedChildren(treeItems, id));
  const hasLoadedCollapsedBranch = expandableNodeIds.some((id) => !expandedNodeIds.includes(id));
  const expandUnavailableLabel = expandableNodeIds.length
    ? "Expand folders unavailable: all available folders are already expanded"
    : "Expand folders unavailable: no expandable folders are available";
  const queryHasFilters = Boolean(effectiveQuery.search || effectiveQuery.datePreset || effectiveQuery.customDateFrom || effectiveQuery.customDateTo || effectiveQuery.scope === "recursive");
  const isRecursiveExpansionRunning = recursiveExpansion.status === "running";

  useEffect(() => {
    recursiveExpansionController.current?.abort();
    recursiveExpansionController.current = null;
    setRecursiveExpansion({ failed: false, limitReached: false, loadedCount: 0, status: "idle" });
    return () => recursiveExpansionController.current?.abort();
  }, [sessionIdentity]);

  const startRecursiveExpansion = useCallback(async () => {
    if (!onRequestTreeChildren || recursiveExpansionController.current) return;
    const controller = new AbortController();
    recursiveExpansionController.current = controller;
    setRecursiveExpansion({ failed: false, limitReached: false, loadedCount: 0, status: "running" });
    try {
      const result = await expandMetronicTreeRecursively({
        initialExpandedNodeIds: expandedNodeIds,
        items: treeItems,
        onProgress: (progress) => {
          setExpandedNodeIds(progress.expandedNodeIds);
          setRecursiveExpansion((current) => ({ ...current, loadedCount: progress.loadedCount }));
        },
        requestChildren: onRequestTreeChildren,
        signal: controller.signal
      });
      setExpandedNodeIds(result.expandedNodeIds);
      const partial = result.failedNodeIds.length > 0 || result.limitReached;
      setRecursiveExpansion({
        failed: result.failedNodeIds.length > 0,
        limitReached: result.limitReached,
        loadedCount: result.loadedCount,
        status: partial ? "partial" : "idle"
      });
    } catch {
      if (!controller.signal.aborted) {
        setRecursiveExpansion((current) => ({ ...current, failed: true, status: "partial" }));
      }
    } finally {
      if (recursiveExpansionController.current === controller) recursiveExpansionController.current = null;
      if (controller.signal.aborted) {
        setRecursiveExpansion((current) => ({ ...current, status: "idle" }));
      }
    }
  }, [expandedNodeIds, onRequestTreeChildren, treeItems]);

  useEffect(() => {
    if (!currentFolderId) return;
    setTreeFocusNodeId(currentFolderId);
    const ancestors = findTreeAncestorIds(treeItems, currentFolderId);
    if (ancestors.length) {
      setExpandedNodeIds((current) => [...new Set([...current, ...ancestors])]);
    }
  }, [currentFolderId, treeItems]);

  useEffect(() => {
    const sameScope = selectionScopeRef.current.currentFolderId === currentFolderId &&
      selectionScopeRef.current.sessionIdentity === sessionIdentity;
    selectionScopeRef.current = { currentFolderId, sessionIdentity };
    if (!sameScope) {
      setSelectionNotice(null);
      // Folder intent can change before destination rows arrive. Clear only
      // current-result selection; the controller retains opaque clipboard intent.
      selection.selectNone();
      return;
    }
    const authorized = new Set(authorizedResourceIds);
    const unavailableCount = selectedIds.filter((id) => !authorized.has(id)).length;
    if (unavailableCount) {
      setSelectionNotice({
        message: unavailableCount === 1 ? "One selected item is no longer available." : "Selected items are no longer available.",
        reconciledSelectionIds: selectedIds.filter((id) => authorized.has(id))
      });
    } else {
      const selected = new Set(selectedIds);
      // Automatic reconciliation can leave zero or several valid selections.
      // Keep its loss notice until a later selection change, regardless of order.
      setSelectionNotice((notice) => notice && (notice.reconciledSelectionIds.length !== selectedIds.length ||
        !notice.reconciledSelectionIds.every((id) => selected.has(id))) ? null : notice);
    }
  }, [authorizedResourceIds, currentFolderId, selectedIds, selection.selectNone, sessionIdentity]);

  useEffect(() => {
    if (previewItem && !contentItems.some((item) => item.id === previewItem.id)) {
      setPreviewItem(null);
    }
  }, [contentItems, previewItem]);

  useEffect(() => {
    if (!onQueryChange) {
      return;
    }

    const controller = new AbortController();
    const timeout = window.setTimeout(() => {
      void onQueryChange(effectiveQuery, controller.signal);
    }, 300);
    return () => {
      controller.abort();
      window.clearTimeout(timeout);
    };
  }, [
    effectiveQuery.currentFolderId,
    effectiveQuery.customDateFrom,
    effectiveQuery.customDateTo,
    effectiveQuery.datePreset,
    effectiveQuery.pageIndex,
    effectiveQuery.pageSize,
    effectiveQuery.scope,
    effectiveQuery.search,
    effectiveQuery.sortDirection,
    effectiveQuery.sortField,
    onQueryChange
  ]);

  const updateQuery = (next: Partial<MetronicFileManagerQuery>, resetPage = true) => {
    setUncontrolledQuery((current) => ({
      ...current,
      ...next,
      ...(resetPage && next.pageIndex === undefined ? { pageIndex: 0 } : {})
    }));
  };

  const clearQuery = () => updateQuery({
    customDateFrom: undefined,
    customDateTo: undefined,
    datePreset: undefined,
    scope: "current-folder",
    search: ""
  });

  const activateFolder = (folderId: string) => {
    if (controlledCurrentFolderId === undefined) {
      setUncontrolledCurrentFolderId(folderId);
    }
    updateQuery({ currentFolderId: folderId });
    onCurrentFolderChange?.(folderId);
  };

  const itemColumns = useMemo<MetronicDataTableColumn<MetronicFileManagerItem>[]>(
    () => [
      {
        key: "name",
        title: "Name",
        fixed: true,
        hideable: false,
        pin: "left",
        render: (_value, item) => <FileManagerItemName item={item} query={effectiveQuery.search} onActivateFolder={activateFolder} />,
        sortable: true
      },
      { key: "type", title: "Type", accessor: (item) => item.typeLabel ?? (item.kind === "folder" ? "Folder" : "File") },
      { key: "size", title: "Size", accessor: (item) => formatItemSize(item) },
      { key: "uploaded", title: "Uploaded", render: (_value, item) => <FileManagerUploadedDate uploadedAt={item.uploadedAt} />, sortField: "uploaded" },
      ...(effectiveQuery.scope === "recursive"
        ? [{ key: "location", title: "Location", accessor: (item: MetronicFileManagerItem) => item.location?.join(" / ") ?? "" }]
        : []),
      {
        key: "actions",
        title: "Actions",
        render: (_value, item) => <FileManagerItemActions item={item} operations={operations} onDownload={onDownload} onDownloadFolderArchive={onDownloadFolderArchive} onOpen={item.kind === "folder" ? () => activateFolder(item.id) : undefined} onPreview={onPreview ? () => setPreviewItem(item) : undefined} />
      }
    ],
    [effectiveQuery.scope, onDownload, onDownloadFolderArchive, onPreview, operations]
  );

  const renderFolderTree = (treeClassName: string) => (
    <div aria-disabled={isRecursiveExpansionRunning || undefined} className="flex h-full min-h-0 flex-1 flex-col" inert={isRecursiveExpansionRunning || undefined}>
      <MetronicTree
        activeNodeId={treeFocusNodeId}
        className="min-h-0 flex-1"
        compactOneLine
        density="compact"
        emptyDescription="No authorized folders are available."
        emptyTitle="No folders"
        errorDescription={treeState === "error" ? treeError ?? "The folder tree could not be loaded." : undefined}
        expandedNodeIds={expandedNodeIds}
        expansionIndicator="plus-minus"
        hierarchyGuides={hierarchyGuides}
        isForbidden={treeState === "forbidden"}
        isLoading={treeState === "loading"}
        items={withFolderTreeIcons(treeItems, expandedNodeIds)}
        selectionMode="navigation"
        showExpansionControls={false}
        treeClassName={treeClassName}
        onActiveNodeIdChange={setTreeFocusNodeId}
        onExpandedNodeIdsChange={setExpandedNodeIds}
        onNodeActivate={(node) => activateFolder(node.id)}
        onRequestChildren={onRequestTreeChildren}
      />
    </div>
  );

  const queryFilters = (
    <>
      <MetronicSwitchField
        checked={effectiveQuery.scope === "recursive"}
        className="min-h-8 items-center gap-2"
        label="Include subfolders"
        labelClassName="whitespace-nowrap"
        size="sm"
        onCheckedChange={(checked) => updateQuery({ scope: checked ? "recursive" : "current-folder" })}
      />
      <DateRangeFilter
        customDateFrom={effectiveQuery.customDateFrom}
        customDateTo={effectiveQuery.customDateTo}
        datePreset={effectiveQuery.datePreset}
        onChange={(dateFilter) => updateQuery(dateFilter)}
      />
    </>
  );

  const tableState: MetronicDataTableState = {
    pageIndex: effectiveQuery.pageIndex,
    pageSize: effectiveQuery.pageSize,
    search: effectiveQuery.search,
    sortField: effectiveQuery.sortField,
    sortDirection: effectiveQuery.sortDirection,
    layout: tableLayout
  };
  const displayModeSelector = (
    <MetronicDisplayModeSelector
      aria-label="File Manager view"
      options={[{ icon: <List aria-hidden="true" />, label: "Table", value: "table" }, { icon: <Grid2X2 aria-hidden="true" />, label: "Grid", value: "grid" }]}
      showLabels={false}
      value={viewMode}
      onValueChange={(value) => setViewMode(value as MetronicFileManagerViewMode)}
    />
  );
  const creationCommands = (
    <>
      {onUpload ? <MetronicActionButton action="upload" label="Upload" priority="primary" size="sm" type="button" onClick={onUpload} /> : null}
      {operations.can(operationCommands?.currentTargetId, "create-folder") ? (
        <FileManagerNewFolderButton disabled={operations.isPending} onClick={operations.requestNewFolder} />
      ) : onCreateFolder ? <FileManagerNewFolderButton onClick={onCreateFolder} /> : null}
    </>
  );
  const pasteCommand = operations.canPasteHere ? (
    <MetronicButton disabled={operations.isPending} size="sm" type="button" variant="outline" onClick={() => void operations.pasteHere()}>Paste here</MetronicButton>
  ) : null;
  const filesToolbarActions = (
    <>
      {!foldersVisible ? <FileManagerFolderVisibilityButton className="hidden lg:inline-flex" mode="show" onClick={() => changeFoldersVisible(true)} /> : null}
      <MetronicButton className="lg:hidden" id={foldersControlId} size="sm" type="button" variant="outline" onClick={() => setFoldersSheetOpen(true)}>
        <PanelLeftOpen aria-hidden="true" />
        Folders
      </MetronicButton>
      <FileManagerBulkToolbar canDownloadSelectionArchive={canDownloadSelectionArchive} isArchiveDownloadPending={isArchiveDownloadPending} maxArchiveSelectionCount={maxArchiveSelectionCount} operations={operations} selection={selection} onDownloadSelectionArchive={onDownloadSelectionArchive} />
      {selectedIds.length ? null : creationCommands}
      {pasteCommand}
      {displayModeSelector}
    </>
  );
  const filesToolbarUtilities = (
    <>
      {helpAfterCommandBarActions ? commandBarActions : null}
      {helpItems.length ? (
        <MetronicButton aria-label="Open File Manager help" size="sm" type="button" variant="ghost" onClick={() => setHelpOpen(true)}>
          <CircleHelp aria-hidden="true" />
          Help
        </MetronicButton>
      ) : null}
      {helpAfterCommandBarActions ? null : commandBarActions}
    </>
  );
  const filesContext = (
    <div className="space-y-3 border-b border-border px-5 py-3" data-slot="file-manager-location-context">
      <LocationBreadcrumb breadcrumb={breadcrumb} onActivate={activateFolder} />
      {contentDescription ? <div className="text-sm text-muted-foreground">{contentDescription}</div> : null}
      {selectionNotice && selectionScopeIsCurrent ? <p aria-live="polite" className="sr-only">{selectionNotice.message}</p> : null}
      <FileManagerRecycleRecoveryPanel recovery={recycleRecovery} />
    </div>
  );

  if (treeState === "forbidden" && contentState === "forbidden") {
    return <section className="flex min-h-0 flex-1 flex-col" data-slot="file-manager-explorer">
      <div className="rounded-lg border border-border bg-background p-5 shadow-xs" data-slot="file-manager-unavailable">
        <MetronicStateNotice kind="error" title="File Manager access required">
          <div className="space-y-3">
            <p>The requested folder is not available in your authorized File Manager roots.</p>
            {onRefresh ? <MetronicButton type="button" variant="outline" onClick={onRefresh}>Return to my files</MetronicButton> : null}
          </div>
        </MetronicStateNotice>
      </div>
    </section>;
  }

  return (
    <section className="flex min-h-0 flex-1 flex-col" data-slot="file-manager-explorer">
      <MetronicExplorer
        className="min-h-0 flex-1"
        defaultLeftWidth={320}
        fillStackedDetail
        height="fill"
        hideLeftPane={!foldersVisible}
        layout="bounded-left"
        maxLeftWidth={400}
        minLeftWidth={280}
        leftPane={{
          // The desktop navigation surface must not become a stacked Tree on
          // narrow screens. The Folders Sheet below is the only narrow Tree.
          className: "hidden lg:flex",
          children: renderFolderTree("foundation-scroll-boundary h-full min-h-0 max-h-none"),
          contentClassName: "overflow-hidden",
          description: recursiveExpansion.status === "partial" ? (
            <span className="flex flex-wrap items-center gap-2 text-destructive" role="status">
              {recursiveExpansion.limitReached ? "Folder expansion stopped at the safe limit." : "Some folders could not be expanded."}
              <MetronicButton size="sm" type="button" variant="outline" onClick={() => void startRecursiveExpansion()}>Retry</MetronicButton>
            </span>
          ) : undefined,
          state: treeState,
          toolbar: <>
            <FileManagerFolderVisibilityButton mode="hide" onClick={() => changeFoldersVisible(false)} />
            <FileManagerFoldersToolbar
              canCollapse={hasLoadedExpandedBranch}
              canExpand={Boolean(onRequestTreeChildren && hasLoadedCollapsedBranch)}
              expandUnavailableLabel={expandUnavailableLabel}
              isExpanding={isRecursiveExpansionRunning}
              loadedCount={recursiveExpansion.loadedCount}
              onCancel={() => recursiveExpansionController.current?.abort()}
              onCollapse={() => {
                setExpandedNodeIds([]);
                const rootId = treeItems[0]?.id;
                if (rootId) activateFolder(rootId);
              }}
              onExpand={() => void startRecursiveExpansion()}
            />
          </>
        }}
        rightPane={{
          children: (
            contentState === "forbidden" ? <div className="p-5"><ContentForbidden onRefresh={onRefresh} /></div> : viewMode === "table" ? (
                <MetronicDataTable
                  aria-label="Files and folders"
                  columns={itemColumns}
                  context={filesContext}
                  emptyDescription={queryHasFilters ? <ClearQueryButton onClick={clearQuery} /> : "No authorized items were returned for this folder."}
                  emptyTitle={queryHasFilters ? "No items match this search and filter" : "This folder is empty"}
                  errorMessage={contentState === "error" ? <ContentError onRefresh={onRefresh}>{contentError}</ContentError> : undefined}
                  frame="bare"
                  getRowKey={(item) => item.id}
                  isLoading={contentState === "loading"}
                  page={{ rows: [...contentItems], totalCount: contentTotalCount ?? contentItems.length }}
                  selectedRowKeys={selectedIds}
                  selectionLabel="Select item"
                  searchLabel={effectiveQuery.scope === "recursive" ? "Search current folder and subfolders" : "Search current folder"}
                  searchPlaceholder="Search"
                  refreshButtonLabel="Refresh"
                  refreshDescription="Refresh files and folders"
                  resetLayoutButtonLabel="Reset"
                  resetLayoutDescription="Reset file table layout"
                  showColumnSelector
                  showRefresh
                  state={tableState}
                  toolbar={queryFilters}
                  toolbarActions={filesToolbarActions}
                  toolbarGroupBehavior="ordered"
                  toolbarToolsPlacement="secondary"
                  toolbarUtilities={filesToolbarUtilities}
                  onRefresh={onRefresh}
                  onRowActivate={(item) => item.kind === "folder" ? activateFolder(item.id) : selection.toggle(item.id)}
                  onSelectedRowKeysChange={(ids, change) => {
                    if (change?.isRangeSelection) {
                      selection.selectRange(change.rowKey);
                      return;
                    }
                    selection.replaceSelection(ids);
                  }}
                  onStateChange={(state, reason) => {
                    if (reason === "layout") {
                      setTableLayout(state.layout);
                      return;
                    }
                    if (reason === "reset") {
                      setTableLayout(state.layout);
                    }
                    if (reason === "refresh") return;
                    updateQuery({
                      pageIndex: state.pageIndex,
                      pageSize: state.pageSize,
                      search: state.search ?? "",
                      sortDirection: (state.sortDirection ?? "asc") as MetronicFileManagerSortDirection,
                      sortField: (state.sortField ?? "name") as MetronicFileManagerSortField
                    }, reason !== "page" && reason !== "pageSize");
                  }}
                />
              ) : (
                <GridContent
                  context={filesContext}
                  contentError={contentError}
                  contentItems={contentItems}
                  contentTotalCount={contentTotalCount ?? contentItems.length}
                  contentState={contentState}
                  effectiveQuery={effectiveQuery}
                  onActivateFolder={activateFolder}
                  onClearQuery={clearQuery}
                  onQueryChange={updateQuery}
                  onRefresh={onRefresh}
                  onDownload={onDownload}
                  onDownloadFolderArchive={onDownloadFolderArchive}
                  onPreview={onPreview ? (item) => setPreviewItem(item) : undefined}
                  queryFilters={queryFilters}
                  selection={selection}
                  operations={operations}
                  toolbarActions={filesToolbarActions}
                  toolbarUtilities={filesToolbarUtilities}
                />
              )
          ),
          // Keep the browser context (breadcrumb/query/Refresh) available
          // during content failures rather than replacing the whole pane.
          contentClassName: "overflow-auto p-0",
          state: "ready",
        }}
      />

      <MetronicSheet
        open={foldersSheetOpen}
        onOpenChange={(open) => {
          setFoldersSheetOpen(open);
          if (!open) {
            requestAnimationFrame(() => document.getElementById(foldersControlId)?.focus());
          }
        }}
      >
        <MetronicSheetContent className="w-[min(22rem,calc(100vw-2rem))] lg:hidden" side="left">
          <MetronicSheetHeader>
            <div className="flex items-center justify-between gap-2">
              <MetronicSheetTitle>Folders</MetronicSheetTitle>
              <FileManagerFoldersToolbar
                canCollapse={hasLoadedExpandedBranch}
                canExpand={Boolean(onRequestTreeChildren && hasLoadedCollapsedBranch)}
                expandUnavailableLabel={expandUnavailableLabel}
                isExpanding={isRecursiveExpansionRunning}
                loadedCount={recursiveExpansion.loadedCount}
                onCancel={() => recursiveExpansionController.current?.abort()}
                onCollapse={() => {
                  setExpandedNodeIds([]);
                  const rootId = treeItems[0]?.id;
                  if (rootId) activateFolder(rootId);
                }}
                onExpand={() => void startRecursiveExpansion()}
              />
            </div>
          </MetronicSheetHeader>
          <MetronicSheetBody className="flex min-h-0 flex-col overflow-hidden">
            {recursiveExpansion.status === "partial" ? (
              <div className="flex flex-wrap items-center gap-2 px-1 pb-3 text-sm text-destructive" role="status">
                {recursiveExpansion.limitReached ? "Folder expansion stopped at the safe limit." : "Some folders could not be expanded."}
                <MetronicButton size="sm" type="button" variant="outline" onClick={() => void startRecursiveExpansion()}>Retry</MetronicButton>
              </div>
            ) : null}
            {renderFolderTree("foundation-scroll-boundary h-full min-h-0 max-h-none")}
          </MetronicSheetBody>
        </MetronicSheetContent>
      </MetronicSheet>
      <MetronicSheet open={helpOpen} onOpenChange={setHelpOpen}>
        <MetronicSheetContent className="flex w-[min(42rem,calc(100vw-1rem))] flex-col gap-0 p-0" close side="right">
          <MetronicSheetHeader className="shrink-0 border-b border-border px-5 py-4 pe-12">
            <MetronicSheetTitle>File Manager help</MetronicSheetTitle>
            <MetronicSheetDescription>Answers for sharing files and preparing bounded ZIP downloads.</MetronicSheetDescription>
          </MetronicSheetHeader>
          <MetronicSheetBody className="foundation-scroll-area min-h-0 flex-1 overflow-y-auto px-5 py-4">
            <MetronicFaq items={[...helpItems]} variant="plain" />
          </MetronicSheetBody>
          <MetronicSheetFooter className="shrink-0 border-t border-border px-5 py-4">
            <MetronicButton size="sm" type="button" variant="outline" onClick={() => setHelpOpen(false)}>Close</MetronicButton>
          </MetronicSheetFooter>
        </MetronicSheetContent>
      </MetronicSheet>
      <FileManagerOperationDialogs operations={operations} />
      <FileManagerPreviewDialog
        item={previewItem}
        sessionIdentity={sessionIdentity}
        onClose={() => setPreviewItem(null)}
        onDownload={onDownload}
        onPreview={onPreview}
      />
    </section>
  );
}

function FileManagerFolderVisibilityButton({
  className,
  mode,
  onClick
}: {
  className?: string;
  mode: "hide" | "show";
  onClick: () => void;
}) {
  const label = mode === "hide" ? "Hide folders" : "Show folders";
  const Icon = mode === "hide" ? PanelLeftClose : PanelLeftOpen;
  return (
    <MetronicTooltip>
      <MetronicTooltipTrigger asChild>
        <MetronicButton aria-label={label} className={className} mode="icon" size="sm" type="button" variant="outline" onClick={onClick}>
          <Icon aria-hidden="true" />
        </MetronicButton>
      </MetronicTooltipTrigger>
      <MetronicTooltipContent>{label}</MetronicTooltipContent>
    </MetronicTooltip>
  );
}

function FileManagerNewFolderButton({ disabled = false, onClick }: { disabled?: boolean; onClick: () => void }) {
  return (
    <MetronicTooltip>
      <MetronicTooltipTrigger asChild>
        <MetronicButton
          aria-label="New folder"
          data-foundation-action="add"
          data-foundation-action-priority="neutral"
          disabled={disabled}
          size="sm"
          type="button"
          variant="outline"
          onClick={onClick}
        >
          <FolderPlus aria-hidden="true" />
          New
        </MetronicButton>
      </MetronicTooltipTrigger>
      <MetronicTooltipContent>Create a new folder</MetronicTooltipContent>
    </MetronicTooltip>
  );
}

function FileManagerFoldersToolbar({
  canCollapse,
  canExpand,
  expandUnavailableLabel,
  isExpanding,
  loadedCount,
  onCancel,
  onCollapse,
  onExpand
}: {
  canCollapse: boolean;
  canExpand: boolean;
  expandUnavailableLabel: string;
  isExpanding: boolean;
  loadedCount: number;
  onCancel: () => void;
  onCollapse: () => void;
  onExpand: () => void;
}) {
  if (isExpanding) {
    return (
      <div className="flex items-center gap-2" aria-label="Folder expansion progress">
        <span aria-live="polite" className="text-xs text-muted-foreground">
          Expanding folders…{loadedCount > 0 ? ` ${loadedCount} loaded` : ""}
        </span>
        <MetronicButton size="sm" type="button" variant="outline" onClick={onCancel}>Cancel</MetronicButton>
      </div>
    );
  }
  return (
    <div className="flex items-center gap-1" aria-label="Folder navigation controls">
      <MetronicTooltip>
        <MetronicTooltipTrigger asChild>
          <span aria-label={!canCollapse ? "Collapse folders unavailable: all loaded folders are already collapsed" : undefined} className="inline-flex" tabIndex={!canCollapse ? 0 : undefined}>
            <MetronicButton aria-label="Collapse folders" disabled={!canCollapse} mode="icon" size="sm" type="button" variant="outline" onClick={onCollapse}>
              <ChevronsUp aria-hidden="true" />
            </MetronicButton>
          </span>
        </MetronicTooltipTrigger>
        <MetronicTooltipContent>{canCollapse ? "Collapse folders" : "All loaded folders are already collapsed"}</MetronicTooltipContent>
      </MetronicTooltip>
      <MetronicTooltip>
        <MetronicTooltipTrigger asChild>
          <span aria-label={!canExpand ? expandUnavailableLabel : undefined} className="inline-flex" tabIndex={!canExpand ? 0 : undefined}>
            <MetronicButton aria-label="Expand all folders" disabled={!canExpand} mode="icon" size="sm" type="button" variant="outline" onClick={onExpand}>
              <ChevronsDown aria-hidden="true" />
            </MetronicButton>
          </span>
        </MetronicTooltipTrigger>
        <MetronicTooltipContent>{canExpand ? "Expand all folders" : expandUnavailableLabel.replace("Expand folders unavailable: ", "")}</MetronicTooltipContent>
      </MetronicTooltip>
    </div>
  );
}

function GridContent({
  context,
  contentError,
  contentItems,
  contentTotalCount,
  contentState,
  effectiveQuery,
  onActivateFolder,
  onClearQuery,
  onDownload,
  onDownloadFolderArchive,
  onPreview,
  onQueryChange,
  onRefresh,
  operations,
  queryFilters,
  selection,
  toolbarActions,
  toolbarUtilities
}: {
  context: ReactNode;
  contentError?: ReactNode;
  contentItems: readonly MetronicFileManagerItem[];
  contentTotalCount: number;
  contentState: MetronicExplorerRightPaneState;
  effectiveQuery: MetronicFileManagerQuery;
  onActivateFolder: (id: string) => void;
  onClearQuery: () => void;
  onDownload?: (item: MetronicFileManagerItem) => void;
  onDownloadFolderArchive?: (item: MetronicFileManagerItem) => void;
  onPreview?: (item: MetronicFileManagerItem) => void;
  onQueryChange: (query: Partial<MetronicFileManagerQuery>, resetPage?: boolean) => void;
  onRefresh?: () => void;
  operations: MetronicFileManagerOperationController;
  queryFilters: ReactNode;
  selection: MetronicFileManagerInteractionController;
  toolbarActions: ReactNode;
  toolbarUtilities: ReactNode;
}) {
  const dateTime = useFoundationMetronicDateTime();
  const hasFilters = Boolean(effectiveQuery.search || effectiveQuery.datePreset || effectiveQuery.customDateFrom || effectiveQuery.customDateTo || effectiveQuery.scope === "recursive");
  return (
    <>
      <div className="flex min-h-16 flex-wrap items-center justify-between gap-3 border-b border-border px-5 py-4" data-slot="file-manager-grid-toolbar">
        <div className="flex min-w-0 flex-auto flex-wrap items-center gap-3">
          <MetronicSearchInput
            className="max-w-72"
            label={effectiveQuery.scope === "recursive" ? "Search current folder and subfolders" : "Search current folder"}
            placeholder="Search"
            value={effectiveQuery.search}
            variant="sm"
            onChange={(event) => onQueryChange({ search: event.target.value })}
          />
          {queryFilters}
        </div>
        <div className="flex shrink-0 flex-wrap items-center justify-end gap-2">
          {toolbarActions}
          <div className="flex shrink-0 items-center gap-2" data-slot="file-manager-grid-sort">
            <span aria-hidden="true" className="text-sm font-medium">Sort</span>
            <MetronicSelectField
              className="min-w-32 gap-0"
              items={[{ label: "Name", value: "name" }, { label: "Uploaded", value: "uploaded" }, { label: "Type", value: "type" }, { label: "Size", value: "size" }]}
              label="Sort"
              labelClassName="sr-only"
              size="sm"
              value={effectiveQuery.sortField}
              onValueChange={(value) => onQueryChange({ sortField: value as MetronicFileManagerSortField })}
            />
          </div>
          <MetronicTooltip>
            <MetronicTooltipTrigger asChild>
              <MetronicButton
                aria-label={effectiveQuery.sortDirection === "asc" ? "Ascending" : "Descending"}
                mode="icon"
                size="sm"
                type="button"
                variant="outline"
                onClick={() => onQueryChange({ sortDirection: effectiveQuery.sortDirection === "asc" ? "desc" : "asc" })}
              >
                <ArrowDownUp aria-hidden="true" />
              </MetronicButton>
            </MetronicTooltipTrigger>
            <MetronicTooltipContent>{effectiveQuery.sortDirection === "asc" ? "Ascending" : "Descending"}</MetronicTooltipContent>
          </MetronicTooltip>
          <MetronicTooltip>
            <MetronicTooltipTrigger asChild>
              <MetronicActionButton action="refresh" aria-label="Refresh files" label="Refresh" size="sm" type="button" onClick={onRefresh} />
            </MetronicTooltipTrigger>
            <MetronicTooltipContent>Refresh files</MetronicTooltipContent>
          </MetronicTooltip>
          {toolbarUtilities}
        </div>
      </div>
      {context}
      <div className="p-5">
        {contentState === "loading" ? <MetronicStateNotice kind="loading" title="Loading files">The current authorized folder is loading.</MetronicStateNotice> : null}
        {contentState === "error" ? <ContentError onRefresh={onRefresh}>{contentError}</ContentError> : null}
        {contentState === "forbidden" ? <MetronicStateNotice kind="error" title="File Manager access required">The requested folder is not available in your authorized File Manager roots.</MetronicStateNotice> : null}
        {contentState === "ready" ? (
        <>
        <MetronicEntityCardCollection
          aria-label="Files and folders"
          emptyDescription={hasFilters ? <ClearQueryButton onClick={onClearQuery} /> : "No authorized items were returned for this folder."}
          emptyTitle={hasFilters ? "No items match this search and filter" : "This folder is empty"}
          getItemKey={(item) => item.id}
          items={contentItems}
          renderItem={(item) => (
            <MetronicEntityCard
              actions={<FileManagerItemActions item={item} operations={operations} onDownload={onDownload} onDownloadFolderArchive={onDownloadFolderArchive} onOpen={item.kind === "folder" ? () => onActivateFolder(item.id) : undefined} onPreview={onPreview ? () => onPreview(item) : undefined} />}
              marker={<MetronicFileTypeIcon extension={item.extension} kind={item.kind} mimeType={item.mimeType} />}
              meta={<span className="text-xs text-muted-foreground">{formatItemSize(item)}{item.uploadedAt ? ` · ${dateTime.formatDate(item.uploadedAt, "—")}` : ""}</span>}
              contentClassName="gap-3 p-3"
              selected={selection.selectedIds.includes(item.id)}
              title={<FileManagerHighlightedName name={item.name} query={effectiveQuery.search} truncate />}
              onClick={(event) => {
                if (event.shiftKey) {
                  selection.selectRange(item.id);
                } else if (item.kind === "folder") {
                  onActivateFolder(item.id);
                } else {
                  selection.toggle(item.id);
                }
              }}
              onKeyDown={(event) => handleFileManagerCardKeyDown(event, item, onActivateFolder, selection)}
            >
              <MetronicCheckbox
                aria-label={`Select ${item.name}`}
                checked={selection.selectedIds.includes(item.id)}
                size="sm"
                onClick={(event) => {
                  event.stopPropagation();
                  if (event.shiftKey) {
                    selection.selectRange(item.id);
                  } else {
                    selection.toggle(item.id);
                  }
                }}
              />
            </MetronicEntityCard>
          )}
          className="gap-3 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4"
        />
        <FileManagerGridPagination
          isLoading={false}
          pageIndex={effectiveQuery.pageIndex}
          pageSize={effectiveQuery.pageSize}
          totalCount={contentTotalCount}
          visibleItemCount={contentItems.length}
          onPageChange={(pageIndex) => onQueryChange({ pageIndex }, false)}
        />
        </>
        ) : null}
      </div>
    </>
  );
}

function FileManagerUploadedDate({ uploadedAt }: { uploadedAt?: string | null }) {
  const dateTime = useFoundationMetronicDateTime();
  if (!uploadedAt) return <>—</>;

  return (
    <MetronicTooltip>
      <MetronicTooltipTrigger asChild>
        <span className="inline-flex cursor-help rounded-sm focus:outline-none focus:ring-2 focus:ring-ring" tabIndex={0}>
          {dateTime.formatDate(uploadedAt, "—")}
        </span>
      </MetronicTooltipTrigger>
      <MetronicTooltipContent>{dateTime.formatDateTime(uploadedAt, "—")}</MetronicTooltipContent>
    </MetronicTooltip>
  );
}

function FileManagerItemName({ item, query, onActivateFolder }: { item: MetronicFileManagerItem; query: string; onActivateFolder: (id: string) => void }) {
  const content = <FileManagerHighlightedName name={item.name} query={query} />;
  return (
    <div className="flex min-w-44 items-center gap-2" aria-label={item.name}>
      <MetronicFileTypeIcon extension={item.extension} kind={item.kind} mimeType={item.mimeType} />
      {item.kind === "folder" ? <button className="min-w-0 truncate text-left hover:underline" type="button" onClick={() => onActivateFolder(item.id)}>{content}</button> : content}
    </div>
  );
}

function FileManagerHighlightedName({ name, query, truncate = false }: { name: string; query: string; truncate?: boolean }) {
  const normalizedQuery = query.trim();
  const matchIndex = normalizedQuery ? name.toLocaleLowerCase().indexOf(normalizedQuery.toLocaleLowerCase()) : -1;
  const displayName = truncate ? truncateFileManagerName(name) : name;
  const visibleLength = displayName.endsWith("…") ? displayName.length - 1 : displayName.length;
  const displayMatchIndex = matchIndex < 0 || matchIndex + normalizedQuery.length > visibleLength ? -1 : matchIndex;
  const content = (
    <span aria-label={name} className={truncate ? "inline-block max-w-full cursor-help truncate" : "min-w-0 truncate"} tabIndex={truncate ? 0 : undefined}>
      {displayMatchIndex < 0 ? displayName : <>{displayName.slice(0, displayMatchIndex)}<mark className="rounded-sm bg-primary/15 px-px text-inherit">{displayName.slice(displayMatchIndex, displayMatchIndex + normalizedQuery.length)}</mark>{displayName.slice(displayMatchIndex + normalizedQuery.length)}</>}
    </span>
  );

  if (!truncate) return content;

  return (
    <MetronicTooltip>
      <MetronicTooltipTrigger asChild>{content}</MetronicTooltipTrigger>
      <MetronicTooltipContent className="max-w-80 break-words">{name}</MetronicTooltipContent>
    </MetronicTooltip>
  );
}

function FileManagerItemActions({
  item,
  onDownload,
  onDownloadFolderArchive,
  onOpen,
  onPreview,
  operations
}: {
  item: MetronicFileManagerItem;
  onDownload?: (item: MetronicFileManagerItem) => void;
  onDownloadFolderArchive?: (item: MetronicFileManagerItem) => void;
  onOpen?: () => void;
  onPreview?: () => void;
  operations: MetronicFileManagerOperationController;
}) {
  const standardItems: MetronicEntityActionMenuItem[] = [
    ...(onOpen ? [{ id: "open-folder", icon: FolderOpen, label: "Open folder", onSelect: onOpen }] : []),
    ...(item.kind === "folder" && item.isArchiveDownloadable && onDownloadFolderArchive
      ? [{ id: "download-zip", icon: Download, label: "Download ZIP", onSelect: () => onDownloadFolderArchive(item) }]
      : []),
    ...(item.kind === "file" && item.isPreviewable && onPreview ? [{ id: "preview", icon: Eye, label: "Preview", onSelect: onPreview }] : []),
    ...(item.kind === "file" && item.isDownloadable && onDownload ? [{ id: "download", icon: Download, label: "Download", onSelect: () => onDownload(item) }] : []),
    ...(operations.can(item.id, "rename") ? [{ id: "rename", icon: Pencil, label: "Rename", onSelect: () => operations.requestRename(item.id, item.name) }] : []),
    ...(operations.can(item.id, "copy") ? [{ id: "copy", icon: Copy, label: "Copy", onSelect: () => operations.copyOnly(item.id) }] : []),
    ...(operations.can(item.id, "move") ? [{ id: "cut", icon: Scissors, label: "Cut", onSelect: () => operations.cutOnly(item.id) }] : [])
  ];
  const items: MetronicEntityActionMenuItem[] = operations.can(item.id, "delete")
    ? [
        ...standardItems,
        ...(standardItems.length ? [{ id: "delete-separator", type: "separator" as const }] : []),
        { id: "delete", icon: Trash2, label: operations.deleteActionLabel, destructive: true, onSelect: () => operations.requestDelete([item.id]) }
      ]
    : standardItems;

  if (!items.length) return <>—</>;
  const triggerLabel = `Open actions for ${item.name}`;
  return (
    <span onClick={(event) => event.stopPropagation()}>
      <MetronicEntityActionMenu
        items={items}
        title={item.name}
        titleSeparator
        trigger={(
          <MetronicButton
            aria-label={triggerLabel}
            data-action-menu-orientation="vertical"
            mode="icon"
            size="sm"
            type="button"
            variant="ghost"
          >
            <MoreVertical
              aria-hidden="true"
              data-slot="file-manager-action-menu-trigger-icon"
              data-orientation="vertical"
            />
          </MetronicButton>
        )}
        triggerLabel={triggerLabel}
      />
    </span>
  );
}

function FileManagerBulkToolbar({
  canDownloadSelectionArchive,
  isArchiveDownloadPending,
  maxArchiveSelectionCount,
  operations,
  selection,
  onDownloadSelectionArchive
}: {
  canDownloadSelectionArchive: boolean;
  isArchiveDownloadPending: boolean;
  maxArchiveSelectionCount?: number;
  operations: MetronicFileManagerOperationController;
  selection: MetronicFileManagerInteractionController;
  onDownloadSelectionArchive?: (selectedIds: readonly string[]) => void;
}) {
  const selectedIds = selection.selectedIds;
  const canCopy = selectedIds.length > 0 && selectedIds.every((id) => operations.can(id, "copy"));
  const canCut = selectedIds.length > 0 && selectedIds.every((id) => operations.can(id, "move"));
  const canDelete = selectedIds.length > 0 && (!operations.isRecycleLimitedToOne || selectedIds.length === 1) && selectedIds.every((id) => operations.can(id, "delete"));
  const archiveSelectionLimit = typeof maxArchiveSelectionCount === "number" &&
    Number.isInteger(maxArchiveSelectionCount) && maxArchiveSelectionCount > 0
    ? maxArchiveSelectionCount
    : null;
  const archiveSelectionLimitExceeded = archiveSelectionLimit !== null && selectedIds.length > archiveSelectionLimit;
  return (
    <div className="flex flex-wrap items-center gap-2" data-slot="file-manager-selected-items-toolbar">
      {selectedIds.length ? <p className="mr-1 whitespace-nowrap text-sm text-muted-foreground">{selectedIds.length} selected</p> : null}
      {canCopy ? <MetronicButton disabled={operations.isPending} size="sm" type="button" variant="outline" onClick={operations.copySelected}>Copy</MetronicButton> : null}
      {canCut ? <MetronicButton disabled={operations.isPending} size="sm" type="button" variant="outline" onClick={operations.cutSelected}>Cut</MetronicButton> : null}
      {canDownloadSelectionArchive && onDownloadSelectionArchive ? (
        <MetronicTooltip>
          <MetronicTooltipTrigger asChild>
            <span className="inline-flex" tabIndex={!selectedIds.length || archiveSelectionLimitExceeded ? 0 : undefined}>
              <MetronicButton
                disabled={!selectedIds.length || archiveSelectionLimitExceeded || isArchiveDownloadPending}
                size="sm"
                type="button"
                variant="outline"
                onClick={() => onDownloadSelectionArchive(selectedIds)}
              >
                <Download aria-hidden="true" />
                {isArchiveDownloadPending ? "Preparing ZIP…" : "Download ZIP"}
              </MetronicButton>
            </span>
          </MetronicTooltipTrigger>
          <MetronicTooltipContent>
            {!selectedIds.length
              ? "Select one or more files or folders to download as a ZIP"
              : archiveSelectionLimitExceeded
                ? `A maximum of ${archiveSelectionLimit} ${archiveSelectionLimit === 1 ? "item" : "items"} can be selected for one ZIP`
                : "Download the selected files and folders as a ZIP"}
          </MetronicTooltipContent>
        </MetronicTooltip>
      ) : null}
      {canDelete ? <MetronicButton disabled={operations.isPending} size="sm" type="button" variant="outline" onClick={() => operations.requestDelete(selectedIds)}>{operations.deleteActionLabel}</MetronicButton> : null}
      {!selectedIds.length ? <>
        <MetronicTooltip>
          <MetronicTooltipTrigger asChild>
            <MetronicButton aria-label="Select all items on this page" disabled={operations.isPending || !selection.authorizedResourceIds.length} size="sm" type="button" variant="outline" onClick={selection.selectAll}>Select all</MetronicButton>
          </MetronicTooltipTrigger>
          <MetronicTooltipContent>Select all items on this page</MetronicTooltipContent>
        </MetronicTooltip>
        <MetronicTooltip>
          <MetronicTooltipTrigger asChild>
            <MetronicButton aria-label="Invert selection on this page" disabled={operations.isPending || !selection.authorizedResourceIds.length} size="sm" type="button" variant="outline" onClick={selection.invertSelection}>Invert selection</MetronicButton>
          </MetronicTooltipTrigger>
          <MetronicTooltipContent>Invert selection on this page</MetronicTooltipContent>
        </MetronicTooltip>
      </> : null}
      {selectedIds.length ? <MetronicButton disabled={operations.isPending} size="sm" type="button" variant="outline" onClick={selection.selectNone}>Clear selection</MetronicButton> : null}
    </div>
  );
}

function FileManagerGridPagination({
  isLoading,
  onPageChange,
  pageIndex,
  pageSize,
  totalCount,
  visibleItemCount
}: {
  isLoading: boolean;
  onPageChange: (pageIndex: number) => void;
  pageIndex: number;
  pageSize: number;
  totalCount: number;
  visibleItemCount: number;
}) {
  const pageCount = Math.max(1, Math.ceil(totalCount / Math.max(1, pageSize)));
  if (pageCount <= 1) return null;

  const currentPageIndex = Math.min(Math.max(0, pageIndex), pageCount - 1);
  const canPrevious = currentPageIndex > 0 && !isLoading;
  const canNext = currentPageIndex < pageCount - 1 && !isLoading;
  const startItem = totalCount === 0 ? 0 : currentPageIndex * pageSize + 1;
  const endItem = Math.min(totalCount, currentPageIndex * pageSize + visibleItemCount);
  const goToPage = (nextPageIndex: number) => onPageChange(Math.min(Math.max(0, nextPageIndex), pageCount - 1));

  return (
    <nav aria-label="Grid pagination" className="mt-4 flex min-h-14 flex-wrap items-center justify-between gap-3 border-t border-border pt-3" data-slot="file-manager-grid-pagination">
      <span className="text-sm text-muted-foreground">{startItem} - {endItem} of {totalCount}</span>
      <div className="flex items-center gap-1">
        <MetronicButton aria-label="First page" disabled={!canPrevious} mode="icon" size="sm" type="button" variant="ghost" onClick={() => goToPage(0)}><ChevronsLeft aria-hidden="true" /></MetronicButton>
        <MetronicButton aria-label="Previous page" disabled={!canPrevious} mode="icon" size="sm" type="button" variant="ghost" onClick={() => goToPage(currentPageIndex - 1)}><ChevronLeft aria-hidden="true" /></MetronicButton>
        <span aria-current="page" className="min-w-20 text-center text-sm text-muted-foreground">Page {currentPageIndex + 1} of {pageCount}</span>
        <MetronicButton aria-label="Next page" disabled={!canNext} mode="icon" size="sm" type="button" variant="ghost" onClick={() => goToPage(currentPageIndex + 1)}><ChevronRight aria-hidden="true" /></MetronicButton>
        <MetronicButton aria-label="Last page" disabled={!canNext} mode="icon" size="sm" type="button" variant="ghost" onClick={() => goToPage(pageCount - 1)}><ChevronsRight aria-hidden="true" /></MetronicButton>
      </div>
    </nav>
  );
}

function withFolderTreeIcons(items: readonly MetronicTreeNode[], expandedNodeIds: readonly string[]): MetronicTreeNode[] {
  const expanded = new Set(expandedNodeIds);
  return items.map((item) => ({
    ...item,
    icon: expanded.has(item.id) ? FolderOpen : Folder,
    children: item.children ? withFolderTreeIcons(item.children, expandedNodeIds) : undefined
  }));
}

function FileManagerRecycleRecoveryPanel({
  recovery
}: {
  recovery?: MetronicFileManagerRecycleRecoveryPresentation;
}) {
  const dateTime = useFoundationMetronicDateTime();
  if (!recovery) return null;

  const activityState = recovery.activityState ?? "idle";
  const activityItems = recovery.activityItems ?? [];
  return (
    <section aria-live="polite" className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-border bg-muted/30 p-3" data-slot="file-manager-recycle-recovery">
      <div className="min-w-0 space-y-1">
        <p className="font-medium">{recovery.state === "recycled" ? "Item recycled" : "Item restored"}</p>
        {activityState === "loading" ? <p className="text-sm text-muted-foreground">Loading recent activity…</p> : null}
        {activityState === "unavailable" ? <p className="text-sm text-muted-foreground">Recent activity is not available for this item.</p> : null}
        {activityState === "ready" ? (
          activityItems.length ? (
            <ul aria-label="Recent activity" className="space-y-1 text-sm text-muted-foreground">
              {activityItems.map((item, index) => <li key={`${item.action}-${item.occurredAtUtc}-${index}`}>{item.action === "recycled" ? "Recycled" : "Restored"} · {dateTime.formatDateTime(item.occurredAtUtc, "—")}</li>)}
            </ul>
          ) : <p className="text-sm text-muted-foreground">No recent activity is available for this item.</p>
        ) : null}
      </div>
      <div className="flex flex-wrap gap-2">
        {recovery.state === "recycled" && recovery.onUndo ? (
          <MetronicButton disabled={recovery.isUndoPending} type="button" variant="outline" onClick={recovery.onUndo}>
            {recovery.isUndoPending ? "Restoring…" : "Undo"}
          </MetronicButton>
        ) : null}
        {recovery.onRequestActivity ? (
          <MetronicButton disabled={activityState === "loading"} type="button" variant="outline" onClick={recovery.onRequestActivity}>
            {activityState === "loading" ? "Loading activity…" : "Recent activity"}
          </MetronicButton>
        ) : null}
      </div>
    </section>
  );
}

function FileManagerOperationDialogs({ operations }: { operations: MetronicFileManagerOperationController }) {
  const [name, setName] = useState(operations.dialog?.kind === "rename" ? operations.dialog.value : "");
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    setName(operations.dialog?.kind === "rename" ? operations.dialog.value : "");
    setError(null);
  }, [operations.dialog]);

  const submit = async () => {
    if (!isSafeMetronicFileManagerName(name)) {
      setError("Enter a valid folder or item name.");
      return;
    }
    await operations.executeDialog(name);
  };

  const dialogTitle = operations.dialog?.kind === "create-folder" ? "Create folder" : "Rename";
  const submitLabel = operations.dialog?.kind === "create-folder" ? "Create folder" : "Rename";
  return (
    <>
      <MetronicModal open={operations.dialog !== null} onOpenChange={(open) => { if (!open) operations.closeDialog(); }}>
        <MetronicModalContent close={!operations.isPending} size="sm" submitting={operations.isPending}>
          <MetronicModalHeader><MetronicModalTitle>{dialogTitle}</MetronicModalTitle></MetronicModalHeader>
          <MetronicModalBody>
            <MetronicInputField
              autoFocus
              autoComplete="off"
              disabled={operations.isPending}
              error={error ?? undefined}
              label={operations.dialog?.kind === "create-folder" ? "Folder name" : "New name"}
              value={name}
              onChange={(event) => setName(event.target.value)}
              onKeyDown={(event) => { if (event.key === "Enter") { event.preventDefault(); void submit(); } }}
            />
          </MetronicModalBody>
          <MetronicModalFooter>
            <MetronicButton disabled={operations.isPending} type="button" variant="outline" onClick={operations.closeDialog}>Cancel</MetronicButton>
            <MetronicButton disabled={operations.isPending} type="button" onClick={() => void submit()}>{submitLabel}</MetronicButton>
          </MetronicModalFooter>
        </MetronicModalContent>
      </MetronicModal>
      <MetronicCriticalConfirmationModal
        confirmLabel={operations.deleteActionLabel}
        consequence={operations.deleteActionLabel === "Remove" ? "Selected items will be permanently removed from File Manager." : "Selected items will be moved to the recycle state."}
        description={operations.deleteActionLabel === "Remove" ? "This cannot be undone." : "You can review the updated authorized folder after the request completes."}
        disabled={!operations.deleteSourceIds?.length}
        isSubmitting={operations.isPending}
        open={operations.deleteSourceIds !== null}
        title={operations.deleteSourceIds && operations.deleteSourceIds.length > 1 ? `${operations.deleteActionLabel} selected items?` : `${operations.deleteActionLabel} this item?`}
        onConfirm={() => void operations.executeDelete()}
        onOpenChange={(open) => { if (!open) operations.clearDelete(); }}
      />
    </>
  );
}

/**
 * Generic authenticated image presentation. The host supplies the request but
 * this component owns the one in-memory object URL and every revoke path.
 */
function FileManagerPreviewDialog({
  item,
  onClose,
  onDownload,
  onPreview,
  sessionIdentity
}: {
  item: MetronicFileManagerItem | null;
  onClose: () => void;
  onDownload?: (item: MetronicFileManagerItem) => void;
  onPreview?: (item: MetronicFileManagerItem, signal: AbortSignal) => Promise<Blob | null>;
  sessionIdentity?: string | null;
}) {
  const [state, setState] = useState<"loading" | "ready" | "unavailable">("loading");
  const [objectUrl, setObjectUrl] = useState<string | null>(null);
  const objectUrlRef = useRef<string | null>(null);
  const controller = useRef<AbortController | null>(null);
  const requestVersion = useRef(0);
  const lastSessionIdentity = useRef(sessionIdentity);

  const revoke = useCallback(() => {
    // Resource cleanup must run even when React ignores state updates on unmount.
    const current = objectUrlRef.current;
    objectUrlRef.current = null;
    if (current) window.URL.revokeObjectURL(current);
    setObjectUrl(null);
  }, []);

  const dismiss = useCallback(() => {
    requestVersion.current += 1;
    controller.current?.abort();
    controller.current = null;
    revoke();
    onClose();
  }, [onClose, revoke]);

  useEffect(() => {
    if (lastSessionIdentity.current !== sessionIdentity) {
      lastSessionIdentity.current = sessionIdentity;
      if (item) dismiss();
    }
  }, [dismiss, item, sessionIdentity]);

  useEffect(() => {
    if (!item || !onPreview) {
      revoke();
      return;
    }

    const version = ++requestVersion.current;
    const nextController = new AbortController();
    controller.current?.abort();
    controller.current = nextController;
    revoke();
    setState("loading");

    void onPreview(item, nextController.signal)
      .then((blob) => {
        if (nextController.signal.aborted || version !== requestVersion.current) {
          return;
        }

        if (!blob || blob.size <= 0) {
          if (controller.current === nextController) controller.current = null;
          revoke();
          setState("unavailable");
          return;
        }

        const nextUrl = window.URL.createObjectURL(blob);
        if (nextController.signal.aborted || version !== requestVersion.current) {
          window.URL.revokeObjectURL(nextUrl);
          return;
        }

        objectUrlRef.current = nextUrl;
        setObjectUrl(nextUrl);
        setState("ready");
      })
      .catch(() => {
        if (!nextController.signal.aborted && version === requestVersion.current) {
          setState("unavailable");
        }
      });

    return () => {
      nextController.abort();
      if (controller.current === nextController) controller.current = null;
      revoke();
    };
  }, [item, onPreview, revoke]);

  const handleImageError = () => {
    revoke();
    setState("unavailable");
  };

  return (
    <MetronicModal open={item !== null} onOpenChange={(open) => { if (!open) dismiss(); }}>
      <MetronicModalContent close size="lg">
        <MetronicModalHeader><MetronicModalTitle>Preview image: {item?.name ?? "image"}</MetronicModalTitle><MetronicModalDescription>Preview is shown only after a fresh authorized request.</MetronicModalDescription></MetronicModalHeader>
        <MetronicModalBody>
          {state === "loading" ? <MetronicStateNotice kind="loading" title="Loading image preview"><span aria-live="polite">Loading image preview…</span></MetronicStateNotice> : null}
          {state === "unavailable" ? <MetronicStateNotice kind="error" title="Preview unavailable"><span aria-live="polite">Preview unavailable. Download the file instead.</span></MetronicStateNotice> : null}
          {state === "ready" && objectUrl && item ? (
            <div className="flex min-h-48 max-h-[min(68vh,48rem)] items-center justify-center overflow-hidden rounded-md bg-muted p-2">
              <img alt={item.name} className="max-h-[min(64vh,44rem)] max-w-full object-contain" src={objectUrl} onError={handleImageError} />
            </div>
          ) : null}
        </MetronicModalBody>
        <MetronicModalFooter>
          <MetronicButton type="button" variant="outline" onClick={dismiss}>Close</MetronicButton>
          {item?.isDownloadable && onDownload ? <MetronicButton type="button" onClick={() => onDownload(item)}>Download</MetronicButton> : null}
        </MetronicModalFooter>
      </MetronicModalContent>
    </MetronicModal>
  );
}

function LocationBreadcrumb({ breadcrumb, onActivate }: { breadcrumb: Array<{ id: string; label: string }>; onActivate: (id: string) => void }) {
  return (
    <nav aria-label="Location" className="flex min-w-0 flex-wrap items-center gap-1 text-sm">
      <span className="font-semibold text-foreground">Location</span>
      {breadcrumb.map((segment, index) => {
        const isCurrent = index === breadcrumb.length - 1;
        const trigger = isCurrent
          ? <span className="truncate rounded-sm focus:outline-none focus:ring-2 focus:ring-ring" tabIndex={0}>{segment.label}</span>
          : <button className="truncate rounded-sm hover:underline focus:outline-none focus:ring-2 focus:ring-ring" type="button" onClick={() => onActivate(segment.id)}>{segment.label}</button>;
        return (
          <span key={segment.id} className="inline-flex min-w-0 items-center gap-1">
            <span aria-hidden="true">/</span>
            <MetronicTooltip>
              <MetronicTooltipTrigger asChild>{trigger}</MetronicTooltipTrigger>
              <MetronicTooltipContent className="max-w-80 break-words">{segment.label}</MetronicTooltipContent>
            </MetronicTooltip>
          </span>
        );
      })}
    </nav>
  );
}

function DateRangeFilter({
  customDateFrom,
  customDateTo,
  datePreset,
  onChange
}: {
  customDateFrom?: string;
  customDateTo?: string;
  datePreset?: MetronicFileManagerDatePreset;
  onChange: (filter: Pick<MetronicFileManagerQuery, "customDateFrom" | "customDateTo" | "datePreset">) => void;
}) {
  const dateTime = useFoundationMetronicDateTime();
  const [open, setOpen] = useState(false);
  const [from, setFrom] = useState(customDateFrom ?? "");
  const [to, setTo] = useState(customDateTo ?? "");
  const labels: Array<[MetronicFileManagerDatePreset, string]> = [["today", "Today"], ["yesterday", "Yesterday"], ["last-24-hours", "Last 24 hours"], ["last-7-days", "Last 7 days"], ["last-30-days", "Last 30 days"]];
  const initialMonth = useMemo(
    () => startOfCalendarMonth(parseDdMmYyyyToken(customDateFrom) ?? foundationTodayToken(dateTime.policy.timeZone)),
    [customDateFrom, dateTime.policy.timeZone]
  );
  const [visibleMonth, setVisibleMonth] = useState(initialMonth);
  const selectedFrom = parseDdMmYyyyToken(from);
  const selectedTo = parseDdMmYyyyToken(to);
  const activeLabel = datePreset
    ? labels.find(([id]) => id === datePreset)?.[1]
    : customDateFrom && customDateTo ? `${customDateFrom} – ${customDateTo}` : null;

  useEffect(() => {
    setFrom(customDateFrom ?? "");
    setTo(customDateTo ?? "");
  }, [customDateFrom, customDateTo]);

  const selectDate = (token: string) => {
    if (!selectedFrom || selectedTo) {
      setFrom(formatCalendarTokenForQuery(token));
      setTo("");
      return;
    }

    if (token < selectedFrom) {
      setFrom(formatCalendarTokenForQuery(token));
      setTo(formatCalendarTokenForQuery(selectedFrom));
      return;
    }

    setTo(formatCalendarTokenForQuery(token));
  };

  return (
    <MetronicPopover open={open} onOpenChange={(nextOpen) => {
      setOpen(nextOpen);
      if (nextOpen) {
        setFrom(customDateFrom ?? "");
        setTo(customDateTo ?? "");
        setVisibleMonth(startOfCalendarMonth(parseDdMmYyyyToken(customDateFrom) ?? foundationTodayToken(dateTime.policy.timeZone)));
      }
    }}>
      <MetronicPopoverTrigger asChild>
        <MetronicButton aria-label="Date" data-active={activeLabel ? "true" : undefined} size="sm" type="button" variant={activeLabel ? "secondary" : "outline"}>
          <CalendarDays aria-hidden="true" />
          Date
        </MetronicButton>
      </MetronicPopoverTrigger>
      <MetronicPopoverContent align="start" className="w-[min(42rem,calc(100vw-1rem))] p-0" data-slot="file-manager-date-range-picker">
        <div className="foundation-scroll-boundary overflow-x-auto p-4">
          <div className="min-w-[36rem]">
            <div className="grid grid-cols-[2rem_1fr_1fr_2rem] items-center gap-3 pb-3">
              <MetronicButton aria-label="Previous month" mode="icon" size="sm" type="button" variant="ghost" onClick={() => setVisibleMonth(addCalendarMonths(visibleMonth, -1))}>
                <ChevronLeft aria-hidden="true" />
              </MetronicButton>
              <p className="text-center text-sm font-semibold">{formatCalendarMonth(visibleMonth, dateTime.policy.locale)}</p>
              <p className="text-center text-sm font-semibold">{formatCalendarMonth(addCalendarMonths(visibleMonth, 1), dateTime.policy.locale)}</p>
              <MetronicButton aria-label="Next month" mode="icon" size="sm" type="button" variant="ghost" onClick={() => setVisibleMonth(addCalendarMonths(visibleMonth, 1))}>
                <ChevronRight aria-hidden="true" />
              </MetronicButton>
            </div>
            <div className="grid grid-cols-2 gap-5">
              <FileManagerCalendarMonth
                month={visibleMonth}
                selectedFrom={selectedFrom}
                selectedTo={selectedTo}
                today={foundationTodayToken(dateTime.policy.timeZone)}
                onSelect={selectDate}
              />
              <FileManagerCalendarMonth
                month={addCalendarMonths(visibleMonth, 1)}
                selectedFrom={selectedFrom}
                selectedTo={selectedTo}
                today={foundationTodayToken(dateTime.policy.timeZone)}
                onSelect={selectDate}
              />
            </div>
          </div>
        </div>
        <div className="flex flex-wrap items-center justify-between gap-3 border-t border-border px-4 py-3">
          <div className="flex flex-wrap gap-1.5" aria-label="Date presets">
            {labels.map(([id, presetLabel]) => (
              <MetronicButton key={id} size="sm" type="button" variant="ghost" onClick={() => {
                onChange({ customDateFrom: undefined, customDateTo: undefined, datePreset: id });
                setOpen(false);
              }}>{presetLabel}</MetronicButton>
            ))}
          </div>
          <div className="flex gap-2">
            <MetronicButton size="sm" type="button" variant="outline" onClick={() => {
              setFrom("");
              setTo("");
              onChange({ customDateFrom: undefined, customDateTo: undefined, datePreset: undefined });
              setOpen(false);
            }}>Reset</MetronicButton>
            <MetronicButton disabled={!selectedFrom || !selectedTo || selectedFrom > selectedTo} size="sm" type="button" onClick={() => {
              const nextErrors = validateCustomDateRange(from, to);
              if (Object.keys(nextErrors).length) return;
              onChange({ customDateFrom: from, customDateTo: to, datePreset: undefined });
              setOpen(false);
            }}>Apply</MetronicButton>
          </div>
        </div>
      </MetronicPopoverContent>
    </MetronicPopover>
  );
}

function FileManagerCalendarMonth({
  month,
  onSelect,
  selectedFrom,
  selectedTo,
  today
}: {
  month: string;
  onSelect: (token: string) => void;
  selectedFrom?: string | null;
  selectedTo?: string | null;
  today: string;
}) {
  const days = calendarMonthGrid(month);
  const monthPrefix = month.slice(0, 7);
  const tabStop = selectedFrom?.startsWith(monthPrefix)
    ? selectedFrom
    : today.startsWith(monthPrefix)
      ? today
      : startOfCalendarMonth(month);
  return (
    <div data-calendar-month={monthPrefix}>
      <div className="grid grid-cols-7 pb-1 text-center text-xs font-medium text-muted-foreground" aria-hidden="true">
        {['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'].map((label) => <span key={label}>{label}</span>)}
      </div>
      <div className="grid grid-cols-7 gap-y-1" role="grid" aria-label={formatCalendarMonth(month)}>
        {days.map((token) => {
          const isOutside = !token.startsWith(monthPrefix);
          const isStart = token === selectedFrom;
          const isEnd = token === selectedTo;
          const isInRange = Boolean(selectedFrom && selectedTo && token >= selectedFrom && token <= selectedTo);
          const isSelected = isStart || isEnd || isInRange;
          const rangeDescription = isStart && isEnd
            ? "selected range start and end"
            : isStart
              ? "selected range start"
              : isEnd
                ? "selected range end"
                : isInRange
                  ? "within selected range"
                  : null;
          return (
            <div aria-selected={isSelected} className="grid place-items-center" key={token} role="gridcell">
              <button
                aria-label={`${formatCalendarDayLabel(token)}${rangeDescription ? `, ${rangeDescription}` : ""}`}
                aria-pressed={isSelected}
                className={cn(
                  "inline-flex size-8 items-center justify-center rounded-md text-xs outline-none transition hover:bg-accent focus-visible:ring-2 focus-visible:ring-ring",
                  isOutside && "text-muted-foreground/55",
                  isInRange && "bg-primary/10 text-foreground",
                  (isStart || isEnd) && "bg-primary text-primary-foreground hover:bg-primary",
                  token === today && !isStart && !isEnd && "font-semibold text-primary"
                )}
                data-date={token}
                tabIndex={token === tabStop ? 0 : -1}
                type="button"
                onClick={() => onSelect(token)}
                onKeyDown={(event) => {
                  const delta = event.key === "ArrowLeft"
                    ? -1
                    : event.key === "ArrowRight"
                      ? 1
                      : event.key === "ArrowUp"
                        ? -7
                        : event.key === "ArrowDown"
                          ? 7
                          : 0;
                  if (!delta) return;
                  event.preventDefault();
                  const targetToken = addCalendarDays(token, delta);
                  const picker = event.currentTarget.closest('[data-slot="file-manager-date-range-picker"]');
                  picker?.querySelector<HTMLButtonElement>(`button[data-date="${targetToken}"]`)?.focus();
                }}
              >
                {Number(token.slice(8, 10))}
              </button>
            </div>
          );
        })}
      </div>
    </div>
  );
}

function ClearQueryButton({ onClick }: { onClick: () => void }) {
  return <MetronicButton size="sm" type="button" variant="outline" onClick={onClick}>Clear query</MetronicButton>;
}

function ContentError({ children, onRefresh }: { children?: ReactNode; onRefresh?: () => void }) {
  return <span className="flex flex-wrap items-center gap-3">{children ?? "The folder contents could not be loaded."}<MetronicButton size="sm" type="button" variant="outline" onClick={onRefresh}>Refresh</MetronicButton></span>;
}

function ContentForbidden({ onRefresh }: { onRefresh?: () => void }) {
  return <MetronicStateNotice kind="error" title="File Manager access required">The requested folder is not available in your authorized File Manager roots.<span className="mt-3 block"><MetronicButton size="sm" type="button" variant="outline" onClick={onRefresh}>Refresh</MetronicButton></span></MetronicStateNotice>;
}

function foundationTodayToken(timeZone?: string) {
  try {
    const parts = Object.fromEntries(new Intl.DateTimeFormat("en-CA", {
      day: "2-digit",
      month: "2-digit",
      timeZone,
      year: "numeric"
    }).formatToParts(new Date()).filter((part) => part.type !== "literal").map((part) => [part.type, part.value]));
    if (parts.year && parts.month && parts.day) return `${parts.year}-${parts.month}-${parts.day}`;
  } catch {
    // Invalid host policies are already rejected by the owning date-time boundary.
  }
  return formatCalendarToken(new Date());
}

function startOfCalendarMonth(token: string) {
  return `${token.slice(0, 7)}-01`;
}

function addCalendarMonths(token: string, count: number) {
  const date = calendarTokenToDate(token);
  date.setUTCMonth(date.getUTCMonth() + count, 1);
  return formatCalendarToken(date);
}

function calendarMonthGrid(month: string) {
  const first = calendarTokenToDate(startOfCalendarMonth(month));
  const mondayOffset = (first.getUTCDay() + 6) % 7;
  first.setUTCDate(first.getUTCDate() - mondayOffset);
  return Array.from({ length: 42 }, (_, index) => {
    const date = new Date(first.getTime());
    date.setUTCDate(first.getUTCDate() + index);
    return formatCalendarToken(date);
  });
}

function calendarTokenToDate(token: string) {
  const [year, month, day] = token.split("-").map(Number);
  return new Date(Date.UTC(year, month - 1, day));
}

function addCalendarDays(token: string, days: number) {
  const date = calendarTokenToDate(token);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

function formatCalendarToken(date: Date) {
  return `${date.getUTCFullYear()}-${String(date.getUTCMonth() + 1).padStart(2, "0")}-${String(date.getUTCDate()).padStart(2, "0")}`;
}

function formatCalendarTokenForQuery(token: string) {
  return `${token.slice(8, 10)}/${token.slice(5, 7)}/${token.slice(0, 4)}`;
}

function parseDdMmYyyyToken(value?: string) {
  if (!value) return null;
  const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(value.trim());
  if (!match || parseDdMmYyyy(value) === null) return null;
  return `${match[3]}-${match[2]}-${match[1]}`;
}

function formatCalendarMonth(token: string, locale?: string | string[]) {
  return new Intl.DateTimeFormat(locale, { month: "long", timeZone: "UTC", year: "numeric" }).format(calendarTokenToDate(token));
}

function formatCalendarDayLabel(token: string) {
  return new Intl.DateTimeFormat("en-GB", { day: "numeric", month: "long", timeZone: "UTC", year: "numeric" }).format(calendarTokenToDate(token));
}

function validateCustomDateRange(from: string, to: string) {
  const errors: { from?: string; to?: string } = {};
  const fromDate = parseDdMmYyyy(from);
  const toDate = parseDdMmYyyy(to);
  if (!from.trim()) errors.from = "Enter a From date.";
  else if (!fromDate) errors.from = "Enter From as DD/MM/YYYY.";
  if (!to.trim()) errors.to = "Enter a To date.";
  else if (!toDate) errors.to = "Enter To as DD/MM/YYYY.";
  if (fromDate && toDate && fromDate > toDate) errors.to = "To must not be before From.";
  return errors;
}

function parseDdMmYyyy(value: string) {
  const match = /^(\d{2})\/(\d{2})\/(\d{4})$/.exec(value.trim());
  if (!match) return null;
  const day = Number(match[1]);
  const month = Number(match[2]);
  const year = Number(match[3]);
  const date = new Date(Date.UTC(year, month - 1, day));
  return date.getUTCFullYear() === year && date.getUTCMonth() === month - 1 && date.getUTCDate() === day ? date.getTime() : null;
}

function formatItemSize(item: MetronicFileManagerItem) {
  if (item.kind === "folder") {
    return item.childCount === undefined || item.childCount === null ? "Folder" : `${item.childCount} item${item.childCount === 1 ? "" : "s"}`;
  }
  if (item.sizeBytes === undefined || item.sizeBytes === null || item.sizeBytes < 0) return "—";
  if (item.sizeBytes < 1024) return `${item.sizeBytes} B`;
  const kibibytes = item.sizeBytes / 1024;
  return `${kibibytes >= 10 ? Math.round(kibibytes) : Math.round(kibibytes * 10) / 10} KB`;
}


function truncateFileManagerName(value: string) {
  return value.length <= 28 ? value : `${value.slice(0, 27)}…`;
}

function treeHasLoadedChildren(nodes: MetronicTreeNode[], id: string): boolean {
  for (const node of nodes) {
    if (node.id === id) return getMetronicTreeChildLoadState(node) === "loaded" && Boolean(node.children?.length);
    if (treeHasLoadedChildren(node.children ?? [], id)) return true;
  }
  return false;
}

function findTreeAncestorIds(nodes: MetronicTreeNode[], targetId: string, ancestors: string[] = []): string[] {
  for (const node of nodes) {
    if (node.id === targetId) return ancestors;
    const branch = findTreeAncestorIds(node.children ?? [], targetId, [...ancestors, node.id]);
    if (branch.length || (node.children ?? []).some((child) => child.id === targetId)) return branch;
  }
  return [];
}

function handleFileManagerCardKeyDown(
  event: KeyboardEvent<HTMLDivElement>,
  item: MetronicFileManagerItem,
  onActivateFolder: (id: string) => void,
  selection: MetronicFileManagerInteractionController
) {
  if (isFileManagerInteractiveTarget(event.target)) {
    return;
  }

  if (event.key === "Enter") {
    event.preventDefault();
    if (item.kind === "folder") {
      onActivateFolder(item.id);
    } else {
      selection.toggle(item.id);
    }
  }

  if (event.key === " ") {
    event.preventDefault();
    if (event.shiftKey) {
      selection.selectRange(item.id);
    } else {
      selection.toggle(item.id);
    }
  }
}

function isFileManagerInteractiveTarget(target: EventTarget | null) {
  return target instanceof Element && Boolean(target.closest("button, a, input, select, textarea, [role='menuitem'], [role='checkbox']"));
}
