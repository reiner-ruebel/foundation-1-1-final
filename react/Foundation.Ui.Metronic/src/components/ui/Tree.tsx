import {
  createElement,
  isValidElement,
  useEffect,
  useId,
  useLayoutEffect,
  useMemo,
  useRef,
  useState,
  type ComponentPropsWithoutRef,
  type Dispatch,
  type KeyboardEvent,
  type ReactNode,
  type SetStateAction
} from "react";
import { ChevronRight, ChevronsDown, ChevronsUp, Info, Minus, MoreHorizontal, Plus, type LucideIcon } from "lucide-react";
import { cn } from "../../lib/cn";
import { MetronicBadge } from "./Badge";
import { MetronicButton } from "./Button";
import { MetronicCheckbox } from "./Checkbox";
import { MetronicEntityActionMenu, type MetronicEntityActionMenuItem } from "./ActionMenu";
import { MetronicSearchInput } from "./Input";
import { MetronicStateNotice } from "./StateNotice";
import { MetronicTooltip, MetronicTooltipContent, MetronicTooltipProvider, MetronicTooltipTrigger } from "./Tooltip";

export type MetronicTreeSelectionMode = "navigation" | "single-selection" | "multiple-selection";
export type MetronicTreeCheckboxMode = "none" | "selectable-leaves" | "all-selectable-nodes";
export type MetronicTreeCheckboxPropagation = "none" | "descendants" | "descendants-and-ancestors";
export type MetronicTreeCheckedState = boolean | "indeterminate";
export type MetronicTreeDensity = "default" | "compact";
export type MetronicTreeExpansionIndicator = "chevron" | "plus-minus";
/**
 * `loaded-empty` is deliberately distinct from `unloaded`: a controlled host
 * must explicitly say that an immediate-child request completed with no
 * children. A fulfilled request alone never makes that assertion for it.
 */
export type MetronicTreeChildLoadState = "unloaded" | "loading" | "loaded" | "loaded-empty" | "error";
export type MetronicTreeChildRequestContext = { signal: AbortSignal };

export type MetronicTreeNode = {
  actions?: MetronicEntityActionMenuItem[];
  checkboxDisabled?: boolean;
  checkboxDisabledReason?: ReactNode;
  /**
   * Explicit child state for a lazy branch. `children` remains the source of
   * truth for the descendants that have actually been supplied.
   */
  childLoadState?: MetronicTreeChildLoadState;
  children?: MetronicTreeNode[];
  count?: number | string;
  data?: unknown;
  description?: ReactNode;
  detail?: ReactNode;
  detailLabel?: string;
  disabled?: boolean;
  disabledReason?: ReactNode;
  hasChildren?: boolean;
  icon?: LucideIcon | ReactNode;
  id: string;
  label: ReactNode;
  metadata?: Record<string, unknown>;
  secondaryText?: ReactNode;
  selectable?: boolean;
  textValue?: string;
};

export type MetronicTreeVisibleNode = {
  depth: number;
  /** Which ancestor columns continue into this row, followed by this row's sibling state. */
  guideColumns: boolean[];
  hasChildren: boolean;
  isSearchMatch: boolean;
  node: MetronicTreeNode;
  parentId: string | null;
};

export type MetronicTreeKeyboardKey =
  | "ArrowDown"
  | "ArrowUp"
  | "ArrowRight"
  | "ArrowLeft"
  | "Home"
  | "End";

export type MetronicTreeKeyboardTarget = {
  action?: "expand" | "collapse";
  focusNodeId: string | null;
  nodeId?: string;
};

export type MetronicTreeScrollRect = Pick<DOMRectReadOnly, "bottom" | "top">;

export type MetronicTreeScrollElement = {
  getBoundingClientRect: () => MetronicTreeScrollRect;
};

export type MetronicTreeScrollContainer = MetronicTreeScrollElement & {
  scrollTop: number;
};

export type MetronicTreeProps = Omit<ComponentPropsWithoutRef<"div">, "onChange" | "onSelect"> & {
  activeNodeId?: string | null;
  checkboxMode?: MetronicTreeCheckboxMode;
  checkboxPropagation?: MetronicTreeCheckboxPropagation;
  compactOneLine?: boolean;
  checkedNodeIds?: string[];
  defaultActiveNodeId?: string | null;
  defaultCheckedNodeIds?: string[];
  density?: MetronicTreeDensity;
  defaultExpandedNodeIds?: string[];
  /** Optional presentation only; expansion semantics and keyboard interaction remain unchanged. */
  expansionIndicator?: MetronicTreeExpansionIndicator;
  defaultSearchQuery?: string;
  defaultSelectedNodeIds?: string[];
  emptyDescription?: ReactNode;
  emptyTitle?: string;
  errorDescription?: ReactNode;
  errorTitle?: string;
  expandedNodeIds?: string[];
  forbiddenDescription?: ReactNode;
  forbiddenTitle?: string;
  isForbidden?: boolean;
  isLoading?: boolean;
  items: MetronicTreeNode[];
  loadingDescription?: ReactNode;
  loadingTitle?: string;
  maxHeight?: number | string;
  /** Opt-in visual hierarchy guides. Existing trees retain their current presentation. */
  hierarchyGuides?: boolean;
  nodeActions?: (node: MetronicTreeNode) => MetronicEntityActionMenuItem[] | undefined;
  onActiveNodeIdChange?: (nodeId: string | null) => void;
  onCheckedNodeIdsChange?: (nodeIds: string[]) => void;
  onExpandedNodeIdsChange?: (nodeIds: string[]) => void;
  onNodeActivate?: (node: MetronicTreeNode) => void;
  /** Requests only the immediate children of an unloaded branch. */
  onRequestChildren?: (node: MetronicTreeNode, context: MetronicTreeChildRequestContext) =>
    void | readonly MetronicTreeNode[] | Promise<void | readonly MetronicTreeNode[]>;
  onSearchQueryChange?: (query: string) => void;
  onSelectedNodeIdsChange?: (nodeIds: string[]) => void;
  searchId?: string;
  searchLabel?: string;
  searchName?: string;
  searchPlaceholder?: string;
  searchQuery?: string;
  selectedNodeIds?: string[];
  selectionMode?: MetronicTreeSelectionMode;
  /**
   * Shows Expand all / Collapse all for branch shells present in `items` only.
   * These controls neither load nor imply descendants that are not supplied.
   */
  showExpansionControls?: boolean;
  showSearch?: boolean;
  treeClassName?: string;
};

