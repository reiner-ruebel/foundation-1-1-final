import {
  ApiError,
  FoundationUiPreferenceClient,
  FoundationDataManifestVersion,
  FoundationTableFilterOperator,
  FoundationTableSortDirection,
  createFoundationDateTimeFormatter,
  createDefaultFoundationTablePreferenceValue,
  createFoundationTablePreferenceSaveRequest,
  getApiErrorMessage,
  listFoundationDataManifests,
  normalizeFoundationTablePreferenceValue,
  queryFoundationTable,
  type ApiClient,
  type FoundationDataManifestAction,
  type FoundationDataManifestColumn,
  type FoundationDataManifestDefinition,
  type FoundationDataManifestExecutor,
  type FoundationDataManifestFilter,
  type FoundationDataManifestFieldDataType,
  type FoundationDataManifestFilterOperator,
  type FoundationDateTimeDisplayPolicy,
  type FoundationDataWorkbenchFilterStatistic,
  type FoundationDataWorkbenchRequest,
  type FoundationDataWorkbenchResult,
  type FoundationTableFacetResult,
  type FoundationTableFilterCondition,
  type FoundationTableFilterOperatorValue,
  type FoundationTablePreferenceManifest,
  type FoundationTablePreferenceSavedFilter,
  type FoundationTablePreferenceValue
} from "@corvendor/foundation-ui";
import { CircleHelp, Database, RefreshCw } from "lucide-react";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useFoundationMetronicDateTime } from "../../dateTime/MetronicDateTime";
import { MetronicBadge } from "../ui/Badge";
import { MetronicActionButton, MetronicActionIcon, type MetronicActionPriority } from "../ui/ActionButton";
import { MetronicButton } from "../ui/Button";
import { MetronicDateRangeCalendar } from "../ui/DateRangeCalendar";
import {
  createMetronicDataTableColumns,
  MetronicDataTable,
  type MetronicDataTableLayoutState,
  type MetronicDataTableState,
  type MetronicDataTableStateChangeReason,
  type MetronicTableQueryColumnDefinition,
  type MetronicTableQueryFieldDataType
} from "../ui/DataTable";
import { MetronicInputField } from "../ui/Input";
import { MetronicFacetedFilterDropdown } from "../ui/FacetedFilterDropdown";
import { MetronicFaq } from "../ui/Faq";
import { MetronicPageHeading } from "../ui/PageHeading";
import { MetronicSelectField } from "../ui/Select";
import { MetronicStateNotice } from "../ui/StateNotice";
import {
  MetronicSheet,
  MetronicSheetBody,
  MetronicSheetContent,
  MetronicSheetDescription,
  MetronicSheetFooter,
  MetronicSheetHeader,
  MetronicSheetTitle
} from "../ui/Sheet";

type WorkbenchSheetOpening = { opener: HTMLButtonElement };

function restoreWorkbenchSheetFocus(event: Event, opening: WorkbenchSheetOpening | null, owner: { current: WorkbenchSheetOpening | null }) {
  if (!opening || owner.current !== opening) return;
  owner.current = null;
  const opener = opening.opener;
  if (!opener.isConnected || opener.ownerDocument !== document
    || opener.matches(":disabled") || opener.closest('[hidden], [inert], [aria-hidden="true"], [aria-disabled="true"]')
    || opener.getClientRects().length === 0 || window.getComputedStyle(opener).visibility !== "visible") return;
  const focused = document.activeElement;
  if (focused?.isConnected && focused !== document.body && focused !== document.documentElement && focused !== opener) return;
  event.preventDefault();
  opener.focus({ preventScroll: true });
}

const fallbackTake = 25;
const searchDebounceMs = 250;
const filterPreviewDebounceMs = 300;

export type FoundationDataWorkbenchProps = {
  apiClient: ApiClient;
  /** Limits this workbench instance to an exact subset of already-authorized manifests. */
  allowedManifestKeys?: readonly string[];
  selectedManifestKey?: string | null;
  onSelectedManifestChange?: (manifestKey: string) => void;
  executeManifest?: FoundationDataManifestExecutor;
  onAction?: (context: FoundationDataWorkbenchActionContext) => void | Promise<void>;
  /** Client-owned primary toolbar content for a controlled fixed workbench. */
  hostToolbarActions?: ReactNode;
  /** Client-owned, per-row actions composed into the existing workbench menu. */
  hostRowActions?: FoundationDataWorkbenchHostRowActionFactory;
  /** Client-owned accessible trigger label that avoids exposing opaque row keys. */
  hostRowActionLabel?: (context: FoundationDataWorkbenchHostRowActionContext) => string;
  /** Host-owned, allow-listed renderers selected only by a manifest renderer key. */
  columnRenderers?: Readonly<Record<string, FoundationDataWorkbenchColumnRenderer>>;
  /** Host-owned filter controls selected by exact manifest field, without adding host vocabulary to Foundation. */
  filterControlRenderers?: Readonly<Record<string, FoundationDataWorkbenchFilterControlRenderer>>;
  /** Observes a successful normalized result without taking over query state. */
  onResult?: (context: FoundationDataWorkbenchResultContext) => void;
  /** Changing this value requests a fresh query while retaining current table state. */
  refreshVersion?: string | number;
  /**
   * Changing this value reconciles rows in the background and briefly emphasizes
   * cells whose values changed. User-initiated refreshes remain un-emphasized.
   */
  liveRefreshVersion?: string | number;
  /** Duration of the transient live-cell emphasis. Defaults to five seconds. */
  liveRefreshEmphasisMs?: number;
  /** Enables current-user, manifest-scoped layout persistence through Foundation UI preferences. */
  tablePreferenceScope?: string;
  /** Selects the shared fixed-management-page composition for one controlled manifest route. */
  fixedPage?: FoundationDataWorkbenchFixedPagePresentation;
  className?: string;
};

export type FoundationDataWorkbenchFixedPagePresentation = {
  /** Retains authorized manifest selection while using the integrated fixed-page table composition. */
  allowManifestSelection?: boolean;
  /** Applies compact tools and the standard titled row menu without changing manifest-selected filter controls. */
  useGoldStandardTablePresentation?: boolean;
  subtitle?: ReactNode;
  showHeading?: boolean;
  /** Places the selected table name with the action controls instead of in a separate card header. */
  headingInActionRow?: boolean;
  /** Moves the table name and description beside the existing toolbar controls. */
  tableDetailsInToolbarFor?: readonly string[];
  /** Places the contextual Help control before the table actions. */
  helpInActionRow?: boolean;
  searchPlaceholder?: string;
  actionLabels?: Partial<Record<FoundationDataManifestAction["kind"], string>>;
  showSummary?: boolean;
  /** Wide-screen summary column count. Responsive two- and three-column stages remain unchanged. */
  summaryColumns?: 4 | 5;
  /** Initial filter values used on first load and Clear all. */
  initialFilterValues?: Readonly<Record<string, string>>;
  /** Keeps filters session-only while still persisting table layout. Defaults to true. */
  persistFilters?: boolean;
  /** Selects a wider filter sheet for host controls such as dual-month calendars. */
  filterPanelWidth?: "default" | "wide";
  /** Replaces the select/native date control with Foundation's inclusive dual-month calendar. */
  datePresetCalendar?: {
    options: readonly { label: string; value: FoundationDataWorkbenchDatePreset }[];
  };
  secondaryResults?: {
    heading: string;
    description: ReactNode;
  };
  information?: {
    description?: ReactNode;
    display?: "drawer" | "inline";
    heading: ReactNode;
    items: Array<{ answer: ReactNode; id: string; question: ReactNode }>;
  };
};

export type FoundationDataWorkbenchColumnRendererContext = {
  column: FoundationDataManifestColumn;
  manifest: FoundationDataManifestDefinition;
  row: Record<string, unknown>;
  value: unknown;
};

export type FoundationDataWorkbenchColumnRenderer = (
  context: FoundationDataWorkbenchColumnRendererContext
) => ReactNode;

export type FoundationDataWorkbenchFilterRendererContext = {
  filter: FoundationDataManifestFilter;
  manifest: FoundationDataManifestDefinition;
  /** Current server-derived facet choices for this field, when the manifest requests them. */
  facetOptions: readonly { count?: number; label: string; value: string }[];
  /** Increments when the shared Clear all/Clear filters action resets host-owned control state. */
  resetVersion: number;
  value: string;
  values: Readonly<Record<string, string>>;
  onValueChange: (value: string) => void;
  onFilterValueChange: (field: string, value: string) => void;
  onFilterValuesChange: (values: Readonly<Record<string, string>>) => void;
};

export type FoundationDataWorkbenchFilterControlRenderer = (
  context: FoundationDataWorkbenchFilterRendererContext
) => ReactNode;

export type FoundationDataWorkbenchResultContext = {
  manifest: FoundationDataManifestDefinition;
  request: FoundationDataWorkbenchRequest;
  result: FoundationDataWorkbenchResult;
};

export type FoundationDataWorkbenchActionContext = {
  action: FoundationDataManifestAction;
  manifest: FoundationDataManifestDefinition;
  selectedRows: Record<string, unknown>[];
  request: FoundationDataWorkbenchRequest;
  availableColumnKeys: string[];
  visibleColumnKeys: string[];
  refresh: () => void;
};

export type FoundationDataWorkbenchHostRowActionContext = {
  manifest: FoundationDataManifestDefinition;
  row: Record<string, unknown>;
  refresh: () => void;
};

export type FoundationDataWorkbenchHostRowAction = {
  disabled?: boolean;
  icon?: ReactNode;
  key: string;
  label: ReactNode;
  onSelect: (context: FoundationDataWorkbenchHostRowActionContext) => void | Promise<void>;
  variant?: "default" | "destructive";
};

export type FoundationDataWorkbenchHostRowActionFactory = (
  context: FoundationDataWorkbenchHostRowActionContext
) => readonly FoundationDataWorkbenchHostRowAction[];

export function FoundationDataWorkbench({
  apiClient,
  allowedManifestKeys,
  selectedManifestKey,
  onSelectedManifestChange,
  executeManifest,
  onAction,
  hostToolbarActions,
  hostRowActions,
  hostRowActionLabel,
  columnRenderers,
  filterControlRenderers,
  onResult,
  refreshVersion,
  liveRefreshVersion,
  liveRefreshEmphasisMs = 5_000,
  tablePreferenceScope,
  fixedPage,
  className
}: FoundationDataWorkbenchProps) {
  const dateTime = useFoundationMetronicDateTime();
  const calendarDayToken = useFoundationCalendarDayToken(dateTime.policy);
  const [manifests, setManifests] = useState<FoundationDataManifestDefinition[]>([]);
  const [isLoadingManifests, setIsLoadingManifests] = useState(true);
  const [manifestError, setManifestError] = useState<string | null>(null);
  const [internalSelectedKey, setInternalSelectedKey] = useState<string | null>(null);
  const [filters, setFilters] = useState<Record<string, string>>({});
  const [filterOperators, setFilterOperators] = useState<Record<string, number>>({});
  const [facetValues, setFacetValues] = useState<Record<string, string[]>>({});
  const [isFilterPanelOpen, setIsFilterPanelOpen] = useState(false);
  const [filterPanelOpening, setFilterPanelOpening] = useState<WorkbenchSheetOpening | null>(null);
  const filterPanelOpener = useRef<typeof filterPanelOpening>(null);
  const [informationOpening, setInformationOpening] = useState<WorkbenchSheetOpening | null>(null);
  const informationOpener = useRef<typeof informationOpening>(null);
  const [isInformationOpen, setIsInformationOpen] = useState(false);
  const [draftFilters, setDraftFilters] = useState<Record<string, string>>({});
  const [draftFilterOperators, setDraftFilterOperators] = useState<Record<string, number>>({});
  const [draftFacetValues, setDraftFacetValues] = useState<Record<string, string[]>>({});
  const [filterResetVersion, setFilterResetVersion] = useState(0);
  const [filterPreview, setFilterPreview] = useState<FoundationDataWorkbenchResult | null>(null);
  const [isLoadingFilterPreview, setIsLoadingFilterPreview] = useState(false);
  const [filterPreviewError, setFilterPreviewError] = useState<string | null>(null);
  const [tableState, setTableState] = useState<MetronicDataTableState>({ pageIndex: 0, pageSize: fallbackTake });
  const [tableStateManifestKey, setTableStateManifestKey] = useState<string | null>(null);
  const [debouncedSearch, setDebouncedSearch] = useState("");
  const [result, setResult] = useState<FoundationDataWorkbenchResult>({ rows: [], totalCount: 0, skip: 0, take: fallbackTake });
  const [isLoadingRows, setIsLoadingRows] = useState(false);
  const [queryError, setQueryError] = useState<string | null>(null);
  const [refreshNonce, setRefreshNonce] = useState(0);
  const [liveUpdatedCellKeys, setLiveUpdatedCellKeys] = useState<ReadonlySet<string>>(new Set());
  const [selectedRowKeys, setSelectedRowKeys] = useState<string[]>([]);
  const [pendingActionKey, setPendingActionKey] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [preferenceError, setPreferenceError] = useState<string | null>(null);
  const [savedDefaultFilters, setSavedDefaultFilters] = useState<FoundationTablePreferenceSavedFilter[]>([]);
  const discoveryLoadId = useRef(0);
  const queryLoadId = useRef(0);
  const resultRef = useRef(result);
  const lastLiveRefreshVersion = useRef(liveRefreshVersion);
  const liveEmphasisTimeout = useRef<number | null>(null);
  const filterPreviewLoadId = useRef(0);
  const preferenceLoadId = useRef(0);
  const preferenceSaveTimeout = useRef<{
    errorMessage: string;
    mutationGeneration: number;
    operation: () => Promise<unknown>;
    targetKey: string;
    timeoutId: number;
  } | null>(null);
  const preferenceMutationQueues = useRef(new Map<string, Promise<unknown>>());
  const preferenceMutationGenerations = useRef(new Map<string, number>());
  const activePreferenceTargetKey = useRef<string | null>(null);
  const preferenceClient = useMemo(() => new FoundationUiPreferenceClient(apiClient), [apiClient]);
  const onResultRef = useRef(onResult);

  useEffect(() => {
    onResultRef.current = onResult;
  }, [onResult]);

  useEffect(() => () => {
    if (liveEmphasisTimeout.current !== null) {
      window.clearTimeout(liveEmphasisTimeout.current);
    }
  }, []);

  const isFixedPage = Boolean(fixedPage);
  const persistFilters = fixedPage?.persistFilters !== false;
  const allowsManifestSelection = isFixedPage && fixedPage?.allowManifestSelection === true;
  const activeSelectedKey = isFixedPage && !allowsManifestSelection
    ? selectedManifestKey ?? null
    : selectedManifestKey ?? internalSelectedKey;
  const selectedManifest = manifests.find((manifest) => keysEqual(manifest.manifestKey, activeSelectedKey));
  const hasExplicitSelection = selectedManifestKey !== undefined && selectedManifestKey !== null;
  const isSearchDebouncing = (tableState.search?.trim() ?? "") !== debouncedSearch;

  const queuePreferenceMutation = useCallback((
    targetKey: string,
    operation: () => Promise<unknown>,
    errorMessage: string,
    reservedGeneration?: number
  ) => {
    const mutationGeneration = reservedGeneration
      ?? (preferenceMutationGenerations.current.get(targetKey) ?? 0) + 1;
    preferenceMutationGenerations.current.set(targetKey, mutationGeneration);
    const previous = preferenceMutationQueues.current.get(targetKey) ?? Promise.resolve();
    const current = previous.catch(() => undefined).then(operation);
    preferenceMutationQueues.current.set(targetKey, current);
    void current
      .catch((error) => {
        if (activePreferenceTargetKey.current === targetKey
          && preferenceMutationGenerations.current.get(targetKey) === mutationGeneration) {
          setPreferenceError(toWorkbenchErrorMessage(error, errorMessage));
        }
      })
      .finally(() => {
        if (preferenceMutationQueues.current.get(targetKey) === current) {
          preferenceMutationQueues.current.delete(targetKey);
        }
      });
  }, []);

  const flushPendingPreferenceSave = useCallback(() => {
    const pending = preferenceSaveTimeout.current;
    if (!pending) return;
    window.clearTimeout(pending.timeoutId);
    preferenceSaveTimeout.current = null;
    queuePreferenceMutation(
      pending.targetKey,
      pending.operation,
      pending.errorMessage,
      pending.mutationGeneration
    );
  }, [queuePreferenceMutation]);

  const cancelPendingPreferenceSave = useCallback((targetKey: string) => {
    const pending = preferenceSaveTimeout.current;
    if (!pending || pending.targetKey !== targetKey) return;
    window.clearTimeout(pending.timeoutId);
    preferenceSaveTimeout.current = null;
  }, []);

  const loadManifests = useCallback(async () => {
    const loadId = discoveryLoadId.current + 1;
    discoveryLoadId.current = loadId;
    setIsLoadingManifests(true);
    setManifestError(null);

    try {
      const discovered = await listFoundationDataManifests(apiClient);
      if (loadId !== discoveryLoadId.current) return;
      const current = filterFoundationDataManifests(
        normalizeFoundationDataManifests(discovered),
        allowedManifestKeys
      );
      setManifests(current);
      setInternalSelectedKey((existing) => {
        if ((isFixedPage && !allowsManifestSelection) || hasExplicitSelection) return existing;
        if (existing && current.some((manifest) => keysEqual(manifest.manifestKey, existing))) return existing;
        return current[0]?.manifestKey ?? null;
      });
    } catch (error) {
      if (loadId === discoveryLoadId.current) {
        setManifests([]);
        setManifestError(toWorkbenchErrorMessage(error, "Authorized data manifests could not be loaded."));
      }
    } finally {
      if (loadId === discoveryLoadId.current) setIsLoadingManifests(false);
    }
  }, [allowsManifestSelection, apiClient, allowedManifestKeys, hasExplicitSelection, isFixedPage]);

  useEffect(() => void loadManifests(), [loadManifests]);

  useEffect(() => {
    const timeout = window.setTimeout(() => setDebouncedSearch(tableState.search?.trim() ?? ""), searchDebounceMs);
    return () => window.clearTimeout(timeout);
  }, [tableState.search]);

  useEffect(() => {
    if (!selectedManifest) return;
    const loadId = preferenceLoadId.current + 1;
    preferenceLoadId.current = loadId;
    const initialFilters = createInitialWorkbenchFilterValues(selectedManifest, fixedPage?.initialFilterValues);
    setFilters(initialFilters);
    setFilterOperators({});
    setFacetValues({});
    setDraftFilters(initialFilters);
    setDraftFilterOperators({});
    setDraftFacetValues({});
    filterPreviewLoadId.current += 1;
    setIsFilterPanelOpen(false);
    setIsLoadingFilterPreview(false);
    setFilterPreview(null);
    setDebouncedSearch("");
    setSelectedRowKeys([]);
    setActionError(null);
    setPreferenceError(null);
    setSavedDefaultFilters([]);
    setTableStateManifestKey(null);

    const defaults = createInitialTableState(selectedManifest);
    if (!tablePreferenceScope) {
      setTableState(defaults);
      setTableStateManifestKey(selectedManifest.manifestKey);
      return;
    }

    const preferenceManifest = createWorkbenchPreferenceManifest(selectedManifest, tablePreferenceScope);
    const preferenceTargetKey = createPreferenceTargetKey(preferenceManifest.scope, preferenceManifest.key);
    const pendingMutation = preferenceMutationQueues.current.get(preferenceTargetKey) ?? Promise.resolve();
    pendingMutation.catch(() => undefined)
      .then(() => preferenceClient.getPreference(preferenceManifest.scope, preferenceManifest.key))
      .then((saved) => {
        if (loadId !== preferenceLoadId.current) return;
        const normalized = normalizeFoundationTablePreferenceValue(preferenceManifest, saved ?? null).value;
        const restoredFilters = persistFilters
          ? createWorkbenchFilterStateFromPreference(
              selectedManifest,
              normalized.workbenchView?.savedFilters ?? []
            )
          : { filters: initialFilters, filterOperators: {}, facetValues: {} };
        setFilters(restoredFilters.filters);
        setFilterOperators(restoredFilters.filterOperators);
        setFacetValues(restoredFilters.facetValues);
        setDraftFilters(restoredFilters.filters);
        setDraftFilterOperators(restoredFilters.filterOperators);
        setDraftFacetValues(restoredFilters.facetValues);
        setSavedDefaultFilters(persistFilters ? normalized.workbenchView?.savedFilters ?? [] : []);
        setTableState(applyWorkbenchPreference(defaults, normalized));
        setTableStateManifestKey(selectedManifest.manifestKey);
      })
      .catch((error) => {
        if (loadId !== preferenceLoadId.current) return;
        setPreferenceError(toWorkbenchErrorMessage(error, "Your saved table layout could not be loaded."));
        setSavedDefaultFilters([]);
        setTableState(defaults);
        setTableStateManifestKey(selectedManifest.manifestKey);
      });

    return () => {
      if (loadId === preferenceLoadId.current) preferenceLoadId.current += 1;
    };
  }, [fixedPage?.initialFilterValues, persistFilters, preferenceClient, selectedManifest, tablePreferenceScope]);

  const preferenceTargetKey = selectedManifest && tablePreferenceScope
    ? createPreferenceTargetKey(tablePreferenceScope, selectedManifest.manifestKey)
    : null;

  useEffect(() => {
    flushPendingPreferenceSave();
    activePreferenceTargetKey.current = preferenceTargetKey;
    return () => {
      flushPendingPreferenceSave();
      if (activePreferenceTargetKey.current === preferenceTargetKey) {
        activePreferenceTargetKey.current = null;
      }
    };
  }, [flushPendingPreferenceSave, preferenceTargetKey]);

  const queryRequest = useMemo(() => {
    void refreshVersion;
    void liveRefreshVersion;
    if (!selectedManifest || !keysEqual(tableStateManifestKey, selectedManifest.manifestKey)) return null;
    return createFoundationDataWorkbenchRequest(
      selectedManifest,
      tableState,
      filters,
      debouncedSearch,
      filterOperators,
      facetValues,
      dateTime.policy
    );
  }, [
    debouncedSearch,
    facetValues,
    filterOperators,
    filters,
    calendarDayToken,
    refreshNonce,
    refreshVersion,
    liveRefreshVersion,
    selectedManifest,
    tableState.pageIndex,
    tableState.pageSize,
    tableState.sortDirection,
    tableState.sortField,
    tableState.sorts,
    tableStateManifestKey,
    dateTime.policy
  ]);

  const datePresetValidationError = (selectedManifest?.filters ?? [])
    .filter((filter) => filter.includeInUi !== false && filter.control === "DatePreset")
    .map((filter) => validateFoundationDatePresetValue(draftFilters[filter.field] ?? "today"))
    .find(Boolean) ?? null;
  const filterPreviewRequest = useMemo(() => {
    if (!selectedManifest || !isFilterPanelOpen || datePresetValidationError || !keysEqual(tableStateManifestKey, selectedManifest.manifestKey)) return null;
    return {
      ...createFoundationDataWorkbenchRequest(
        selectedManifest,
        { ...tableState, pageIndex: 0, pageSize: 1 },
        draftFilters,
        debouncedSearch,
        draftFilterOperators,
        draftFacetValues,
        dateTime.policy
      ),
      statistics: (selectedManifest.filters ?? [])
        .filter((filter) => filter.includeInUi !== false && isRangeFilter(filter))
        .map((filter) => ({ field: filter.field, kind: "Range" as const })),
      skip: 0,
      take: 1
    };
  }, [
    debouncedSearch,
    draftFacetValues,
    draftFilterOperators,
    draftFilters,
    datePresetValidationError,
    isFilterPanelOpen,
    selectedManifest,
    tableState,
    tableStateManifestKey,
    dateTime.policy
  ]);

  useEffect(() => {
    const isLiveRefresh = liveRefreshVersion !== lastLiveRefreshVersion.current;
    lastLiveRefreshVersion.current = liveRefreshVersion;
    if (!isLiveRefresh) {
      clearLiveCellEmphasis(liveEmphasisTimeout, setLiveUpdatedCellKeys);
    }
    if (!selectedManifest) {
      const empty = { rows: [], totalCount: 0, skip: 0, take: fallbackTake };
      resultRef.current = empty;
      setResult(empty);
      setQueryError(null);
      return;
    }
    if (isSearchDebouncing) return;
    if (!queryRequest) {
      const empty = { rows: [], totalCount: 0, skip: 0, take: fallbackTake };
      resultRef.current = empty;
      setResult(empty);
      setQueryError(null);
      return;
    }

    const executor = executeManifest ?? executeFoundationTableManifest(apiClient);
    const loadId = queryLoadId.current + 1;
    queryLoadId.current = loadId;
    let active = true;
    if (!isLiveRefresh) setIsLoadingRows(true);
    setQueryError(null);

    executor(selectedManifest, queryRequest)
      .then((nextResult) => {
        if (active && loadId === queryLoadId.current) {
          const normalized = normalizeFoundationDataWorkbenchResult(nextResult, queryRequest);
          if (isLiveRefresh) {
            emphasizeChangedLiveCells(
              selectedManifest,
              resultRef.current,
              normalized,
              liveRefreshEmphasisMs,
              liveEmphasisTimeout,
              setLiveUpdatedCellKeys
            );
          }
          resultRef.current = normalized;
          setResult(normalized);
          try {
            onResultRef.current?.({ manifest: selectedManifest, request: queryRequest, result: normalized });
          } catch (error) {
            console.error("FoundationDataWorkbench onResult callback failed.", error);
          }
        }
      })
      .catch((error) => {
        if (active && loadId === queryLoadId.current) {
          if (!isLiveRefresh) {
            const empty = { rows: [], totalCount: 0, skip: queryRequest.skip, take: queryRequest.take };
            resultRef.current = empty;
            setResult(empty);
            setQueryError(toWorkbenchErrorMessage(error, "The selected data manifest could not be executed."));
          }
        }
      })
      .finally(() => {
        if (active && loadId === queryLoadId.current && !isLiveRefresh) setIsLoadingRows(false);
      });

    return () => {
      active = false;
      if (queryLoadId.current === loadId) queryLoadId.current = loadId + 1;
    };
  }, [
    apiClient,
    executeManifest,
    isSearchDebouncing,
    liveRefreshEmphasisMs,
    liveRefreshVersion,
    queryRequest,
    refreshNonce,
    selectedManifest
  ]);

  useEffect(() => {
    if (!selectedManifest || !isFilterPanelOpen) return;
    if (!filterPreviewRequest) {
      filterPreviewLoadId.current += 1;
      setIsLoadingFilterPreview(false);
      return;
    }
    const loadId = filterPreviewLoadId.current + 1;
    filterPreviewLoadId.current = loadId;
    const timeout = window.setTimeout(() => {
      const executor = executeManifest ?? executeFoundationTableManifest(apiClient);
      setIsLoadingFilterPreview(true);
      setFilterPreviewError(null);
      executor(selectedManifest, filterPreviewRequest)
        .then((nextResult) => {
          if (loadId === filterPreviewLoadId.current) {
            setFilterPreview(normalizeFoundationDataWorkbenchResult(nextResult, filterPreviewRequest));
          }
        })
        .catch((error) => {
          if (loadId === filterPreviewLoadId.current) {
            setFilterPreviewError(toWorkbenchErrorMessage(error, "The matching row count could not be previewed."));
          }
        })
        .finally(() => {
          if (loadId === filterPreviewLoadId.current) setIsLoadingFilterPreview(false);
        });
    }, filterPreviewDebounceMs);
    return () => window.clearTimeout(timeout);
  }, [apiClient, executeManifest, filterPreviewRequest, isFilterPanelOpen, selectedManifest]);

  const columns = useMemo(() => {
    const tableColumns = createMetronicDataTableColumns(
      (selectedManifest?.columns ?? [])
        .filter((column) => column.includeInUi !== false)
        .map((column) => ({
          field: column.field,
          title: column.title,
          dataType: toFoundationTableFieldDataType(column.dataType),
          visibleByDefault: column.visibleByDefault !== false,
          sortable: selectedManifest?.sorts?.some((sort) => keysEqual(sort.field, column.field)) ?? false,
          format: column.format,
          rendererKey: column.rendererKey,
          width: column.width,
          isKey: column.isKey,
          valueOptions: column.valueOptions
        }) satisfies MetronicTableQueryColumnDefinition),
      dateTime.formatDateTimeFieldTitle
    );
    if (!selectedManifest || !columnRenderers) return tableColumns;

    const manifestColumns = new Map(selectedManifest.columns.map((column) => [column.field, column]));
    return tableColumns.map((column) => {
      const manifestColumn = manifestColumns.get(column.key);
      const renderer = manifestColumn?.rendererKey
        && Object.prototype.hasOwnProperty.call(columnRenderers, manifestColumn.rendererKey)
        ? columnRenderers[manifestColumn.rendererKey]
        : undefined;
      return manifestColumn && renderer
        ? {
            ...column,
            render: (value: unknown, row: Record<string, unknown>) => renderer({
              column: manifestColumn,
              manifest: selectedManifest,
              row,
              value
            })
          }
        : column;
    });
  }, [columnRenderers, dateTime, selectedManifest]);
  const presentedColumns = useMemo(() => columns.map((column) => ({
    ...column,
    cellClassName: (row: Record<string, unknown>, rowIndex: number) => [
      typeof column.cellClassName === "function"
        ? column.cellClassName(row, rowIndex)
        : column.cellClassName,
      liveUpdatedCellKeys.has(createLiveCellKey(
        createManifestRowKey(selectedManifest, row, rowIndex),
        column.key
      ))
        ? "bg-primary/15 transition-colors"
        : undefined
    ].filter(Boolean).join(" ") || undefined
  })), [columns, liveUpdatedCellKeys, selectedManifest]);

  const availableActions = useMemo(
    () => (selectedManifest?.actions ?? []).filter((action) => action.kind !== "Query" && action.kind !== "Run"),
    [selectedManifest]
  );
  const fixedRowActions = isFixedPage
    ? availableActions.filter((action) => action.kind === "Open" || action.kind === "Edit" || action.kind === "Delete")
    : [];
  const toolbarAvailableActions = isFixedPage
    ? [...availableActions.filter((action) => action.kind !== "Open" && action.kind !== "Edit" && action.kind !== "Delete")]
        .sort((left, right) => fixedToolbarActionOrder(left.kind) - fixedToolbarActionOrder(right.kind))
    : availableActions;
  const rowSelectionEnabled = !isFixedPage
    && availableActions.some((action) => action.kind === "Open" || action.kind === "Edit" || action.kind === "Delete");
  const visibleFilters = (selectedManifest?.filters ?? []).filter((filter) => filter.includeInUi !== false);
  const visibleFacets = selectedManifest?.facets ?? [];
  const hasFilters = visibleFilters.length > 0 || visibleFacets.length > 0;
  const usesToolbarFacets = selectedManifest?.tablePresentation?.filterPresentation === "ToolbarFacets";
  const usesGoldStandardTablePresentation = selectedManifest?.tablePresentation?.compactToolbarActionLabels === true
    || fixedPage?.useGoldStandardTablePresentation === true;
  const rowActionMenuPresentation = selectedManifest?.tablePresentation?.rowActionMenu
    ?? (fixedPage?.useGoldStandardTablePresentation
      ? { title: "Actions", showTitle: true, showTitleSeparator: true, separateDestructiveActions: true }
      : undefined);
  const activeFilterCount = queryRequest ? new Set(queryRequest.filters.map((filter) => filter.field.toLocaleLowerCase())).size : 0;
  const selectedRows = useMemo(() => {
    const selected = new Set(selectedRowKeys);
    return result.rows.filter((row, rowIndex) => selected.has(createManifestRowKey(selectedManifest, row, rowIndex)));
  }, [result.rows, selectedManifest, selectedRowKeys]);
  const columnProjection = useMemo(
    () => createWorkbenchColumnProjection(selectedManifest, tableState.layout),
    [selectedManifest, tableState.layout]
  );

  const triggerAction = async (
    action: FoundationDataManifestAction,
    actionRows: Record<string, unknown>[] = selectedRows
  ) => {
    if (!onAction || !selectedManifest || !queryRequest) return;
    setActionError(null);
    setPendingActionKey(action.actionKey);
    try {
      await onAction({
        action,
        manifest: selectedManifest,
        selectedRows: actionRows,
        request: queryRequest,
        availableColumnKeys: columnProjection.availableColumnKeys,
        visibleColumnKeys: columnProjection.visibleColumnKeys,
        refresh: () => setRefreshNonce((current) => current + 1)
      });
    } catch (error) {
      setActionError(toWorkbenchErrorMessage(error, "The selected data action could not be completed."));
    } finally {
      setPendingActionKey(null);
    }
  };

  const triggerHostRowAction = async (
    action: FoundationDataWorkbenchHostRowAction,
    context: FoundationDataWorkbenchHostRowActionContext
  ) => {
    setActionError(null);
    setPendingActionKey(`host:${action.key}`);
    try {
      await action.onSelect(context);
    } catch (error) {
      setActionError(toWorkbenchErrorMessage(error, "The selected row action could not be completed."));
    } finally {
      setPendingActionKey(null);
    }
  };

  const selectManifest = (manifestKey: string) => {
    setInternalSelectedKey(manifestKey);
    const nextManifest = manifests.find((manifest) => keysEqual(manifest.manifestKey, manifestKey));
    const initialFilters = createInitialWorkbenchFilterValues(nextManifest, fixedPage?.initialFilterValues);
    setFilters(initialFilters);
    setFilterOperators({});
    setFacetValues({});
    setDraftFilters(initialFilters);
    setDraftFilterOperators({});
    setDraftFacetValues({});
    filterPreviewLoadId.current += 1;
    setIsFilterPanelOpen(false);
    setIsLoadingFilterPreview(false);
    setFilterPreview(null);
    setDebouncedSearch("");
    setTableState(createInitialTableState(nextManifest));
    setTableStateManifestKey(nextManifest?.manifestKey ?? null);
    onSelectedManifestChange?.(manifestKey);
  };

  const closeFilterPanel = () => {
    filterPreviewLoadId.current += 1;
    setIsLoadingFilterPreview(false);
    setIsFilterPanelOpen(false);
  };

  const clearAllFilters = () => {
    filterPreviewLoadId.current += 1;
    setIsLoadingFilterPreview(false);
    const initialFilters = createInitialWorkbenchFilterValues(selectedManifest, fixedPage?.initialFilterValues);
    setDraftFilters(initialFilters);
    setDraftFilterOperators({});
    setDraftFacetValues({});
    setFilters(initialFilters);
    setFilterOperators({});
    setFacetValues({});
    setFilterResetVersion((current) => current + 1);
    setTableState((current) => ({ ...current, pageIndex: 0 }));
  };

  const openFilterPanel = () => {
    setDraftFilters({ ...filters });
    setDraftFilterOperators({ ...filterOperators });
    setDraftFacetValues(Object.fromEntries(Object.entries(facetValues).map(([field, values]) => [field, [...values]])));
    setFilterPreview(result);
    setFilterPreviewError(null);
    setIsFilterPanelOpen(true);
  };

  const persistWorkbenchPreference = (
    nextState: MetronicDataTableState,
    nextSavedFilters: FoundationTablePreferenceSavedFilter[],
    errorMessage: string,
    debounce: boolean
  ) => {
    if (!tablePreferenceScope || !selectedManifest) return;
    const preferenceManifest = createWorkbenchPreferenceManifest(selectedManifest, tablePreferenceScope);
    const targetKey = createPreferenceTargetKey(preferenceManifest.scope, preferenceManifest.key);
    const value = createWorkbenchPreferenceValue(
      preferenceManifest,
      nextState,
      persistFilters ? nextSavedFilters : []
    );
    cancelPendingPreferenceSave(targetKey);
    if (preferenceSaveTimeout.current) flushPendingPreferenceSave();
    const mutationGeneration = (preferenceMutationGenerations.current.get(targetKey) ?? 0) + 1;
    preferenceMutationGenerations.current.set(targetKey, mutationGeneration);
    const operation = () => preferenceClient.savePreference(
      preferenceManifest.scope,
      preferenceManifest.key,
      createFoundationTablePreferenceSaveRequest(preferenceManifest, value)
    );
    if (!debounce) {
      setPreferenceError(null);
      queuePreferenceMutation(targetKey, operation, errorMessage, mutationGeneration);
      return;
    }

    const timeoutId = window.setTimeout(() => {
      const pending = preferenceSaveTimeout.current;
      if (!pending || pending.timeoutId !== timeoutId) return;
      preferenceSaveTimeout.current = null;
      setPreferenceError(null);
      queuePreferenceMutation(targetKey, operation, errorMessage, mutationGeneration);
    }, 250);
    preferenceSaveTimeout.current = {
      errorMessage,
      mutationGeneration,
      operation,
      targetKey,
      timeoutId
    };
  };

  const saveCurrentFiltersAsDefault = () => {
    if (!selectedManifest) return;
    const nextSavedFilters = createWorkbenchSavedFilters(selectedManifest, filters, filterOperators, facetValues);
    setSavedDefaultFilters(nextSavedFilters);
    persistWorkbenchPreference(tableState, nextSavedFilters, "Your default filters could not be saved.", false);
  };

  const removeSavedDefaultFilters = () => {
    setSavedDefaultFilters([]);
    persistWorkbenchPreference(tableState, [], "Your saved default filters could not be removed.", false);
  };

  const filterButton = hasFilters && !usesToolbarFacets ? (
    <MetronicActionButton
      action="filters"
      aria-label={activeFilterCount ? `Filters, ${activeFilterCount} active` : "Filters"}
      label="Filters"
      onClick={(event) => {
        const opening = { opener: event.currentTarget };
        filterPanelOpener.current = opening;
        setFilterPanelOpening(opening);
        openFilterPanel();
      }}
      size="sm"
      suffix={activeFilterCount > 0 ? <MetronicBadge appearance="light" size="xs" variant="primary">{activeFilterCount}</MetronicBadge> : null}
      type="button"
    />
  ) : null;

  const clearFiltersButton = filterButton && activeFilterCount > 0 ? (
    <MetronicButton onClick={clearAllFilters} size="sm" type="button" variant="ghost">
      Clear filters
    </MetronicButton>
  ) : null;

  const helpButton = fixedPage?.information?.display === "drawer" ? (
    <MetronicButton aria-label="Open report help" onClick={(event) => {
      const opening = { opener: event.currentTarget };
      informationOpener.current = opening;
      setInformationOpening(opening);
      setIsInformationOpen(true);
    }} size="sm" type="button" variant="ghost">
      <CircleHelp aria-hidden="true" />
      Help
    </MetronicButton>
  ) : null;
  const filterUtilities = filterButton || (helpButton && !fixedPage?.helpInActionRow)
    ? <>{filterButton}{clearFiltersButton}{fixedPage?.helpInActionRow ? null : helpButton}</>
    : null;

  const toolbarFacetControls = usesToolbarFacets && visibleFacets.length > 0 ? (
    <div className="flex min-w-0 flex-wrap items-center gap-2" aria-label="Table filters">
      {visibleFacets.map((facet) => (
        <MetronicFacetedFilterDropdown
          emptyText={`No ${facet.title.toLocaleLowerCase()} options`}
          key={facet.field}
          label={facet.title}
          options={createFacetOptions(facet.field, facet.options ?? [], result.facets ?? [], facetValues[facet.field] ?? [])}
           selectedValues={facetValues[facet.field] ?? []}
           onChange={(values) => {
             setFacetValues((current) => ({
               ...current,
               [facet.field]: resolveWorkbenchFacetSelection(
                 current[facet.field] ?? [],
                 values,
                 facet.multiple !== false
               )
             }));
            setTableState((current) => ({ ...current, pageIndex: 0 }));
          }}
        />
      ))}
      {tablePreferenceScope && persistFilters ? (
        <MetronicButton onClick={saveCurrentFiltersAsDefault} size="sm" type="button" variant="ghost">
          {selectedManifest?.tablePresentation?.saveFilterLabel
            ?? (usesGoldStandardTablePresentation ? "Save filter" : "Save filters as default")}
        </MetronicButton>
      ) : null}
      {tablePreferenceScope && persistFilters && savedDefaultFilters.length > 0 ? (
        <MetronicButton onClick={removeSavedDefaultFilters} size="sm" type="button" variant="ghost">
          {selectedManifest?.tablePresentation?.removeFilterLabel
            ?? (usesGoldStandardTablePresentation ? "Remove filter" : "Remove saved filter default")}
        </MetronicButton>
      ) : null}
    </div>
  ) : null;

  const actionButtons = toolbarAvailableActions.map((action) => {
    const requiresOneRow = action.kind === "Open" || action.kind === "Edit" || action.kind === "Delete";
    const label = findActionLabel(selectedManifest?.tablePresentation?.actionLabels, action.actionKey)
      ?? fixedPage?.actionLabels?.[action.kind]
      ?? actionLabel(action.kind);
    return (
      <MetronicActionButton
        action={dataActionKind(action.kind)}
        key={action.actionKey}
        label={pendingActionKey === action.actionKey ? `${label}…` : label}
        priority={dataActionPriority(action.kind)}
        size="sm"
        type="button"
        disabled={!onAction || pendingActionKey !== null || (requiresOneRow && selectedRows.length !== 1)}
        onClick={() => void triggerAction(action)}
      />
    );
  });
  const rowSelectionStatus = rowSelectionEnabled ? (
    <span className="text-xs text-muted-foreground" aria-live="polite">
      {selectedRows.length === 1 ? "1 row selected" : "Select one row"}
    </span>
  ) : null;

  if (isLoadingManifests) {
    return <MetronicStateNotice className={className} kind="loading" title="Loading available data">Checking the manifests available to your account.</MetronicStateNotice>;
  }

  if (manifestError) {
    return (
      <MetronicStateNotice className={className} kind="error" title="Data discovery failed">
        <p>{manifestError}</p>
        <MetronicButton className="mt-3" size="sm" type="button" onClick={() => void loadManifests()}>
          <RefreshCw aria-hidden="true" className="size-4" /> Try again
        </MetronicButton>
      </MetronicStateNotice>
    );
  }

  if (manifests.length === 0) {
    return <MetronicStateNotice className={className} kind="empty" title="No data manifests available">Your account does not currently have an enabled table or report manifest.</MetronicStateNotice>;
  }

  if (!selectedManifest) {
    return (
      <div className={className} data-testid="foundation-data-workbench">
        {!isFixedPage || allowsManifestSelection
          ? <ManifestSelector manifests={manifests} selectedKey={activeSelectedKey} onSelect={selectManifest} />
          : null}
        <MetronicStateNotice className="mt-4" kind="empty" title="Data manifest not found">
          {isFixedPage
            ? "The requested manifest is not available to your account."
            : "The requested manifest is not available to your account. Choose an available table or report."}
        </MetronicStateNotice>
      </div>
    );
  }

  const tableDetailsInToolbar = isFixedPage && fixedPage?.showHeading === false &&
    fixedPage.tableDetailsInToolbarFor?.includes(selectedManifest.manifestKey) === true;

  return (
    <section
      className={className}
      data-testid="foundation-data-workbench"
      aria-label={isFixedPage && fixedPage?.showHeading === false ? `${selectedManifest.title} data` : undefined}
      aria-labelledby={isFixedPage && fixedPage?.showHeading === false ? undefined : "data-workbench-title"}
    >
      {isFixedPage ? (
        fixedPage?.showHeading === false ? null : <MetronicPageHeading
          className="mb-4"
          showSeparator
          subtitle={fixedPage?.subtitle}
          title={(
            <span className="inline-flex items-center gap-2" id="data-workbench-title">
              <Database aria-hidden="true" className="size-5 text-primary" />
              {selectedManifest.title}
            </span>
          )}
        />
      ) : (
        <div className="mb-4 grid gap-4 rounded-xl border border-border bg-card p-4 lg:grid-cols-[minmax(16rem,22rem)_minmax(0,1fr)] lg:items-end">
          <ManifestSelector manifests={manifests} selectedKey={selectedManifest.manifestKey} onSelect={selectManifest} />
          <div className="min-w-0">
            <div className="flex flex-wrap items-center gap-2">
              <Database aria-hidden="true" className="size-5 text-primary" />
              <h2 className="text-xl font-semibold" id="data-workbench-title">{selectedManifest.title}</h2>
              <MetronicBadge variant="outline">{selectedManifest.kind}</MetronicBadge>
            </div>
            {selectedManifest.description ? <p className="mt-1 text-sm text-muted-foreground">{selectedManifest.description}</p> : null}
          </div>
        </div>
      )}

      {allowsManifestSelection ? (
        <div className="mb-4 max-w-md" data-testid="foundation-data-manifest-selection">
          <ManifestSelector manifests={manifests} selectedKey={selectedManifest.manifestKey} onSelect={selectManifest} />
        </div>
      ) : null}

      {!isFixedPage && availableActions.length > 0 ? (
        <div className="mb-4 flex flex-wrap items-center gap-2 rounded-xl border border-border bg-card p-3" aria-label="Data actions" data-testid="foundation-data-action-rail">
          {actionButtons}
          {rowSelectionStatus}
        </div>
      ) : null}

      {actionError ? (
        <MetronicStateNotice className="mb-4" kind="error" title="Data action failed">{actionError}</MetronicStateNotice>
      ) : null}

      {preferenceError ? (
        <MetronicStateNotice className="mb-4" kind="error" title="Table preferences unavailable">{preferenceError}</MetronicStateNotice>
      ) : null}

      <MetronicSheet open={isFilterPanelOpen} onOpenChange={(open) => {
        if (open) setIsFilterPanelOpen(true);
        else closeFilterPanel();
      }}>
        <MetronicSheetContent
          onCloseAutoFocus={(event) => restoreWorkbenchSheetFocus(event, filterPanelOpening, filterPanelOpener)}
          className={fixedPage?.filterPanelWidth === "wide" ? "max-w-3xl" : "max-w-lg"}
          side="right"
          style={{ width: fixedPage?.filterPanelWidth === "wide" ? "min(100vw, 48rem)" : "min(100vw, 32rem)" }}
        >
          <MetronicSheetHeader>
            <MetronicSheetTitle>Filters</MetronicSheetTitle>
            <MetronicSheetDescription>
              Refine the authorized rows. Changes are applied only when you choose Apply.
            </MetronicSheetDescription>
          </MetronicSheetHeader>
          <MetronicSheetBody className="foundation-scroll-area foundation-scroll-boundary overflow-y-auto">
            <div className="grid gap-5" aria-label="Data filters">
              {visibleFilters.map((filter) => {
                const facet = visibleFacets.find((candidate) => keysEqual(candidate.field, filter.field));
                const customRenderer = filterControlRenderers?.[filter.field];
                if (customRenderer) {
                  return <div key={filter.field}>{customRenderer({
                    facetOptions: facet
                      ? createFacetOptions(
                          facet.field,
                          facet.options ?? [],
                          filterPreview?.facets ?? result.facets ?? [],
                          draftFacetValues[facet.field] ?? []
                        )
                      : [],
                    filter,
                    manifest: selectedManifest,
                    resetVersion: filterResetVersion,
                    value: draftFilters[filter.field] ?? "",
                    values: draftFilters,
                    onValueChange: (value) => setDraftFilters((current) => ({ ...current, [filter.field]: value })),
                    onFilterValueChange: (field, value) => setDraftFilters((current) => ({ ...current, [field]: value })),
                    onFilterValuesChange: (values) => setDraftFilters({ ...values })
                  })}</div>;
                }

                if (facet) {
                  return (
                    <div className="grid gap-2" key={filter.field}>
                      <span className="text-sm font-medium text-foreground">{facet.title}</span>
                      <MetronicFacetedFilterDropdown
                        className="w-full justify-between"
                        label={facet.title}
                        loading={isLoadingFilterPreview && !filterPreview}
                        options={createFacetOptions(
                          facet.field,
                          facet.options ?? [],
                          filterPreview?.facets ?? result.facets ?? [],
                          draftFacetValues[facet.field] ?? []
                        )}
                        selectedValues={draftFacetValues[facet.field] ?? []}
                        onChange={(values) => setDraftFacetValues((current) => ({
                          ...current,
                          [facet.field]: resolveWorkbenchFacetSelection(
                            current[facet.field] ?? [],
                            values,
                            facet.multiple !== false
                          )
                        }))}
                      />
                    </div>
                  );
                }

                return (
                  <ManifestFilterControl
                    filter={filter}
                    key={filter.field}
                    datePresetCalendar={fixedPage?.datePresetCalendar}
                    dateTimePolicy={dateTime.policy}
                    operator={chooseFilterOperator(filter, draftFilterOperators[filter.field])}
                    statistic={filterPreview?.filterStatistics?.find((item) => keysEqual(item.field, filter.field))}
                    value={draftFilters[filter.field] ?? ""}
                    onOperatorChange={(operator) => setDraftFilterOperators((current) => ({ ...current, [filter.field]: operator }))}
                    onValueChange={(value) => setDraftFilters((current) => ({ ...current, [filter.field]: value }))}
                  />
                );
              })}
              {visibleFacets.filter((facet) => !visibleFilters.some((filter) => keysEqual(filter.field, facet.field))).map((facet) => (
                <div className="grid gap-2" key={facet.field}>
                  <span className="text-sm font-medium text-foreground">{facet.title}</span>
                  <MetronicFacetedFilterDropdown
                    className="w-full justify-between"
                    label={facet.title}
                    loading={isLoadingFilterPreview && !filterPreview}
                    options={createFacetOptions(
                      facet.field,
                      facet.options ?? [],
                      filterPreview?.facets ?? result.facets ?? [],
                      draftFacetValues[facet.field] ?? []
                    )}
                     selectedValues={draftFacetValues[facet.field] ?? []}
                     onChange={(values) => setDraftFacetValues((current) => ({
                       ...current,
                       [facet.field]: resolveWorkbenchFacetSelection(
                         current[facet.field] ?? [],
                         values,
                         facet.multiple !== false
                       )
                     }))}
                  />
                </div>
              ))}
            </div>
          </MetronicSheetBody>
          <div aria-live="polite" className="min-h-6 text-sm text-muted-foreground">
            {datePresetValidationError
              ? datePresetValidationError
              : filterPreviewError
              ? filterPreviewError
              : isLoadingFilterPreview
                ? "Updating matching rows…"
                : `${(filterPreview?.totalCount ?? result.totalCount).toLocaleString()} matching row${(filterPreview?.totalCount ?? result.totalCount) === 1 ? "" : "s"}`}
          </div>
          <MetronicSheetFooter>
            <MetronicButton type="button" variant="ghost" onClick={clearAllFilters}>Clear all</MetronicButton>
            {tablePreferenceScope && persistFilters ? (
              <MetronicButton disabled={Boolean(datePresetValidationError)} type="button" variant="ghost" onClick={() => {
                const nextSavedFilters = createWorkbenchSavedFilters(
                  selectedManifest,
                  draftFilters,
                  draftFilterOperators,
                  draftFacetValues
                );
                const nextState = { ...tableState, pageIndex: 0 };
                setFilters(draftFilters);
                setFilterOperators(draftFilterOperators);
                setFacetValues(draftFacetValues);
                setSavedDefaultFilters(nextSavedFilters);
                setTableState(nextState);
                persistWorkbenchPreference(nextState, nextSavedFilters, "Your default filters could not be saved.", false);
                closeFilterPanel();
              }}>{selectedManifest.tablePresentation?.saveFilterLabel
                ?? (usesGoldStandardTablePresentation ? "Save filter" : "Save as my default")}</MetronicButton>
            ) : null}
            {tablePreferenceScope && persistFilters && savedDefaultFilters.length > 0 ? (
              <MetronicButton type="button" variant="ghost" onClick={removeSavedDefaultFilters}>
                {selectedManifest.tablePresentation?.removeFilterLabel
                  ?? (usesGoldStandardTablePresentation ? "Remove filter" : "Remove saved default")}
              </MetronicButton>
            ) : null}
            <MetronicButton type="button" variant="outline" onClick={closeFilterPanel}>Cancel</MetronicButton>
            <MetronicButton disabled={Boolean(datePresetValidationError)} type="button" onClick={() => {
              setFilters(draftFilters);
              setFilterOperators(draftFilterOperators);
              setFacetValues(draftFacetValues);
              setTableState((current) => ({ ...current, pageIndex: 0 }));
              closeFilterPanel();
            }}>Apply</MetronicButton>
          </MetronicSheetFooter>
        </MetronicSheetContent>
      </MetronicSheet>

      {fixedPage?.information?.display === "drawer" ? (
        <MetronicSheet open={isInformationOpen} onOpenChange={setIsInformationOpen}>
          <MetronicSheetContent
            className="max-w-xl"
            onCloseAutoFocus={(event) => restoreWorkbenchSheetFocus(event, informationOpening, informationOpener)}
            side="right"
            style={{ width: "min(100vw, 36rem)" }}
          >
            <MetronicSheetHeader>
              <MetronicSheetTitle>{fixedPage.information.heading}</MetronicSheetTitle>
              {fixedPage.information.description ? (
                <MetronicSheetDescription>{fixedPage.information.description}</MetronicSheetDescription>
              ) : null}
            </MetronicSheetHeader>
            <MetronicSheetBody className="foundation-scroll-area foundation-scroll-boundary overflow-y-auto">
              <MetronicFaq heading="Questions" items={fixedPage.information.items} />
            </MetronicSheetBody>
            <MetronicSheetFooter>
              <MetronicButton size="sm" type="button" variant="outline" onClick={() => setIsInformationOpen(false)}>Close</MetronicButton>
            </MetronicSheetFooter>
          </MetronicSheetContent>
        </MetronicSheet>
      ) : null}

      {fixedPage?.showSummary !== false && result.summary && result.summary.length > 0 ? (
        <section
          aria-label={`${selectedManifest.title} summary`}
          className={`grid gap-3 sm:grid-cols-2 lg:grid-cols-3 ${fixedPage?.summaryColumns === 5 ? "xl:grid-cols-5" : "xl:grid-cols-4"}`}
          data-summary-columns={fixedPage?.summaryColumns ?? 4}
          data-testid="foundation-data-summary"
        >
          {result.summary.map((item) => (
            <div className="rounded-xl border border-border bg-card p-4" key={item.key}>
              <div className="text-xs font-medium uppercase tracking-wide text-muted-foreground">{item.title}</div>
              <div className="mt-1 break-words text-lg font-semibold text-foreground">
                {formatFoundationDataWorkbenchSummaryValue(item.value)}
              </div>
            </div>
          ))}
        </section>
      ) : null}

      <MetronicDataTable
        aria-label={`${selectedManifest.title} results`}
        columns={presentedColumns}
        page={{ rows: result.rows, totalCount: result.totalCount, unfilteredTotalCount: result.unfilteredTotalCount }}
        getRowKey={(row, rowIndex) => createManifestRowKey(selectedManifest, row, rowIndex)}
        selectedRowKeys={rowSelectionEnabled ? selectedRowKeys : undefined}
        onSelectedRowKeysChange={rowSelectionEnabled
          ? (keys, change) => setSelectedRowKeys(
              availableActions.some((action) => action.kind === "Open" || action.kind === "Edit")
                ? (keys.includes(change.rowKey) ? [change.rowKey] : [])
                : keys
            )
          : undefined}
        selectionLabel="Select row"
        state={tableState}
        defaultState={createInitialTableState(selectedManifest)}
        isLoading={isLoadingRows || isSearchDebouncing}
        errorMessage={queryError}
        emptyTitle={`No ${selectedManifest.kind.toLocaleLowerCase()} rows returned`}
        emptyDescription="Adjust the available filters or refresh this manifest."
        onRefresh={() => setRefreshNonce((current) => current + 1)}
        rowActions={fixedRowActions.length > 0 || hostRowActions
          ? (row) => {
              const hostContext: FoundationDataWorkbenchHostRowActionContext = {
                manifest: selectedManifest,
                row,
                refresh: () => setRefreshNonce((current) => current + 1)
              };
              return [
                ...fixedRowActions.map((action) => ({
                  disabled: !onAction || pendingActionKey !== null,
                  icon: <MetronicActionIcon action={dataActionKind(action.kind)} />,
                  key: action.actionKey,
                  label: findActionLabel(selectedManifest.tablePresentation?.actionLabels, action.actionKey)
                    ?? fixedPage?.actionLabels?.[action.kind]
                    ?? actionLabel(action.kind),
                  onSelect: () => void triggerAction(action, [row]),
                  variant: action.kind === "Delete" ? "destructive" as const : "default" as const
                })),
                ...(hostRowActions?.(hostContext) ?? []).map((action) => ({
                  disabled: action.disabled || pendingActionKey !== null,
                  icon: action.icon,
                  key: `host:${action.key}`,
                  label: action.label,
                  onSelect: () => void triggerHostRowAction(action, hostContext),
                  variant: action.variant
                }))
              ];
            }
          : undefined}
        rowActionsLabel={hostRowActionLabel
          ? (row) => hostRowActionLabel({
              manifest: selectedManifest,
              row,
              refresh: () => setRefreshNonce((current) => current + 1)
            })
          : undefined}
        rowActionsTitle={rowActionMenuPresentation?.showTitle === false
          ? false
          : rowActionMenuPresentation?.title ?? false}
        rowActionsShowTitleSeparator={rowActionMenuPresentation?.showTitleSeparator === true}
        rowActionsSeparateDestructive={rowActionMenuPresentation?.separateDestructiveActions === true}
        onStateChange={(nextState, reason) => {
          const normalized = reason === "reset"
            ? createInitialTableState(selectedManifest)
            : normalizeTableStateChange(nextState, reason, selectedManifest);
          setTableState(normalized);
          if (!tablePreferenceScope) return;

          if (reason === "reset") {
            setPreferenceError(null);
            persistWorkbenchPreference(
              normalized,
              savedDefaultFilters,
              "The manifest defaults could not be restored.",
              false
            );
            return;
          }
          if (reason !== "layout" && reason !== "pageSize" && reason !== "sort") return;
          persistWorkbenchPreference(normalized, savedDefaultFilters, "Your table view could not be saved.", true);
        }}
        pageSizeOptions={createPageSizeOptions(selectedManifest)}
        refreshLabel={`Refresh ${selectedManifest.title}`}
        refreshButtonLabel={usesGoldStandardTablePresentation ? "Refresh" : undefined}
        refreshDescription={`Refresh ${selectedManifest.title}`}
        resetLayoutLabel={isFixedPage ? "Reset layout" : undefined}
        resetLayoutButtonLabel={usesGoldStandardTablePresentation ? "Reset" : undefined}
        resetLayoutDescription={isFixedPage ? "Reset layout" : undefined}
        searchLabel={`Search ${selectedManifest.title}`}
        searchPlaceholder={fixedPage?.searchPlaceholder ?? `Search ${selectedManifest.title}`}
        showRefresh
        showSearch={selectedManifest.searchEnabled === true}
        showPageSize
        toolbarActions={isFixedPage && (fixedPage?.headingInActionRow || (fixedPage?.helpInActionRow && helpButton) || hostToolbarActions || actionButtons.length > 0)
          ? <>
              {fixedPage?.headingInActionRow ? <h2 className="min-w-0 truncate text-sm font-semibold" title={selectedManifest.title}>{selectedManifest.title}</h2> : null}
              {fixedPage?.helpInActionRow ? helpButton : null}
              {hostToolbarActions}{actionButtons}{rowSelectionStatus}
            </>
          : undefined}
        toolbar={tableDetailsInToolbar ? (
          <>
            <div className="min-w-0">
              <h2 className="text-sm font-semibold">{selectedManifest.title}</h2>
              {selectedManifest.description ? <p className="mt-1 text-sm text-muted-foreground">{selectedManifest.description}</p> : null}
            </div>
            {toolbarFacetControls}
          </>
        ) : toolbarFacetControls}
        toolbarGroupBehavior={tableDetailsInToolbar ? "heading" : usesGoldStandardTablePresentation ? "ordered" : undefined}
        toolbarLayout="default"
        toolbarToolsPlacement="secondary"
        toolbarUtilities={filterUtilities}
        title={isFixedPage
          ? fixedPage?.showHeading === false && !fixedPage.headingInActionRow && !tableDetailsInToolbar ? selectedManifest.title : undefined
          : `${selectedManifest.kind} results`}
        description={isFixedPage
          ? fixedPage?.showHeading === false && !fixedPage.headingInActionRow && !tableDetailsInToolbar ? selectedManifest.description : undefined
          : `${result.totalCount.toLocaleString()} authorized row${result.totalCount === 1 ? "" : "s"}`}
      />
      {isFixedPage && fixedPage?.secondaryResults ? (
        <section
          aria-label={fixedPage.secondaryResults.heading}
          className="mt-4 rounded-xl border border-border bg-card p-5"
          data-testid="foundation-data-secondary-results"
        >
          <h2 className="text-base font-semibold text-foreground">{fixedPage.secondaryResults.heading}</h2>
          <div className="mt-1 text-sm text-muted-foreground">{fixedPage.secondaryResults.description}</div>
        </section>
      ) : null}
      {isFixedPage && fixedPage?.information && fixedPage.information.display !== "drawer" ? (
        <MetronicFaq
          className="mt-4 max-w-none"
          description={fixedPage.information.description}
          heading={fixedPage.information.heading}
          items={fixedPage.information.items}
        />
      ) : null}
    </section>
  );
}