export function MetronicTree({
  activeNodeId: controlledActiveNodeId,
  checkboxMode = "none",
  checkboxPropagation = "none",
  compactOneLine = false,
  checkedNodeIds: controlledCheckedNodeIds,
  className,
  defaultActiveNodeId = null,
  defaultCheckedNodeIds = [],
  density = "default",
  defaultExpandedNodeIds = [],
  expansionIndicator = "chevron",
  defaultSearchQuery = "",
  defaultSelectedNodeIds = [],
  emptyDescription = "No nodes were supplied.",
  emptyTitle = "No items",
  errorDescription,
  errorTitle = "Tree unavailable",
  expandedNodeIds: controlledExpandedNodeIds,
  forbiddenDescription = "You do not have access to this tree.",
  forbiddenTitle = "Access required",
  isForbidden = false,
  isLoading = false,
  hierarchyGuides = false,
  items,
  loadingDescription = "Tree data is loading.",
  loadingTitle = "Loading tree",
  maxHeight,
  nodeActions,
  onActiveNodeIdChange,
  onCheckedNodeIdsChange,
  onExpandedNodeIdsChange,
  onNodeActivate,
  onRequestChildren,
  onScroll,
  onSearchQueryChange,
  onSelectedNodeIdsChange,
  searchId,
  searchLabel,
  searchName,
  searchPlaceholder = "Search",
  searchQuery: controlledSearchQuery,
  selectedNodeIds: controlledSelectedNodeIds,
  selectionMode = "navigation",
  showExpansionControls = false,
  showSearch = false,
  treeClassName,
  ...props
}: MetronicTreeProps) {
  const generatedId = useId();
  const treeId = props.id ?? generatedId;
  const treeRef = useRef<HTMLDivElement | null>(null);
  const isCompact = density === "compact";
  const [uncontrolledExpandedNodeIds, setUncontrolledExpandedNodeIds] = useState(defaultExpandedNodeIds);
  const [uncontrolledSelectedNodeIds, setUncontrolledSelectedNodeIds] = useState(defaultSelectedNodeIds);
  const [uncontrolledCheckedNodeIds, setUncontrolledCheckedNodeIds] = useState(defaultCheckedNodeIds);
  const [uncontrolledActiveNodeId, setUncontrolledActiveNodeId] = useState(defaultActiveNodeId);
  const [uncontrolledSearchQuery, setUncontrolledSearchQuery] = useState(defaultSearchQuery);
  // The supplied node is always authoritative for loaded / loaded-empty.
  // Local state is retained only while a request is in flight or after it has
  // failed so hosts do not have to duplicate transport concerns in tree data.
  const [requestedChildStateById, setRequestedChildStateById] = useState<Record<string, "loading" | "error">>({});
  const childRequestById = useRef(new Map<string, { controller: AbortController; promise: Promise<void | readonly MetronicTreeNode[]> }>());
  // Promise callbacks can settle after the controlled host has supplied a new
  // tree, so consult the current input before deciding whether expansion is
  // still a truthful assertion.
  const itemsRef = useRef(items);
  itemsRef.current = items;
  const expandedNodeIds = controlledExpandedNodeIds ?? uncontrolledExpandedNodeIds;
  const selectedNodeIds = controlledSelectedNodeIds ?? uncontrolledSelectedNodeIds;
  const checkedNodeIds = controlledCheckedNodeIds ?? uncontrolledCheckedNodeIds;
  const activeNodeId = controlledActiveNodeId ?? uncontrolledActiveNodeId;
  const searchQuery = controlledSearchQuery ?? uncontrolledSearchQuery;
  const visibleNodes = useMemo(
    () => getMetronicTreeVisibleNodes(items, { expandedNodeIds, searchQuery }),
    [expandedNodeIds, items, searchQuery]
  );
  const checkedStateById = useMemo(
    () => getMetronicTreeCheckedState(items, checkedNodeIds, checkboxMode),
    [checkboxMode, checkedNodeIds, items]
  );
  const activeVisibleNode = visibleNodes.find((item) => item.node.id === activeNodeId);
  const selectedNodeIdSet = useMemo(() => new Set(selectedNodeIds), [selectedNodeIds]);
  const searchText = normalizeSearchQuery(searchQuery);
  const branchNodeIds = useMemo(() => getMetronicTreeBranchNodeIds(items), [items]);
  const [hoveredLabelNodeId, setHoveredLabelNodeId] = useState<string | null>(null);
  const [scrollDismissedLabelNodeId, setScrollDismissedLabelNodeId] = useState<string | null>(null);
  const [treeContainsFocus, setTreeContainsFocus] = useState(false);

  useEffect(
    () => () => {
      childRequestById.current.forEach(({ controller }) => controller.abort());
      childRequestById.current.clear();
    },
    []
  );

  const setExpandedNodes = createControllableArraySetter(
    expandedNodeIds,
    controlledExpandedNodeIds,
    setUncontrolledExpandedNodeIds,
    onExpandedNodeIdsChange
  );
  const setSelectedNodes = createControllableArraySetter(
    selectedNodeIds,
    controlledSelectedNodeIds,
    setUncontrolledSelectedNodeIds,
    onSelectedNodeIdsChange
  );
  const setCheckedNodes = createControllableArraySetter(
    checkedNodeIds,
    controlledCheckedNodeIds,
    setUncontrolledCheckedNodeIds,
    onCheckedNodeIdsChange
  );

  function setActiveNode(nodeId: string | null) {
    if (controlledActiveNodeId === undefined) {
      setUncontrolledActiveNodeId(nodeId);
    }

    onActiveNodeIdChange?.(nodeId);
  }

  function scrollNodeIntoView(nodeId: string | null) {
    if (!nodeId || !treeRef.current) {
      return;
    }

    const activeElement = document.getElementById(getTreeItemDomId(treeId, nodeId));
    if (!activeElement || !treeRef.current.contains(activeElement)) {
      return;
    }

    scrollMetronicTreeItemIntoView(treeRef.current, activeElement);
  }

  useEffect(() => {
    if (!visibleNodes.length) {
      setActiveNode(null);
      return;
    }

    if (!activeNodeId || !visibleNodes.some((item) => item.node.id === activeNodeId)) {
      setActiveNode(visibleNodes[0].node.id);
    }
  }, [activeNodeId, visibleNodes]);

  useLayoutEffect(() => {
    scrollNodeIntoView(activeNodeId);
  }, [activeNodeId, treeId, visibleNodes]);

  function setSearchQuery(query: string) {
    if (controlledSearchQuery === undefined) {
      setUncontrolledSearchQuery(query);
    }

    onSearchQueryChange?.(query);
  }

  function toggleExpanded(nodeId: string) {
    setExpandedNodes((current) => toggleArrayValue(current, nodeId));
  }

  function getChildLoadState(node: MetronicTreeNode): MetronicTreeChildLoadState {
    const supplied = getMetronicTreeChildLoadState(node);
    const requested = requestedChildStateById[node.id];

    // A replacement request must truthfully take precedence over stale
    // controlled error data. Completion still depends on the host replacing
    // that data with an explicit loaded / loaded-empty state.
    if (requested === "loading") {
      return "loading";
    }

    if (supplied === "unloaded") {
      return requested ?? "unloaded";
    }

    return supplied;
  }

  function requestChildren(node: MetronicTreeNode) {
    if (!onRequestChildren || getChildLoadState(node) === "loading") {
      return false;
    }

    const existing = childRequestById.current.get(node.id);
    if (existing) {
      return false;
    }

    setRequestedChildStateById((current) => ({ ...current, [node.id]: "loading" }));
    const controller = new AbortController();
    const request = Promise.resolve().then(() => onRequestChildren(node, { signal: controller.signal }));
    childRequestById.current.set(node.id, { controller, promise: request });
    void request.then(
      () => {
        if (!controller.signal.aborted) {
          // A controlled host must supply loaded / loaded-empty children. Do
          // not turn a resolved promise into an invented loaded branch.
          setRequestedChildStateById((current) => {
            const { [node.id]: _ignored, ...remaining } = current;
            return remaining;
          });

          const currentNode = findMetronicTreeNode(itemsRef.current, node.id);
          // An unresolved controlled node cannot remain visually or
          // semantically expanded after its request settles. A host must
          // explicitly replace it with loaded data before this branch can
          // retain expansion.
          if (!currentNode || !isMetronicTreeChildLoadResolved(getMetronicTreeChildLoadState(currentNode))) {
            setExpandedNodes((current) => current.filter((id) => id !== node.id));
          }
        }
      },
      () => {
        if (!controller.signal.aborted) {
          setRequestedChildStateById((current) => ({ ...current, [node.id]: "error" }));
        }
      }
    ).finally(() => childRequestById.current.delete(node.id));
    return true;
  }

  function expandNode(node: MetronicTreeNode) {
    setActiveNode(node.id);
    const childLoadState = getChildLoadState(node);
    if (childLoadState === "unloaded" || childLoadState === "error") {
      if (!requestChildren(node)) {
        return;
      }
    }

    setExpandedNodes((current) => addArrayValue(current, node.id));
  }

  function activateNode(node: MetronicTreeNode) {
    if (node.disabled) {
      return;
    }

    setActiveNode(node.id);

    if (selectionMode === "single-selection" && isMetronicTreeNodeSelectable(node)) {
      setSelectedNodes([node.id]);
      return;
    }

    if (selectionMode === "multiple-selection" && isMetronicTreeNodeSelectable(node)) {
      setSelectedNodes((current) => toggleArrayValue(current, node.id));
      return;
    }

    onNodeActivate?.(node);
  }

  function toggleChecked(node: MetronicTreeNode) {
    if (!isMetronicTreeNodeCheckboxInteractive(node, checkboxMode, checkboxPropagation)) {
      return;
    }

    setCheckedNodes((current) =>
      getNextMetronicTreeCheckedNodeIds(items, node.id, current, checkboxMode, checkboxPropagation)
    );
  }

  function handleNodeClick(node: MetronicTreeNode, isCheckboxInteractive: boolean) {
    if (isCompact && checkboxMode !== "none" && isCheckboxInteractive) {
      setActiveNode(node.id);
      toggleChecked(node);
      return;
    }

    activateNode(node);
  }

  function handleKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    if (!activeVisibleNode) {
      return;
    }

    if (isMetronicTreeKeyboardKey(event.key)) {
      event.preventDefault();
      const target = getMetronicTreeKeyboardTarget(visibleNodes, activeVisibleNode.node.id, event.key, expandedNodeIds);

      if (target.action === "expand" && target.nodeId) {
        const targetNode = visibleNodes.find((item) => item.node.id === target.nodeId)?.node;
        if (targetNode) {
          expandNode(targetNode);
        }
      }

      if (target.action === "collapse" && target.nodeId) {
        setExpandedNodes((current) => current.filter((id) => id !== target.nodeId));
      }

      if (target.focusNodeId) {
        setActiveNode(target.focusNodeId);
      }

      return;
    }

    if (event.key === "Enter") {
      event.preventDefault();
      scrollNodeIntoView(activeVisibleNode.node.id);
      activateNode(activeVisibleNode.node);
      return;
    }

    if (event.key === " ") {
      event.preventDefault();
      scrollNodeIntoView(activeVisibleNode.node.id);
      if (checkboxMode !== "none") {
        toggleChecked(activeVisibleNode.node);
      } else {
        activateNode(activeVisibleNode.node);
      }
    }
  }

  const stateNotice = getStateNotice({
    emptyDescription,
    emptyTitle,
    errorDescription,
    errorTitle,
    forbiddenDescription,
    forbiddenTitle,
    isForbidden,
    isLoading,
    items,
    loadingDescription,
    loadingTitle,
    visibleNodes
  });

  return (
    <MetronicTooltipProvider>
    <div className={cn("grid min-w-0", isCompact ? "gap-2" : "gap-3", className)} data-density={density} data-hierarchy-guides={hierarchyGuides || undefined} data-slot="tree-root">
      {showSearch || showExpansionControls ? (
        <MetronicTooltipProvider>
          <div className="flex min-w-0 flex-wrap items-end gap-2" data-slot="tree-toolbar">
            {showSearch ? (
              <MetronicSearchInput
                className="min-w-44 flex-1 basis-64"
                data-slot="tree-search"
                disabled={isForbidden}
                id={searchId}
                label={searchLabel ?? searchPlaceholder}
                name={searchName}
                placeholder={searchPlaceholder}
                variant={isCompact ? "sm" : "md"}
                value={searchQuery}
                onChange={(event) => setSearchQuery(event.target.value)}
              />
            ) : null}
            {showExpansionControls ? (
              <div className="flex shrink-0 items-center gap-1" data-slot="tree-expansion-controls">
                <MetronicTooltip>
                  <MetronicTooltipTrigger asChild>
                    <MetronicButton aria-label="Collapse all" disabled={isForbidden || !branchNodeIds.length} mode="icon" size="sm" type="button" variant="outline" onClick={() => setExpandedNodes([])}>
                      <ChevronsUp aria-hidden="true" />
                    </MetronicButton>
                  </MetronicTooltipTrigger>
                  <MetronicTooltipContent>Collapse all</MetronicTooltipContent>
                </MetronicTooltip>
                <MetronicTooltip>
                  <MetronicTooltipTrigger asChild>
                    <MetronicButton aria-label="Expand all" disabled={isForbidden || !branchNodeIds.length} mode="icon" size="sm" type="button" variant="outline" onClick={() => setExpandedNodes(branchNodeIds)}>
                      <ChevronsDown aria-hidden="true" />
                    </MetronicButton>
                  </MetronicTooltipTrigger>
                  <MetronicTooltipContent>Expand all</MetronicTooltipContent>
                </MetronicTooltip>
              </div>
            ) : null}
          </div>
        </MetronicTooltipProvider>
      ) : null}

      {stateNotice ?? (
        <div
          aria-activedescendant={activeNodeId ? getTreeItemDomId(treeId, activeNodeId) : undefined}
          className={cn(
            "kt-scrollable grid auto-rows-max content-start overflow-auto border border-border bg-background",
            isCompact ? "gap-0.5 rounded-md p-1" : "gap-1 rounded-lg p-2",
            treeClassName
          )}
          data-density={density}
          data-slot="tree"
          role="tree"
          ref={treeRef}
          style={{ maxHeight }}
          tabIndex={0}
          onBlurCapture={(event) => {
            if (!event.currentTarget.contains(event.relatedTarget as Node | null)) {
              setTreeContainsFocus(false);
              setScrollDismissedLabelNodeId(null);
            }
          }}
          onFocusCapture={() => {
            setTreeContainsFocus(true);
            setScrollDismissedLabelNodeId(null);
          }}
          onKeyDown={handleKeyDown}
          {...props}
          id={treeId}
          onScroll={(event) => {
            setHoveredLabelNodeId(null);
            setScrollDismissedLabelNodeId(activeNodeId ?? null);
            onScroll?.(event);
          }}
        >
          {visibleNodes.map((visibleNode) => {
            const node = visibleNode.node;
            const checkboxState = checkedStateById.get(node.id) ?? false;
            const actions = nodeActions?.(node) ?? node.actions;
            const isActive = node.id === activeNodeId;
            const isSelected = selectedNodeIdSet.has(node.id);
            const isCheckboxInteractive = isMetronicTreeNodeCheckboxInteractive(node, checkboxMode, checkboxPropagation);
            const isCheckboxVisible = checkboxMode !== "none";
            const isChecked = checkboxState === true;
            const isIndeterminate = checkboxState === "indeterminate";
            const hasPersistentSelectionState = isSelected || isChecked || isIndeterminate;
            const isPointerSelectable = !node.disabled && (
              selectionMode === "navigation" || (isMetronicTreeNodeSelectable(node) && !isCheckboxInteractive)
            );
            const reason = node.disabledReason ?? node.checkboxDisabledReason;
            const childLoadState = getChildLoadState(node);
            const isExpanded = isTreeNodeAriaExpanded(node, expandedNodeIds, searchText, childLoadState, Boolean(onRequestChildren));

            return (
              <div
                aria-checked={isCheckboxVisible ? toAriaCheckedState(checkboxState) : undefined}
                aria-current={selectionMode === "navigation" && isActive ? "page" : undefined}
                aria-disabled={node.disabled || undefined}
                aria-busy={childLoadState === "loading" || undefined}
                aria-expanded={visibleNode.hasChildren ? isExpanded : undefined}
                aria-level={visibleNode.depth + 1}
                aria-selected={selectionMode !== "navigation" ? isSelected : undefined}
                className={cn(
                  "group/tree-node border border-transparent outline-none transition-colors",
                  "relative",
                  isCompact ? "rounded-sm" : "rounded-md",
                  isActive && "bg-accent text-accent-foreground",
                  isSelected && "border-primary/35 bg-primary/10 text-foreground",
                  !isSelected && isChecked && "border-primary/25 bg-primary/10 text-foreground",
                  !isSelected && isIndeterminate && "border-primary/20 bg-primary/5 text-foreground",
                  isActive && hasPersistentSelectionState && "ring-2 ring-ring/35",
                  !isActive && !hasPersistentSelectionState && "hover:bg-muted/60",
                  isPointerSelectable && "cursor-pointer",
                  node.disabled && "opacity-60"
                )}
                data-active={isActive || undefined}
                data-checked-state={isCheckboxVisible ? checkboxState : undefined}
                data-depth={visibleNode.depth}
                data-child-load-state={visibleNode.hasChildren ? childLoadState : undefined}
                data-search-match={visibleNode.isSearchMatch || undefined}
                data-selected={isSelected || undefined}
                data-slot="tree-item"
                id={getTreeItemDomId(treeId, node.id)}
                key={node.id}
                role="treeitem"
                onClick={() => handleNodeClick(node, isCheckboxInteractive)}
              >
                <div
                  className={cn(
                    "flex min-w-0",
                    isCompact ? "min-h-8 items-center gap-1.5 px-1.5" : "items-start gap-2 px-2 py-2"
                  )}
                  style={{
                    paddingInlineStart: isCompact
                      ? `calc(0.25rem + ${visibleNode.depth} * 1rem)`
                      : `calc(0.5rem + ${visibleNode.depth} * 1.25rem)`
                  }}
                >
                  {visibleNode.hasChildren ? <button
                    aria-label={
                      isExpanded
                        ? `Collapse ${getMetronicTreeNodeText(node)}`
                        : `Expand ${getMetronicTreeNodeText(node)}`
                    }
                    className={cn(
                      "inline-flex shrink-0 items-center justify-center rounded-sm text-muted-foreground transition-colors hover:bg-background hover:text-foreground focus:outline-none focus:ring-2 focus:ring-ring disabled:opacity-30",
                      isCompact ? expansionIndicator === "plus-minus" ? "size-5" : "size-8" : "mt-0.5 size-5",
                      expansionIndicator === "chevron" && isExpanded && "rotate-90"
                    )}
                    type="button"
                    onClick={(event) => {
                      event.stopPropagation();
                      if (visibleNode.hasChildren && !searchText) {
                        if (isExpanded) {
                          toggleExpanded(node.id);
                          setActiveNode(node.id);
                        } else {
                          expandNode(node);
                        }
                      }
                    }}
                  >
                    {expansionIndicator === "plus-minus"
                      ? isExpanded ? <Minus aria-hidden="true" className={isCompact ? "size-3" : "size-3.5"} /> : <Plus aria-hidden="true" className={isCompact ? "size-3" : "size-3.5"} />
                      : <ChevronRight aria-hidden="true" className={isCompact ? "size-3.5" : "size-4"} />}
                  </button> : <span aria-hidden="true" className={cn("shrink-0", isCompact ? expansionIndicator === "plus-minus" ? "size-5" : "size-8" : "mt-0.5 size-5")} data-slot="tree-item-alignment-spacer" />}

                  {hierarchyGuides && visibleNode.depth > 0 ? (
                    <TreeHierarchyGuides compact={isCompact} guideColumns={visibleNode.guideColumns} />
                  ) : null}

                  {isCheckboxVisible ? (
                    <MetronicCheckbox
                      aria-label={`Select ${getMetronicTreeNodeText(node)}`}
                      checked={checkboxState}
                      className={cn(isCompact ? "shrink-0" : "mt-0.5")}
                      disabled={!isCheckboxInteractive}
                      size="sm"
                      tabIndex={-1}
                      onCheckedChange={() => toggleChecked(node)}
                      onClick={(event) => {
                        event.stopPropagation();
                      }}
                    />
                  ) : null}

                  {renderNodeIcon(node.icon, density)}

                  <span className={cn("grid min-w-0 flex-1", isCompact ? "gap-0" : "gap-1")}>
                    <span className={cn("flex min-w-0 flex-wrap items-center", isCompact ? "gap-1.5" : "gap-2")}>
                      <TreeNodeLabel
                        compact={isCompact}
                        isKeyboardFocused={treeContainsFocus && isActive && scrollDismissedLabelNodeId !== node.id}
                        isTooltipHovered={hoveredLabelNodeId === node.id}
                        node={node}
                        searchQuery={searchText}
                        onTooltipOpenChange={(open) => setHoveredLabelNodeId(open ? node.id : (current) => current === node.id ? null : current)}
                      />
                      {node.count !== undefined ? (
                        <MetronicBadge appearance="light" size={isCompact ? "xs" : "sm"} variant="secondary">
                          {node.count}
                        </MetronicBadge>
                      ) : null}
                    </span>
                    {isCompact && !compactOneLine && (node.secondaryText || reason) ? (
                      <span
                        className="flex min-w-0 flex-wrap items-center gap-1 text-xs leading-4 text-muted-foreground"
                        data-slot="tree-item-secondary"
                      >
                        {node.secondaryText ? <span className="min-w-0 truncate">{node.secondaryText}</span> : null}
                        {reason ? <span className="min-w-0 truncate text-amber-700 dark:text-amber-300">{reason}</span> : null}
                      </span>
                    ) : null}
                    {!isCompact && (node.secondaryText || node.description || reason) ? (
                      <span className="grid gap-0.5 text-xs leading-5 text-muted-foreground">
                        {node.secondaryText ? <span>{node.secondaryText}</span> : null}
                        {node.description ? <span>{node.description}</span> : null}
                        {reason ? <span>{reason}</span> : null}
                      </span>
                    ) : null}
                    {visibleNode.hasChildren && childLoadState === "loading" ? (
                      <span className="text-xs text-muted-foreground" data-slot="tree-branch-loading">Loading folders…</span>
                    ) : null}
                    {visibleNode.hasChildren && childLoadState === "error" && onRequestChildren ? (
                      <span className="flex flex-wrap items-center gap-2 text-xs text-destructive" data-slot="tree-branch-error">
                        Unable to load folders.
                        <button
                          aria-label={`Retry loading ${getMetronicTreeNodeText(node)}`}
                          className="rounded-sm font-medium underline underline-offset-2 focus:outline-none focus:ring-2 focus:ring-ring"
                          type="button"
                          onClick={(event) => {
                            event.stopPropagation();
                            requestChildren(node);
                          }}
                        >
                          Retry
                        </button>
                      </span>
                    ) : null}
                  </span>

                  {node.detail || reason ? (
                    <MetronicTooltipProvider>
                      <MetronicTooltip>
                        <MetronicTooltipTrigger asChild>
                          <button
                            aria-label={node.detailLabel ?? `More information about ${getMetronicTreeNodeText(node)}`}
                            className="inline-flex size-6 shrink-0 items-center justify-center rounded-sm text-muted-foreground hover:bg-muted hover:text-foreground focus:outline-none focus:ring-2 focus:ring-ring"
                            type="button"
                            onClick={(event) => event.stopPropagation()}
                          >
                            <Info aria-hidden="true" className="size-3.5" />
                          </button>
                        </MetronicTooltipTrigger>
                        <MetronicTooltipContent className="max-w-80" variant="light">{node.detail ?? reason}</MetronicTooltipContent>
                      </MetronicTooltip>
                    </MetronicTooltipProvider>
                  ) : null}

                  {actions?.length ? (
                    <MetronicEntityActionMenu
                      align="end"
                      items={actions}
                      title={getMetronicTreeNodeText(node)}
                      trigger={
                        <MetronicButton
                          aria-label={`Open actions for ${getMetronicTreeNodeText(node)}`}
                          className="opacity-80 group-hover/tree-node:opacity-100"
                          mode="icon"
                          size="sm"
                          type="button"
                          variant="ghost"
                          onClick={(event) => event.stopPropagation()}
                        >
                          <MoreHorizontal aria-hidden="true" />
                        </MetronicButton>
                      }
                    />
                  ) : null}
                </div>
              </div>
            );
          })}
        </div>
      )}
    </div>
    </MetronicTooltipProvider>
  );
}