function ManifestSelector({ manifests, selectedKey, onSelect }: {
  manifests: FoundationDataManifestDefinition[];
  selectedKey?: string | null;
  onSelect: (manifestKey: string) => void;
}) {
  return (
    <MetronicSelectField
      id="foundation-data-manifest-selector"
      label="Available table or report"
      items={manifests.map((manifest) => ({ label: `${manifest.title} (${manifest.kind})`, value: manifest.manifestKey }))}
      value={selectedKey ?? undefined}
      onValueChange={onSelect}
    />
  );
}

function ManifestFilterControl({ datePresetCalendar, dateTimePolicy, filter, operator, statistic, value, onOperatorChange, onValueChange }: {
  datePresetCalendar?: FoundationDataWorkbenchFixedPagePresentation["datePresetCalendar"];
  dateTimePolicy: FoundationDateTimeDisplayPolicy;
  filter: FoundationDataManifestFilter;
  operator: FoundationTableFilterOperatorValue;
  statistic?: FoundationDataWorkbenchFilterStatistic;
  value: string;
  onOperatorChange: (operator: number) => void;
  onValueChange: (value: string) => void;
}) {
  const doesNotNeedValue = operator === FoundationTableFilterOperator.IsNull ||
    operator === FoundationTableFilterOperator.IsNotNull;
  const [rangeStart = "", rangeEnd = ""] = value.split(",", 2);

  if (filter.control === "DatePreset") {
    const parsed = parseFoundationDatePresetValue(value);
    const resolvedRange = resolveFoundationDatePresetRange(parsed.preset, dateTimePolicy);
    const customStart = parsed.preset === "custom" ? parsed.from : resolvedRange?.from ?? "";
    const customEnd = parsed.preset === "custom" ? parsed.to : resolvedRange?.to ?? "";
    const validationError = validateFoundationDatePresetValue(value);
    if (datePresetCalendar) {
      return (
        <MetronicDateRangeCalendar
          from={customStart}
          label={filter.title}
          locale={dateTimePolicy.locale}
          presets={datePresetCalendar.options}
          timeZone={dateTimePolicy.timeZone}
          to={customEnd}
          onPresetChange={(preset) => onValueChange(encodeFoundationDatePresetValue(toFoundationDatePreset(preset)))}
          onRangeChange={(from, to) => onValueChange(encodeFoundationDatePresetValue("custom", from, to))}
        />
      );
    }
    return (
      <fieldset className="grid gap-3">
        <legend className="sr-only">{filter.title}</legend>
        <MetronicSelectField
          id={`data-filter-${safeId(filter.field)}-preset`}
          items={foundationDatePresetOptions}
          label={filter.title}
          value={parsed.preset}
          onValueChange={(preset) => {
            const nextPreset = toFoundationDatePreset(preset);
            if (nextPreset === "custom") {
              const currentRange = parsed.preset === "custom"
                ? { from: parsed.from, to: parsed.to }
                : resolvedRange ?? resolveFoundationDatePresetRange("today", dateTimePolicy)!;
              onValueChange(encodeFoundationDatePresetValue("custom", currentRange.from, currentRange.to));
            } else {
              onValueChange(encodeFoundationDatePresetValue(nextPreset));
            }
          }}
        />
        {parsed.preset === "custom" ? (
          <div className="grid gap-3 sm:grid-cols-2">
            <MetronicInputField
              id={`data-filter-${safeId(filter.field)}-from`}
              error={!parsed.from ? "Choose a From date." : undefined}
              label="From"
              type="date"
              value={customStart}
              onChange={(event) => onValueChange(encodeFoundationDatePresetValue("custom", event.currentTarget.value, customEnd))}
            />
            <MetronicInputField
              id={`data-filter-${safeId(filter.field)}-to`}
              error={!parsed.to ? "Choose a To date." : parsed.from && parsed.to && parsed.from > parsed.to ? "To must not be before From." : undefined}
              label="To"
              min={parsed.from || undefined}
              type="date"
              value={customEnd}
              onChange={(event) => onValueChange(encodeFoundationDatePresetValue("custom", customStart, event.currentTarget.value))}
            />
          </div>
        ) : null}
        {validationError && parsed.preset !== "custom" ? <p className="text-xs text-destructive">{validationError}</p> : null}
      </fieldset>
    );
  }

  if (isRangeFilter(filter)) {
    const isDate = filter.control === "DateRange" || filter.dataType === "Date" || filter.dataType === "DateTime";
    const minimum = statistic?.minimum ?? undefined;
    const maximum = statistic?.maximum ?? undefined;
    const minimumInput = toFilterInputBound(minimum, isDate);
    const maximumInput = toFilterInputBound(maximum, isDate);
    return (
      <fieldset className="grid gap-2">
        <legend className="text-sm font-medium text-foreground">{filter.title}</legend>
        <div className="grid gap-3 sm:grid-cols-2">
          <MetronicInputField
            id={`data-filter-${safeId(filter.field)}-from`}
            label="From"
            max={maximumInput}
            min={minimumInput}
            type={isDate ? "date" : "number"}
            value={rangeStart}
            onChange={(event) => onValueChange(`${event.currentTarget.value},${rangeEnd}`)}
          />
          <MetronicInputField
            id={`data-filter-${safeId(filter.field)}-to`}
            label="To"
            max={maximumInput}
            min={minimumInput}
            type={isDate ? "date" : "number"}
            value={rangeEnd}
            onChange={(event) => onValueChange(`${rangeStart},${event.currentTarget.value}`)}
          />
        </div>
        {minimum !== undefined || maximum !== undefined ? (
          <p className="text-xs text-muted-foreground">
            Available range: {formatFilterStatistic(minimum, isDate)} to {formatFilterStatistic(maximum, isDate)}
          </p>
        ) : null}
      </fieldset>
    );
  }

  if (filter.control === "Boolean" || filter.dataType === "Boolean") {
    return (
      <MetronicSelectField
        id={`data-filter-${safeId(filter.field)}`}
        items={[
          { label: "Empty (no filter)", value: "__empty__" },
          { label: "Yes", value: "true" },
          { label: "No", value: "false" }
        ]}
        label={filter.title}
        value={value || "__empty__"}
        onValueChange={(nextValue) => onValueChange(nextValue === "__empty__" ? "" : nextValue)}
      />
    );
  }

  return (
    <div className="grid gap-2">
      {filter.operators.length > 1 ? (
        <MetronicSelectField
          id={`data-filter-operator-${safeId(filter.field)}`}
          label={`${filter.title} comparison`}
          items={filter.operators.map((candidate) => {
            const nextOperator = toFoundationTableFilterOperator(candidate);
            return { label: filterOperatorLabel(nextOperator), value: String(nextOperator) };
          })}
          value={String(operator)}
          onValueChange={(nextValue) => onOperatorChange(Number(nextValue))}
        />
      ) : null}
      {doesNotNeedValue ? (
        <p className="text-sm text-muted-foreground">No value is required for {filterOperatorLabel(operator).toLocaleLowerCase()}.</p>
      ) : (
        <MetronicInputField
          id={`data-filter-${safeId(filter.field)}`}
          label={filter.title}
          helperText={filter.maxValues
            ? `Up to ${filter.maxValues} comma-separated value${filter.maxValues === 1 ? "" : "s"}; extras are ignored.`
            : undefined}
          placeholder={filter.isParameter ? "Enter parameter" : "Filter value"}
          value={value}
          onChange={(event) => onValueChange(event.currentTarget.value)}
        />
      )}
    </div>
  );
}

function isRangeFilter(filter: FoundationDataManifestFilter) {
  return filter.control === "NumberRange" || filter.control === "DateRange" || filter.control === "DatePreset" ||
    filter.operators.some((operator) => toFoundationTableFilterOperator(operator) === FoundationTableFilterOperator.Between);
}

function toFilterInputBound(value: string | number | null | undefined, isDate: boolean) {
  if (value === undefined || value === null || value === "") return undefined;
  const normalized = String(value);
  return isDate ? normalized.slice(0, 10) : normalized;
}

function formatFilterStatistic(value: string | number | null | undefined, isDate = false) {
  if (value === undefined || value === null || value === "") return "—";
  const normalized = String(value);
  return isDate ? normalized.slice(0, 10) : normalized;
}

export function normalizeFoundationDataManifests(value: unknown): FoundationDataManifestDefinition[] {
  if (!Array.isArray(value)) return [];
  return value
    .filter((manifest): manifest is FoundationDataManifestDefinition =>
      Boolean(manifest) && typeof manifest === "object" &&
      (manifest as FoundationDataManifestDefinition).version === FoundationDataManifestVersion &&
      typeof (manifest as FoundationDataManifestDefinition).manifestKey === "string" &&
      Boolean((manifest as FoundationDataManifestDefinition).manifestKey.trim()) &&
      ((manifest as FoundationDataManifestDefinition).kind === "Table" || (manifest as FoundationDataManifestDefinition).kind === "Report"))
    .sort((left, right) => left.title.localeCompare(right.title) || left.manifestKey.localeCompare(right.manifestKey));
}