export function getMetronicTreeVisibleNodes(
  items: MetronicTreeNode[],
  options: {
    expandedNodeIds?: string[];
    searchQuery?: string;
  } = {}
): MetronicTreeVisibleNode[] {
  const expandedNodeIds = new Set(options.expandedNodeIds ?? []);
  const searchQuery = normalizeSearchQuery(options.searchQuery);
  const retainedIds = searchQuery ? getMetronicTreeSearchRetainedIds(items, searchQuery) : null;
  const visibleNodes: MetronicTreeVisibleNode[] = [];

  function walk(nodes: MetronicTreeNode[], depth: number, parentId: string | null, ancestorGuideColumns: boolean[] = []) {
    const retainedNodes = retainedIds ? nodes.filter((node) => retainedIds.has(node.id)) : nodes;
    for (const [index, node] of retainedNodes.entries()) {
      if (retainedIds && !retainedIds.has(node.id)) {
        continue;
      }

      const children = node.children ?? [];
      const hasChildren = getMetronicTreeNodeHasChildren(node);
      const isSearchMatch = searchQuery ? isMetronicTreeNodeSearchMatch(node, searchQuery) : false;
      const guideColumns = [...ancestorGuideColumns, index < retainedNodes.length - 1];
      visibleNodes.push({ depth, guideColumns, hasChildren, isSearchMatch, node, parentId });

      if (children.length && (retainedIds || expandedNodeIds.has(node.id))) {
        walk(children, depth + 1, node.id, guideColumns);
      }
    }
  }

  walk(items, 0, null);
  return visibleNodes;
}