export function filterFoundationDataManifests(
  manifests: FoundationDataManifestDefinition[],
  allowedManifestKeys?: readonly string[]
) {
  if (allowedManifestKeys === undefined) return manifests;

  const allowed = new Set(
    allowedManifestKeys
      .map((key) => key.trim().toLocaleLowerCase())
      .filter(Boolean)
  );
  return manifests.filter((manifest) => allowed.has(manifest.manifestKey.toLocaleLowerCase()));
}

export function createFoundationDataWorkbenchRequest(
  manifest: FoundationDataManifestDefinition,
  state: MetronicDataTableState,
  filterValues: Record<string, string>,
  search: string,
  filterOperators: Record<string, number> = {},
  facetValues: Record<string, string[]> = {},
  dateTimePolicy: FoundationDateTimeDisplayPolicy = {},
  now = new Date()
): FoundationDataWorkbenchRequest {
  const take = clampTake(state.pageSize, manifest);
  const sorts = state.sorts ?? (state.sortField ? [{ field: state.sortField, direction: state.sortDirection ?? "asc" }] : []);
  return {
    search: manifest.searchEnabled && search ? search : null,
    filters: [
      ...(manifest.filters ?? []).flatMap((filter) =>
        createFilterCondition(filter, filterValues[filter.field], filterOperators[filter.field], dateTimePolicy, now)
      ),
      ...(manifest.facets ?? []).flatMap<FoundationTableFilterCondition>((facet) => {
        const values = facetValues[facet.field]?.filter(Boolean) ?? [];
        return values.length > 0
          ? [{ field: facet.field, operator: FoundationTableFilterOperator.In, values }]
          : [];
      })
    ],
    sort: sorts
      .filter((sort) => manifest.sorts?.some((allowed) => keysEqual(allowed.field, sort.field)))
      .map((sort) => ({ field: sort.field, direction: sort.direction === "desc" ? FoundationTableSortDirection.Desc : FoundationTableSortDirection.Asc })),
    facets: (manifest.facets ?? []).map((facet) => ({ field: facet.field })),
    skip: Math.max(0, state.pageIndex) * take,
    take
  };
}