export function getMetronicTreeBranchNodeIds(items: MetronicTreeNode[]): string[] {
  return items.flatMap((node) => [
    ...((getMetronicTreeChildLoadState(node) === "loaded") && (node.children?.length ?? 0) > 0 ? [node.id] : []),
    ...getMetronicTreeBranchNodeIds(node.children ?? [])
  ]);
}

export function getMetronicTreeExpandableNodeIds(items: MetronicTreeNode[]): string[] {
  return items.flatMap((node) => {
    const childLoadState = getMetronicTreeChildLoadState(node);
    return [
      ...(childLoadState === "loaded" || childLoadState === "unloaded" || childLoadState === "error" ? [node.id] : []),
      ...getMetronicTreeExpandableNodeIds(node.children ?? [])
    ];
  });
}

export function getMetronicTreeSearchRetainedIds(items: MetronicTreeNode[], searchQuery: string) {
  const query = normalizeSearchQuery(searchQuery);
  const retainedIds = new Set<string>();

  if (!query) {
    return retainedIds;
  }

  function walk(nodes: MetronicTreeNode[], ancestors: string[]): boolean {
    let branchHasMatch = false;

    for (const node of nodes) {
      const nodeMatches = isMetronicTreeNodeSearchMatch(node, query);
      const childMatches = walk(node.children ?? [], [...ancestors, node.id]);

      if (nodeMatches || childMatches) {
        retainedIds.add(node.id);
        ancestors.forEach((ancestorId) => retainedIds.add(ancestorId));
        branchHasMatch = true;
      }
    }

    return branchHasMatch;
  }

  walk(items, []);
  return retainedIds;
}