function createFilterCondition(
  filter: FoundationDataManifestFilter,
  rawValue?: string,
  configuredOperator?: number,
  dateTimePolicy: FoundationDateTimeDisplayPolicy = {},
  now = new Date()
): FoundationTableFilterCondition[] {
  if (filter.control === "DatePreset") {
    const parsed = parseFoundationDatePresetValue(rawValue ?? "today");
    if (validateFoundationDatePresetValue(rawValue ?? "today")) return [];
    const range = parsed.preset === "custom"
      ? { from: parsed.from, to: parsed.to }
      : resolveFoundationDatePresetRange(parsed.preset, dateTimePolicy, now);
    return range
      ? [{ field: filter.field, operator: FoundationTableFilterOperator.Between, value: range.from, valueTo: range.to }]
      : [];
  }
  const value = rawValue?.trim();
  const operator = chooseFilterOperator(filter, configuredOperator);
  if (operator === FoundationTableFilterOperator.IsNull || operator === FoundationTableFilterOperator.IsNotNull) {
    return [{ field: filter.field, operator }];
  }
  if (!value) return [];
  if (operator === FoundationTableFilterOperator.Between) {
    const [valueFrom = "", valueTo = ""] = (rawValue ?? "").split(",", 2).map((item) => item.trim());
    return valueFrom && valueTo
      ? [{ field: filter.field, operator, value: valueFrom, valueTo }]
      : [];
  }
  const values = value.split(",").map((item) => item.trim()).filter(Boolean);
  const limitedValues = filter.maxValues ? values.slice(0, Math.max(1, filter.maxValues)) : values;
  return [{
    field: filter.field,
    operator,
    ...(operator === FoundationTableFilterOperator.In || operator === FoundationTableFilterOperator.NotIn
      ? { values: limitedValues }
      : { value })
  }];
}

export type FoundationDataWorkbenchDatePreset = "today" | "yesterday" | "last-7-days" | "last-30-days" | "last-week" | "this-month" | "last-month" | "year-to-date" | "custom";
type FoundationDatePreset = FoundationDataWorkbenchDatePreset;

const foundationDatePresetOptions: Array<{ value: FoundationDatePreset; label: string }> = [
  { value: "today", label: "Today" },
  { value: "yesterday", label: "Yesterday" },
  { value: "last-7-days", label: "Last 7 days" },
  { value: "last-30-days", label: "Last 30 days" },
  { value: "last-week", label: "Last week" },
  { value: "this-month", label: "This month" },
  { value: "last-month", label: "Last month" },
  { value: "year-to-date", label: "Year to date" },
  { value: "custom", label: "Custom range" }
];

function createInitialWorkbenchFilterValues(
  manifest?: FoundationDataManifestDefinition,
  overrides?: Readonly<Record<string, string>>
) {
  return {
    ...Object.fromEntries(
    (manifest?.filters ?? [])
      .filter((filter) => filter.control === "DatePreset")
      .map((filter) => [filter.field, encodeFoundationDatePresetValue("today")])
    ),
    ...overrides
  };
}

function useFoundationCalendarDayToken(policy: FoundationDateTimeDisplayPolicy) {
  const [dayToken, setDayToken] = useState(() => foundationCalendarDate(new Date(), policy.timeZone));
  useEffect(() => {
    let timeoutId: number | undefined;
    const scheduleNextDay = () => {
      const now = new Date();
      const currentDay = foundationCalendarDate(now, policy.timeZone);
      setDayToken((existing) => existing === currentDay ? existing : currentDay);
      timeoutId = window.setTimeout(
        scheduleNextDay,
        millisecondsUntilFoundationCalendarDayChange(policy, now) + 25
      );
    };
    scheduleNextDay();
    return () => {
      if (timeoutId !== undefined) window.clearTimeout(timeoutId);
    };
  }, [policy.calendar, policy.timeZone]);
  return dayToken;
}

export function millisecondsUntilFoundationCalendarDayChange(
  policy: FoundationDateTimeDisplayPolicy = {},
  now = new Date()
) {
  const today = foundationCalendarDate(now, policy.timeZone);
  const tomorrow = shiftFoundationCalendarDate(today, 1);
  const nextMidnightUtc = createFoundationDateTimeFormatter(policy)
    .parseDateTimeLocalInputToUtc(`${tomorrow}T00:00`);
  if (!nextMidnightUtc) return 60_000;
  return Math.max(1, new Date(nextMidnightUtc).getTime() - now.getTime());
}

function encodeFoundationDatePresetValue(preset: FoundationDatePreset, from = "", to = "") {
  return preset === "custom" ? `custom|${from}|${to}` : preset;
}

function parseFoundationDatePresetValue(value: string) {
  const [rawPreset = "today", from = "", to = ""] = value.split("|", 3);
  return { preset: toFoundationDatePreset(rawPreset), from, to };
}

function toFoundationDatePreset(value: string): FoundationDatePreset {
  return foundationDatePresetOptions.some((option) => option.value === value)
    ? value as FoundationDatePreset
    : "today";
}

function validateFoundationDatePresetValue(value: string) {
  const parsed = parseFoundationDatePresetValue(value);
  if (parsed.preset !== "custom") return null;
  if (!parsed.from || !parsed.to) return "Choose both Custom range dates.";
  return parsed.from > parsed.to ? "Custom range To must not be before From." : null;
}

export function resolveFoundationDatePresetRange(
  preset: Exclude<FoundationDatePreset, "custom"> | FoundationDatePreset,
  policy: FoundationDateTimeDisplayPolicy = {},
  now = new Date()
) {
  if (preset === "custom") return null;
  const today = foundationCalendarDate(now, policy.timeZone);
  switch (preset) {
    case "yesterday": {
      const day = shiftFoundationCalendarDate(today, -1);
      return { from: day, to: day };
    }
    case "last-7-days":
      return { from: shiftFoundationCalendarDate(today, -6), to: today };
    case "last-30-days":
      return { from: shiftFoundationCalendarDate(today, -29), to: today };
    case "last-week": {
      const dayOfWeek = foundationCalendarDateToUtc(today).getUTCDay();
      const daysSinceMonday = (dayOfWeek + 6) % 7;
      const currentMonday = shiftFoundationCalendarDate(today, -daysSinceMonday);
      return { from: shiftFoundationCalendarDate(currentMonday, -7), to: shiftFoundationCalendarDate(currentMonday, -1) };
    }
    case "this-month":
      return { from: `${today.slice(0, 7)}-01`, to: today };
    case "last-month": {
      const currentMonth = foundationCalendarDateToUtc(`${today.slice(0, 7)}-01`);
      const previousMonth = new Date(Date.UTC(currentMonth.getUTCFullYear(), currentMonth.getUTCMonth() - 1, 1));
      return { from: formatFoundationUtcCalendarDate(previousMonth), to: shiftFoundationCalendarDate(formatFoundationUtcCalendarDate(currentMonth), -1) };
    }
    case "year-to-date":
      return { from: `${today.slice(0, 4)}-01-01`, to: today };
    case "today":
    default:
      return { from: today, to: today };
  }
}

function foundationCalendarDate(value: Date, timeZone?: string) {
  const parts = Object.fromEntries(new Intl.DateTimeFormat("en-CA", {
    day: "2-digit",
    month: "2-digit",
    timeZone,
    year: "numeric"
  }).formatToParts(value).filter((part) => part.type !== "literal").map((part) => [part.type, part.value]));
  return `${parts.year}-${parts.month}-${parts.day}`;
}

function foundationCalendarDateToUtc(value: string) {
  const [year, month, day] = value.split("-").map(Number);
  return new Date(Date.UTC(year, month - 1, day));
}

function shiftFoundationCalendarDate(value: string, days: number) {
  const date = foundationCalendarDateToUtc(value);
  date.setUTCDate(date.getUTCDate() + days);
  return formatFoundationUtcCalendarDate(date);
}

function formatFoundationUtcCalendarDate(value: Date) {
  return `${value.getUTCFullYear().toString().padStart(4, "0")}-${(value.getUTCMonth() + 1).toString().padStart(2, "0")}-${value.getUTCDate().toString().padStart(2, "0")}`;
}

function chooseFilterOperator(filter: FoundationDataManifestFilter, configuredOperator?: number): FoundationTableFilterOperatorValue {
  const allowed = (filter.operators ?? []).map(toFoundationTableFilterOperator);
  if (configuredOperator && allowed.includes(configuredOperator as FoundationTableFilterOperatorValue)) {
    return configuredOperator as FoundationTableFilterOperatorValue;
  }
  if (filter.dataType === "String" && allowed.includes(FoundationTableFilterOperator.Contains)) return FoundationTableFilterOperator.Contains;
  const first = allowed.find((value) => value >= 1 && value <= 14);
  return (first ?? FoundationTableFilterOperator.Equals) as FoundationTableFilterOperatorValue;
}

function executeFoundationTableManifest(apiClient: ApiClient): FoundationDataManifestExecutor {
  return async (manifest, request) => {
    if (manifest.kind !== "Table" || !manifest.capabilities.canQuery) {
      throw new Error(`No executor is registered for ${manifest.kind.toLocaleLowerCase()} manifest '${manifest.manifestKey}'.`);
    }
    const result = await queryFoundationTable(apiClient, manifest.manifestKey, request);
    return {
      rows: result.rows ?? [],
      facets: result.facets ?? [],
      totalCount: result.totalCount ?? 0,
      unfilteredTotalCount: result.unfilteredTotalCount,
      skip: result.skip ?? request.skip,
      take: result.take ?? request.take
    };
  };
}

function normalizeFoundationDataWorkbenchResult(result: FoundationDataWorkbenchResult, request: FoundationDataWorkbenchRequest) {
  return {
    rows: Array.isArray(result.rows) ? result.rows : [],
    facets: Array.isArray(result.facets) ? result.facets : [],
    summary: Array.isArray(result.summary)
      ? result.summary.filter((item) => item.key.trim().length > 0 && item.title.trim().length > 0)
      : [],
    filterStatistics: Array.isArray(result.filterStatistics)
      ? result.filterStatistics.filter((item) => typeof item.field === "string" && item.field.trim().length > 0)
      : [],
    totalCount: Number.isFinite(result.totalCount) ? Math.max(0, result.totalCount) : 0,
    unfilteredTotalCount: Number.isSafeInteger(result.unfilteredTotalCount) && (result.unfilteredTotalCount ?? -1) >= 0
      ? result.unfilteredTotalCount
      : undefined,
    skip: Number.isFinite(result.skip) ? Math.max(0, result.skip) : request.skip,
    take: Number.isFinite(result.take) ? Math.max(1, result.take) : request.take
  };
}

function formatFoundationDataWorkbenchSummaryValue(value: string | number | boolean | null) {
  if (value === null) return "—";
  if (typeof value === "boolean") return value ? "Yes" : "No";
  return String(value);
}

function findActionLabel(labels: Record<string, string> | null | undefined, actionKey: string) {
  return Object.entries(labels ?? {}).find(([key]) => keysEqual(key, actionKey))?.[1];
}

function createInitialTableState(manifest?: FoundationDataManifestDefinition): MetronicDataTableState {
  const sorts = (manifest?.sorts ?? [])
    .filter((sort) => sort.defaultDirection === "Asc" || sort.defaultDirection === "Desc")
    .map((sort) => ({ field: sort.field, direction: sort.defaultDirection === "Desc" ? "desc" as const : "asc" as const }));
  return { pageIndex: 0, pageSize: clampTake(manifest?.paging?.defaultTake ?? fallbackTake, manifest), sorts };
}

function normalizeTableStateChange(nextState: MetronicDataTableState, reason: MetronicDataTableStateChangeReason, manifest: FoundationDataManifestDefinition) {
  return {
    ...nextState,
    pageIndex: reason === "search" || reason === "sort" || reason === "pageSize" ? 0 : Math.max(0, nextState.pageIndex),
    pageSize: clampTake(nextState.pageSize, manifest)
  };
}

function createWorkbenchPreferenceManifest(
  manifest: FoundationDataManifestDefinition,
  scope: string
): FoundationTablePreferenceManifest {
  const columns = (manifest.columns ?? [])
    .filter((column) => column.includeInUi !== false)
    .map((column) => ({
      key: column.field,
      visibleByDefault: column.visibleByDefault !== false
    }));
  return {
    scope,
    key: manifest.manifestKey,
    version: `${manifest.version}:workbench-layout-v1`,
    columns,
    defaultPageSize: clampTake(manifest.paging?.defaultTake ?? fallbackTake, manifest),
    pageSizeOptions: createPageSizeOptions(manifest),
    workbenchView: {
      sortFields: (manifest.sorts ?? []).map((sort) => sort.field),
      filterFields: [
        ...(manifest.filters ?? [])
          .filter((filter) => filter.includeInUi !== false
            && !(manifest.facets ?? []).some((facet) => keysEqual(facet.field, filter.field)))
          .map((filter) => ({
            field: filter.field,
            operators: filter.operators.map(toFoundationTableFilterOperator),
            maxValues: filter.maxValues ?? undefined,
            multiple: filter.control === "MultiSelect"
          })),
        ...(manifest.facets ?? []).map((facet) => ({
          field: facet.field,
          operators: [FoundationTableFilterOperator.In],
          optionValues: (facet.options ?? []).map((option) => option.value),
          multiple: facet.multiple !== false
        }))
      ]
    }
  };
}

function applyWorkbenchPreference(
  defaults: MetronicDataTableState,
  preference: FoundationTablePreferenceValue
): MetronicDataTableState {
  const savedSorts = preference.workbenchView && "sorts" in preference.workbenchView
    ? preference.workbenchView.sorts ?? []
    : defaults.sorts;
  return {
    ...defaults,
    pageIndex: 0,
    pageSize: preference.pageSize,
    sorts: savedSorts?.map((sort) => ({ ...sort })),
    layout: {
      columnOrder: [...preference.columnOrder],
      hiddenColumnKeys: [...preference.hiddenColumnKeys],
      pinnedColumnKeys: { ...preference.pinnedColumnKeys }
    }
  };
}

function createWorkbenchPreferenceValue(
  manifest: FoundationTablePreferenceManifest,
  state: MetronicDataTableState,
  savedFilters: FoundationTablePreferenceSavedFilter[]
): FoundationTablePreferenceValue {
  const defaults = createDefaultFoundationTablePreferenceValue(manifest);
  return {
    columnOrder: [...(state.layout?.columnOrder ?? defaults.columnOrder)],
    hiddenColumnKeys: [...(state.layout?.hiddenColumnKeys ?? defaults.hiddenColumnKeys)],
    pinnedColumnKeys: Object.fromEntries(
      Object.entries(state.layout?.pinnedColumnKeys ?? defaults.pinnedColumnKeys)
        .filter((entry): entry is [string, "left" | "right"] => entry[1] === "left" || entry[1] === "right")
    ),
    pageSize: state.pageSize,
    displayMode: defaults.displayMode,
    workbenchView: {
      sorts: (state.sorts ?? []).map((sort) => ({ field: sort.field, direction: sort.direction })),
      savedFilters: savedFilters.map((filter) => ({
        ...filter,
        ...(filter.values ? { values: [...filter.values] } : {})
      }))
    }
  };
}