export function getMetronicTreeCheckedState(
  items: MetronicTreeNode[],
  checkedNodeIds: string[],
  checkboxMode: MetronicTreeCheckboxMode
) {
  const checkedIds = new Set(checkedNodeIds);
  const stateById = new Map<string, MetronicTreeCheckedState>();

  function walk(node: MetronicTreeNode): { checked: number; total: number } {
    const childResult = (node.children ?? []).reduce(
      (total, child) => {
        const result = walk(child);
        return { checked: total.checked + result.checked, total: total.total + result.total };
      },
      { checked: 0, total: 0 }
    );
    const selfTotal = isMetronicTreeNodeCheckboxTarget(node, checkboxMode) ? 1 : 0;
    const selfChecked = selfTotal && checkedIds.has(node.id) ? 1 : 0;
    const total = childResult.total + selfTotal;
    const checked = childResult.checked + selfChecked;
    const state: MetronicTreeCheckedState =
      total === 0 || checked === 0 ? false : checked === total ? true : "indeterminate";

    stateById.set(node.id, state);

    return { checked, total };
  }

  items.forEach(walk);
  return stateById;
}

export function getNextMetronicTreeCheckedNodeIds(
  items: MetronicTreeNode[],
  nodeId: string,
  checkedNodeIds: string[],
  checkboxMode: MetronicTreeCheckboxMode,
  checkboxPropagation: MetronicTreeCheckboxPropagation = "none"
) {
  const node = findMetronicTreeNode(items, nodeId);
  if (!node || !isMetronicTreeNodeCheckboxInteractive(node, checkboxMode, checkboxPropagation)) {
    return checkedNodeIds;
  }

  const checkedIds = new Set(checkedNodeIds);
  const targetIds =
    checkboxPropagation === "none"
      ? isMetronicTreeNodeCheckboxTarget(node, checkboxMode)
        ? [nodeId]
        : []
      : getMetronicTreeNodeAndDescendants(node)
          .filter((target) => isMetronicTreeNodeCheckboxTarget(target, checkboxMode))
          .map((target) => target.id);
  if (!targetIds.length) {
    return checkedNodeIds;
  }

  const shouldCheck = targetIds.some((id) => !checkedIds.has(id));

  for (const targetId of targetIds) {
    if (shouldCheck) {
      checkedIds.add(targetId);
    } else {
      checkedIds.delete(targetId);
    }
  }

  if (checkboxPropagation === "descendants-and-ancestors") {
    syncCheckedAncestors(items, checkedIds, checkboxMode);
  }

  return [...checkedIds];
}

export function getMetronicTreeKeyboardTarget(
  visibleNodes: MetronicTreeVisibleNode[],
  currentNodeId: string,
  key: MetronicTreeKeyboardKey,
  expandedNodeIds: string[] = []
): MetronicTreeKeyboardTarget {
  const currentIndex = visibleNodes.findIndex((item) => item.node.id === currentNodeId);
  if (currentIndex < 0 || visibleNodes.length === 0) {
    return { focusNodeId: visibleNodes[0]?.node.id ?? null };
  }

  const current = visibleNodes[currentIndex];
  const expandedIds = new Set(expandedNodeIds);

  if (key === "ArrowDown") {
    return { focusNodeId: visibleNodes[Math.min(currentIndex + 1, visibleNodes.length - 1)].node.id };
  }

  if (key === "ArrowUp") {
    return { focusNodeId: visibleNodes[Math.max(currentIndex - 1, 0)].node.id };
  }

  if (key === "Home") {
    return { focusNodeId: visibleNodes[0].node.id };
  }

  if (key === "End") {
    return { focusNodeId: visibleNodes[visibleNodes.length - 1].node.id };
  }

  if (key === "ArrowRight") {
    if (current.hasChildren && !expandedIds.has(current.node.id)) {
      return { action: "expand", focusNodeId: current.node.id, nodeId: current.node.id };
    }

    const firstChild = visibleNodes
      .slice(currentIndex + 1)
      .find((candidate) => candidate.parentId === current.node.id);
    return { focusNodeId: firstChild?.node.id ?? current.node.id };
  }

  if (key === "ArrowLeft") {
    if (current.hasChildren && expandedIds.has(current.node.id)) {
      return { action: "collapse", focusNodeId: current.node.id, nodeId: current.node.id };
    }

    return { focusNodeId: current.parentId ?? current.node.id };
  }

  return { focusNodeId: current.node.id };
}