export function createWorkbenchFilterStateFromPreference(
  manifest: FoundationDataManifestDefinition,
  savedFilters: readonly FoundationTablePreferenceSavedFilter[]
) {
  const filters = createInitialWorkbenchFilterValues(manifest);
  const filterOperators: Record<string, number> = {};
  const facetValues: Record<string, string[]> = {};
  for (const saved of savedFilters) {
    const facet = (manifest.facets ?? []).find((candidate) => keysEqual(candidate.field, saved.field));
    if (facet) {
      if (!facet.options?.length) continue;
      const allowedValues = new Map(facet.options.map((option) => [option.value.toLocaleLowerCase(), option.value]));
      const authorizedValues = (saved.values ?? []).flatMap((value) => {
        const allowed = allowedValues.get(value.toLocaleLowerCase());
        return allowed ? [allowed] : [];
      });
      facetValues[facet.field] = facet.multiple === false
        ? authorizedValues.slice(-1)
        : authorizedValues;
      continue;
    }

    const filter = (manifest.filters ?? []).find((candidate) =>
      candidate.includeInUi !== false && keysEqual(candidate.field, saved.field));
    if (!filter) continue;
    filterOperators[filter.field] = saved.operator;
    filters[filter.field] = saved.value ?? saved.values?.join(", ") ?? "";
  }
  return { facetValues, filterOperators, filters };
}

export function createWorkbenchSavedFilters(
  manifest: FoundationDataManifestDefinition,
  filters: Record<string, string>,
  filterOperators: Record<string, number>,
  facetValues: Record<string, string[]>
): FoundationTablePreferenceSavedFilter[] {
  const savedFacets = (manifest.facets ?? []).flatMap<FoundationTablePreferenceSavedFilter>((facet) => {
    if (!facet.options?.length) return [];
    const allowedValues = new Map(facet.options.map((option) => [option.value.toLocaleLowerCase(), option.value]));
    const selectedValues = (facetValues[facet.field] ?? []).flatMap((value) => {
      const allowed = allowedValues.get(value.toLocaleLowerCase());
      return allowed ? [allowed] : [];
    });
    const values = facet.multiple === false ? selectedValues.slice(-1) : selectedValues;
    return values.length > 0
      ? [{ field: facet.field, operator: FoundationTableFilterOperator.In, values }]
      : [];
  });
  const facetFields = new Set((manifest.facets ?? []).map((facet) => facet.field.toLocaleLowerCase()));
  const savedFilters = (manifest.filters ?? []).flatMap<FoundationTablePreferenceSavedFilter>((filter) => {
    if (filter.includeInUi === false || facetFields.has(filter.field.toLocaleLowerCase())) return [];
    const operator = chooseFilterOperator(filter, filterOperators[filter.field]);
    const value = filters[filter.field]?.trim() ?? "";
    if (!value && operator !== FoundationTableFilterOperator.IsNull
      && operator !== FoundationTableFilterOperator.IsNotNull) return [];
    return [{ field: filter.field, operator, ...(value ? { value } : {}) }];
  });
  return [...savedFilters, ...savedFacets];
}

export function resolveWorkbenchFacetSelection(
  currentValues: readonly string[],
  nextValues: readonly string[],
  multiple: boolean
) {
  if (multiple || nextValues.length <= 1) return [...nextValues];
  const current = new Set(currentValues.map((value) => value.toLocaleLowerCase()));
  const newlySelected = nextValues.find((value) => !current.has(value.toLocaleLowerCase()));
  return newlySelected ? [newlySelected] : nextValues.slice(-1);
}

function createWorkbenchColumnProjection(
  manifest: FoundationDataManifestDefinition | undefined,
  layout: MetronicDataTableLayoutState | undefined
) {
  const columns = (manifest?.columns ?? []).filter((column) => column.includeInUi !== false);
  const availableColumnKeys = columns.map((column) => column.field);
  const available = new Set(availableColumnKeys);
  const columnOrder = [
    ...(layout?.columnOrder ?? []),
    ...availableColumnKeys
  ].filter((key, index, values) => available.has(key) && values.indexOf(key) === index);
  const hidden = new Set(
    layout?.hiddenColumnKeys ?? columns
      .filter((column) => column.visibleByDefault === false)
      .map((column) => column.field)
  );
  const visible = columnOrder.filter((key) => !hidden.has(key));
  const pinned = layout?.pinnedColumnKeys ?? {};
  const renderedVisibleColumnKeys = [
    ...visible.filter((key) => pinned[key] === "left"),
    ...visible.filter((key) => pinned[key] !== "left" && pinned[key] !== "right"),
    ...visible.filter((key) => pinned[key] === "right")
  ];
  return {
    availableColumnKeys,
    visibleColumnKeys: renderedVisibleColumnKeys
  };
}

function clampTake(value: number, manifest?: FoundationDataManifestDefinition) {
  const maximum = Math.max(1, manifest?.paging?.maxTake ?? 100);
  return Math.min(maximum, Math.max(1, Number.isFinite(value) ? Math.floor(value) : fallbackTake));
}

function createPageSizeOptions(manifest: FoundationDataManifestDefinition) {
  const maximum = Math.max(1, manifest.paging?.maxTake ?? 100);
  return [...new Set([10, 25, 50, 100, manifest.paging?.defaultTake ?? fallbackTake].filter((value) => value > 0 && value <= maximum))]
    .sort((left, right) => left - right);
}

export function createFacetOptions(
  field: string,
  configured: readonly { value: string; label: string }[],
  results: FoundationTableFacetResult[],
  selectedValues: readonly string[] = []
) {
  const result = results.find((facet) => keysEqual(facet.field, field));
  const byValue = new Map(
    (result?.values ?? [])
      .filter((value) => value.value !== undefined && value.value !== null)
      .map((value) => [String(value.value), value])
  );
  const configuredValues = new Set(configured.map((option) => option.value));
  const knownValues = new Set([...configuredValues, ...byValue.keys()]);
  return [
    ...configured.map((option) => ({
      value: option.value,
      label: option.label,
      count: byValue.get(option.value)?.count
    })),
    ...[...byValue.entries()]
      .filter(([value]) => !configuredValues.has(value))
      .map(([value, option]) => ({ value, label: option.label || value, count: option.count })),
    ...selectedValues
      .filter((value, index) => value && selectedValues.indexOf(value) === index && !knownValues.has(value))
      .map((value) => ({ value, label: value, count: undefined }))
  ];
}

function toFoundationTableFilterOperator(value: FoundationDataManifestFilterOperator | number): FoundationTableFilterOperatorValue {
  if (typeof value === "number") return value as FoundationTableFilterOperatorValue;
  return ({
    Equals: 1,
    NotEquals: 2,
    Contains: 3,
    StartsWith: 4,
    EndsWith: 5,
    GreaterThan: 6,
    GreaterOrEqual: 7,
    LessThan: 8,
    LessOrEqual: 9,
    In: 10,
    NotIn: 11,
    IsNull: 12,
    IsNotNull: 13,
    Between: 14
  } as const)[value];
}

function toFoundationTableFieldDataType(value: FoundationDataManifestFieldDataType | number): MetronicTableQueryFieldDataType {
  if (typeof value === "number") return value as MetronicTableQueryFieldDataType;
  return ({
    String: 1,
    Integer: 2,
    Long: 3,
    Decimal: 4,
    Boolean: 5,
    Date: 6,
    DateTime: 7,
    Guid: 8,
    Json: 9,
    Other: 99
  } as const)[value];
}

function filterOperatorLabel(operator: number) {
  return ({
    1: "Equals",
    2: "Does not equal",
    3: "Contains",
    4: "Starts with",
    5: "Ends with",
    6: "Greater than",
    7: "Greater than or equal",
    8: "Less than",
    9: "Less than or equal",
    10: "In list",
    11: "Not in list",
    12: "Is empty",
    13: "Is not empty",
    14: "Between"
  } as Record<number, string>)[operator] ?? `Operator ${operator}`;
}

function toWorkbenchErrorMessage(error: unknown, fallback: string) {
  if (error instanceof ApiError && error.status === 403) return "You no longer have permission to use this data manifest.";
  if (error instanceof ApiError && error.status === 404) return "This data manifest is not available to your account.";
  if (error instanceof Error && error.message) return getApiErrorMessage(error);
  return fallback;
}

function keysEqual(left?: string | null, right?: string | null) {
  return left?.toLocaleLowerCase() === right?.toLocaleLowerCase();
}

function createPreferenceTargetKey(scope: string, manifestKey: string) {
  return `${scope.trim().toLocaleLowerCase()}\u0000${manifestKey.trim().toLocaleLowerCase()}`;
}

function safeId(value: string) {
  return value.replace(/[^a-zA-Z0-9_-]/g, "-");
}

function createManifestRowKey(
  manifest: FoundationDataManifestDefinition | undefined,
  row: Record<string, unknown>,
  rowIndex: number
) {
  const values = (manifest?.keyFields ?? [])
    .map((field) => row[field])
    .filter((value) => value !== undefined && value !== null);
  return values.length > 0
    ? values.map((value) => String(value)).join("|")
    : `row-${rowIndex}`;
}

function createLiveCellKey(rowKey: string, columnKey: string) {
  return JSON.stringify([rowKey, columnKey]);
}

function emphasizeChangedLiveCells(
  manifest: FoundationDataManifestDefinition,
  previous: FoundationDataWorkbenchResult,
  next: FoundationDataWorkbenchResult,
  durationMs: number,
  timeoutRef: { current: number | null },
  setCellKeys: (keys: ReadonlySet<string>) => void
) {
  if (timeoutRef.current !== null) {
    window.clearTimeout(timeoutRef.current);
    timeoutRef.current = null;
  }
  const previousRows = new Map(previous.rows.map((row, rowIndex) => [
    createManifestRowKey(manifest, row, rowIndex),
    row
  ]));
  const changed = new Set<string>();
  next.rows.forEach((row, rowIndex) => {
    const rowKey = createManifestRowKey(manifest, row, rowIndex);
    const previousRow = previousRows.get(rowKey);
    if (!previousRow) return;
    manifest.columns.forEach((column) => {
      if (!liveCellValuesEqual(previousRow[column.field], row[column.field])) {
        changed.add(createLiveCellKey(rowKey, column.field));
      }
    });
  });
  setCellKeys(changed);
  if (changed.size === 0) return;

  const boundedDuration = Math.min(30_000, Math.max(500, durationMs));
  timeoutRef.current = window.setTimeout(() => {
    timeoutRef.current = null;
    setCellKeys(new Set());
  }, boundedDuration);
}

function clearLiveCellEmphasis(
  timeoutRef: { current: number | null },
  setCellKeys: (keys: ReadonlySet<string>) => void
) {
  if (timeoutRef.current !== null) {
    window.clearTimeout(timeoutRef.current);
    timeoutRef.current = null;
  }
  setCellKeys(new Set());
}

function liveCellValuesEqual(left: unknown, right: unknown) {
  if (Object.is(left, right)) return true;
  if (left === null || right === null || typeof left !== "object" || typeof right !== "object") return false;
  try {
    return JSON.stringify(left) === JSON.stringify(right);
  } catch {
    return false;
  }
}

function actionLabel(kind: FoundationDataManifestAction["kind"]) {
  return ({
    Query: "Query",
    Run: "Run",
    Export: "Export",
    Import: "Import",
    Edit: "Edit",
    Insert: "Add",
    Delete: "Delete",
    Empty: "Empty",
    Open: "Open"
  } as const)[kind];
}

function fixedToolbarActionOrder(kind: FoundationDataManifestAction["kind"]) {
  return ({ Insert: 1, Export: 2, Import: 3, Empty: 4 } as Partial<Record<FoundationDataManifestAction["kind"], number>>)[kind]
    ?? 100;
}

function dataActionKind(kind: FoundationDataManifestAction["kind"]) {
  return ({
    Delete: "remove",
    Edit: "edit",
    Empty: "empty",
    Export: "export",
    Import: "import",
    Insert: "add",
    Open: "open",
    Query: "query",
    Run: "run"
  } as const)[kind];
}

function dataActionPriority(kind: FoundationDataManifestAction["kind"]): MetronicActionPriority {
  if (kind === "Insert") return "primary";
  if (kind === "Delete" || kind === "Empty") return "destructive";
  return "neutral";
}