export function getMetronicTreeActiveItemScrollAdjustment(
  containerRect: MetronicTreeScrollRect,
  itemRect: MetronicTreeScrollRect
) {
  if (itemRect.top < containerRect.top) {
    return itemRect.top - containerRect.top;
  }

  if (itemRect.bottom > containerRect.bottom) {
    return itemRect.bottom - containerRect.bottom;
  }

  return 0;
}

export function scrollMetronicTreeItemIntoView(
  container: MetronicTreeScrollContainer,
  item: MetronicTreeScrollElement
) {
  const adjustment = getMetronicTreeActiveItemScrollAdjustment(
    container.getBoundingClientRect(),
    item.getBoundingClientRect()
  );

  if (adjustment !== 0) {
    container.scrollTop += adjustment;
  }
}

export function isMetronicTreeNodeSelectable(node: MetronicTreeNode) {
  return !node.disabled && node.selectable !== false;
}

export function isMetronicTreeNodeCheckboxInteractive(
  node: MetronicTreeNode,
  checkboxMode: MetronicTreeCheckboxMode,
  checkboxPropagation: MetronicTreeCheckboxPropagation = "none"
) {
  if (checkboxMode === "none" || node.disabled || node.checkboxDisabled) {
    return false;
  }

  if (isMetronicTreeNodeCheckboxTarget(node, checkboxMode)) {
    return true;
  }

  return checkboxPropagation !== "none" && hasMetronicTreeNodeCheckboxTargets(node, checkboxMode);
}

function isMetronicTreeNodeCheckboxTarget(
  node: MetronicTreeNode,
  checkboxMode: MetronicTreeCheckboxMode
) {
  if (checkboxMode === "none" || node.disabled || node.checkboxDisabled || node.selectable === false) {
    return false;
  }

  if (checkboxMode === "all-selectable-nodes") {
    return true;
  }

  return !getMetronicTreeNodeHasChildren(node);
}

function hasMetronicTreeNodeCheckboxTargets(
  node: MetronicTreeNode,
  checkboxMode: MetronicTreeCheckboxMode
): boolean {
  return (node.children ?? []).some(
    (child) => isMetronicTreeNodeCheckboxTarget(child, checkboxMode) || hasMetronicTreeNodeCheckboxTargets(child, checkboxMode)
  );
}

export function getMetronicTreeNodeText(node: MetronicTreeNode) {
  if (node.textValue?.trim()) {
    return node.textValue.trim();
  }

  if (typeof node.label === "string" || typeof node.label === "number") {
    return String(node.label);
  }

  return node.id;
}

function createControllableArraySetter(
  currentValue: string[],
  controlledValue: string[] | undefined,
  setUncontrolledValue: Dispatch<SetStateAction<string[]>>,
  onChange?: (value: string[]) => void
) {
  return (nextValue: string[] | ((current: string[]) => string[])) => {
    const resolvedValue =
      typeof nextValue === "function" ? (nextValue as (current: string[]) => string[])(currentValue) : nextValue;

    if (controlledValue === undefined) {
      setUncontrolledValue(resolvedValue);
    }

    onChange?.(resolvedValue);
  };
}

function getStateNotice({
  emptyDescription,
  emptyTitle,
  errorDescription,
  errorTitle,
  forbiddenDescription,
  forbiddenTitle,
  isForbidden,
  isLoading,
  items,
  loadingDescription,
  loadingTitle,
  visibleNodes
}: {
  emptyDescription: ReactNode;
  emptyTitle: string;
  errorDescription?: ReactNode;
  errorTitle: string;
  forbiddenDescription: ReactNode;
  forbiddenTitle: string;
  isForbidden: boolean;
  isLoading: boolean;
  items: MetronicTreeNode[];
  loadingDescription: ReactNode;
  loadingTitle: string;
  visibleNodes: MetronicTreeVisibleNode[];
}) {
  if (isLoading) {
    return (
      <MetronicStateNotice kind="loading" title={loadingTitle}>
        {loadingDescription}
      </MetronicStateNotice>
    );
  }

  if (isForbidden) {
    return (
      <MetronicStateNotice kind="error" title={forbiddenTitle}>
        {forbiddenDescription}
      </MetronicStateNotice>
    );
  }

  if (errorDescription) {
    return (
      <MetronicStateNotice kind="error" title={errorTitle}>
        {errorDescription}
      </MetronicStateNotice>
    );
  }

  if (!items.length || !visibleNodes.length) {
    return (
      <MetronicStateNotice kind="empty" title={emptyTitle}>
        {emptyDescription}
      </MetronicStateNotice>
    );
  }

  return null;
}

export function getMetronicTreeChildLoadState(node: MetronicTreeNode): MetronicTreeChildLoadState {
  if (node.childLoadState) {
    if (node.childLoadState === "loaded" && !(node.children?.length)) {
      return "loaded-empty";
    }

    return node.childLoadState;
  }

  if (node.children) {
    return node.children.length ? "loaded" : "loaded-empty";
  }

  return node.hasChildren ? "unloaded" : "loaded-empty";
}

function getMetronicTreeNodeHasChildren(node: MetronicTreeNode) {
  const childLoadState = getMetronicTreeChildLoadState(node);
  return Boolean(node.children?.length) || childLoadState === "unloaded" || childLoadState === "loading" || childLoadState === "error";
}

function isMetronicTreeChildLoadResolved(state: MetronicTreeChildLoadState) {
  return state === "loaded" || state === "loaded-empty";
}

function isTreeNodeAriaExpanded(
  node: MetronicTreeNode,
  expandedNodeIds: string[],
  searchText: string,
  childLoadState: MetronicTreeChildLoadState,
  canRequestChildren: boolean
) {
  // Search may reveal supplied descendants without changing controlled
  // expansion. Never claim an unloaded lazy shell is expanded just because a
  // search is active.
  if (searchText) {
    return Boolean(node.children?.length);
  }

  // An unresolved branch only represents a real expanded request when the
  // host can start or retry that request. Without a loader, its expander stays
  // collapsed rather than claiming unseen descendants.
  return expandedNodeIds.includes(node.id) && (isMetronicTreeChildLoadResolved(childLoadState) || canRequestChildren);
}

function TreeHierarchyGuides({ compact, guideColumns }: { compact: boolean; guideColumns: boolean[] }) {
  const elbowDepth = guideColumns.length - 1;
  const offset = compact ? "0.5rem" : "0.75rem";
  const step = compact ? "1rem" : "1.25rem";
  const elbowHeight = compact ? "1rem" : "1.25rem";

  return (
    <>
      {guideColumns.slice(0, -1).map((continues, depth) => continues ? (
        <span
          aria-hidden="true"
          className="pointer-events-none absolute bottom-0 top-0 w-px bg-border"
          data-slot="tree-hierarchy-guide-trunk"
          key={depth}
          style={{ insetInlineStart: `calc(${offset} + ${depth} * ${step})` }}
        />
      ) : null)}
      <span
        aria-hidden="true"
        className="pointer-events-none absolute border-b border-s border-border"
        data-slot="tree-hierarchy-guide"
        style={{
          height: elbowHeight,
          insetInlineStart: `calc(${offset} + ${elbowDepth} * ${step})`,
          top: 0,
          width: compact ? "0.75rem" : "0.875rem"
        }}
      />
    </>
  );
}

function isMetronicTreeNodeSearchMatch(node: MetronicTreeNode, searchQuery: string) {
  const query = normalizeSearchQuery(searchQuery);
  if (!query) {
    return false;
  }

  return [
    getMetronicTreeNodeText(node),
    typeof node.secondaryText === "string" ? node.secondaryText : null,
    typeof node.description === "string" ? node.description : null
  ]
    .filter(Boolean)
    .join(" ")
    .toLocaleLowerCase()
    .includes(query);
}

function renderHighlightedLabel(node: MetronicTreeNode, searchQuery: string) {
  const query = normalizeSearchQuery(searchQuery);
  if (!query || typeof node.label !== "string") {
    return node.label;
  }

  const label = node.label;
  const index = label.toLocaleLowerCase().indexOf(query);
  if (index < 0) {
    return label;
  }

  return (
    <>
      {label.slice(0, index)}
      <mark className="rounded-sm bg-amber-100 px-0.5 text-foreground dark:bg-amber-900/60">
        {label.slice(index, index + query.length)}
      </mark>
      {label.slice(index + query.length)}
    </>
  );
}

function TreeNodeLabel({
  compact,
  isKeyboardFocused,
  isTooltipHovered,
  node,
  onTooltipOpenChange,
  searchQuery
}: {
  compact: boolean;
  isKeyboardFocused: boolean;
  isTooltipHovered: boolean;
  node: MetronicTreeNode;
  onTooltipOpenChange: (open: boolean) => void;
  searchQuery: string;
}) {
  const label = renderHighlightedLabel(node, searchQuery);
  const text = getMetronicTreeNodeText(node);
  const className = cn("min-w-0 truncate text-sm text-foreground", compact ? "font-normal leading-5" : "font-medium");

  if (typeof node.label !== "string") {
    return <span className={className}>{label}</span>;
  }

  return (
    <MetronicTooltip open={isKeyboardFocused || isTooltipHovered} onOpenChange={onTooltipOpenChange}>
      <MetronicTooltipTrigger asChild>
        <span aria-label={text} className={className}>{label}</span>
      </MetronicTooltipTrigger>
      <MetronicTooltipContent className="max-w-80 break-words">{text}</MetronicTooltipContent>
    </MetronicTooltip>
  );
}

function renderNodeIcon(icon: MetronicTreeNode["icon"], density: MetronicTreeDensity) {
  if (!icon) {
    return null;
  }

  const isCompact = density === "compact";
  const wrapperClassName = cn(
    "shrink-0 text-muted-foreground",
    isCompact ? "[&_svg]:size-3.5" : "mt-0.5 [&_svg]:size-4"
  );

  if (isValidElement(icon)) {
    return <span className={wrapperClassName}>{icon}</span>;
  }

  if (typeof icon === "function" || (typeof icon === "object" && icon !== null && "$$typeof" in icon)) {
    return (
      <span className={wrapperClassName}>
        {createElement(icon as LucideIcon, { "aria-hidden": true, className: isCompact ? "size-3.5" : "size-4" })}
      </span>
    );
  }

  return <span className={wrapperClassName}>{icon}</span>;
}

function isMetronicTreeKeyboardKey(key: string): key is MetronicTreeKeyboardKey {
  return key === "ArrowDown" || key === "ArrowUp" || key === "ArrowRight" || key === "ArrowLeft" || key === "Home" || key === "End";
}

function findMetronicTreeNode(items: MetronicTreeNode[], nodeId: string): MetronicTreeNode | null {
  for (const node of items) {
    if (node.id === nodeId) {
      return node;
    }

    const childMatch = findMetronicTreeNode(node.children ?? [], nodeId);
    if (childMatch) {
      return childMatch;
    }
  }

  return null;
}

function getMetronicTreeNodeAndDescendants(node: MetronicTreeNode): MetronicTreeNode[] {
  return [node, ...(node.children ?? []).flatMap(getMetronicTreeNodeAndDescendants)];
}

function syncCheckedAncestors(
  items: MetronicTreeNode[],
  checkedIds: Set<string>,
  checkboxMode: MetronicTreeCheckboxMode
) {
  function walk(node: MetronicTreeNode): { checked: number; total: number } {
    const childrenResult = (node.children ?? []).reduce(
      (total, child) => {
        const result = walk(child);
        return { checked: total.checked + result.checked, total: total.total + result.total };
      },
      { checked: 0, total: 0 }
    );
    const canCheck = isMetronicTreeNodeCheckboxTarget(node, checkboxMode);
    const selfTotal = canCheck ? 1 : 0;
    const selfChecked = canCheck && checkedIds.has(node.id) ? 1 : 0;
    const total = childrenResult.total + selfTotal;
    const checked = childrenResult.checked + selfChecked;

    if (canCheck && total > 0 && checked === total) {
      checkedIds.add(node.id);
    } else if (canCheck && checked !== total) {
      checkedIds.delete(node.id);
    }

    return { checked: checkedIds.has(node.id) && canCheck ? childrenResult.checked + 1 : childrenResult.checked, total };
  }

  items.forEach(walk);
}

function normalizeSearchQuery(query: string | undefined) {
  return query?.trim().toLocaleLowerCase() ?? "";
}

function toAriaCheckedState(state: MetronicTreeCheckedState) {
  return state === "indeterminate" ? "mixed" : state;
}

function addArrayValue(value: string[], item: string) {
  return value.includes(item) ? value : [...value, item];
}

function toggleArrayValue(value: string[], item: string) {
  return value.includes(item) ? value.filter((current) => current !== item) : [...value, item];
}

function getTreeItemDomId(treeId: string, nodeId: string) {
  return `${treeId}-node-${nodeId.replace(/[^a-zA-Z0-9_-]/g, "-")}`;
}
