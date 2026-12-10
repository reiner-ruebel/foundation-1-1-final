import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { ApiClient } from "../api/apiClient";
import { ApiError, getApiErrorMessage } from "../api/apiErrors";
import { queryFoundationTable } from "./tableQueryClient";
import { createFoundationTableQueryRequest } from "./tableQueryRequest";
import type {
  FoundationTableFacetResult,
  FoundationTableQueryFacetConfig,
  FoundationTableQueryFacetControl,
  FoundationTableQueryResult,
  FoundationTableQuerySortState,
  FoundationTableRow
} from "./tableQueryTypes";

const defaultTake = 25;
const defaultDebounceMs = 300;

export type UseFoundationTableQueryPageOptions<TItem extends { id: string }> = {
  apiClient: ApiClient;
  tableKey: string;
  mapRow: (row: FoundationTableRow) => TItem;
  getItem?: (item: TItem) => Promise<TItem>;
  facets?: FoundationTableQueryFacetConfig[];
  defaultSort?: FoundationTableQuerySortState | null;
  take?: number;
  debounceMs?: number;
  searchPlaceholder?: string;
};

export function useFoundationTableQueryPage<TItem extends { id: string }>({
  apiClient,
  tableKey,
  mapRow,
  getItem,
  facets = [],
  defaultSort = null,
  take: configuredTake = defaultTake,
  debounceMs = defaultDebounceMs,
  searchPlaceholder
}: UseFoundationTableQueryPageOptions<TItem>) {
  const [items, setItems] = useState<TItem[]>([]);
  const [selectedItem, setSelectedItem] = useState<TItem | null>(null);
  const [totalCount, setTotalCount] = useState(0);
  const [skip, setSkip] = useState(0);
  const [take] = useState(configuredTake);
  const [searchText, setSearchText] = useState("");
  const [debouncedSearchText, setDebouncedSearchText] = useState("");
  const [selectedFacetValues, setSelectedFacetValues] = useState(() => getDefaultFacetValues(facets));
  const [sort, setSort] = useState<FoundationTableQuerySortState | null>(defaultSort);
  const [result, setResult] = useState<FoundationTableQueryResult | null>(null);
  const [isLoading, setIsLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [isForbidden, setIsForbidden] = useState(false);
  const [refreshNonce, setRefreshNonce] = useState(0);
  const loadId = useRef(0);

  useEffect(() => {
    const timeoutId = window.setTimeout(() => {
      setDebouncedSearchText(searchText);
    }, debounceMs);

    return () => window.clearTimeout(timeoutId);
  }, [debounceMs, searchText]);

  const load = useCallback(async () => {
    const currentLoadId = loadId.current + 1;
    loadId.current = currentLoadId;
    setIsLoading(true);
    setError(null);
    setIsForbidden(false);

    try {
      const queryResult = await queryFoundationTable(
        apiClient,
        tableKey,
        createFoundationTableQueryRequest({
          searchText: debouncedSearchText,
          skip,
          take,
          sort,
          facets,
          selectedFacetValues
        })
      );

      if (currentLoadId !== loadId.current) {
        return;
      }

      const mappedItems = (queryResult.rows ?? []).map(mapRow);
      setResult(queryResult);
      setItems(mappedItems);
      setTotalCount(queryResult.totalCount ?? mappedItems.length);
      setSelectedItem((current) =>
        current ? mappedItems.find((item) => item.id === current.id) ?? mappedItems[0] ?? null : mappedItems[0] ?? null
      );
    } catch (loadError) {
      if (currentLoadId !== loadId.current) {
        return;
      }

      setResult(null);
      setItems([]);
      setTotalCount(0);
      setSelectedItem(null);
      setIsForbidden(loadError instanceof ApiError && loadError.status === 403);
      setError(toTableQueryErrorMessage(loadError));
    } finally {
      if (currentLoadId === loadId.current) {
        setIsLoading(false);
      }
    }
  }, [apiClient, debouncedSearchText, facets, mapRow, selectedFacetValues, skip, sort, tableKey, take]);

  useEffect(() => {
    void load();
  }, [load, refreshNonce]);

  const select = useCallback(
    async (item: TItem) => {
      setSelectedItem(item);
      if (!item.id || !getItem) {
        return;
      }

      try {
        setSelectedItem(await getItem(item));
      } catch {
        setSelectedItem(item);
      }
    },
    [getItem]
  );

  const changeSearchText = useCallback((value: string) => {
    setSearchText(value);
    setSkip(0);
  }, []);

  const changeFacetValue = useCallback((field: string, value: string) => {
    setSelectedFacetValues((current) => ({ ...current, [field]: value }));
    setSkip(0);
  }, []);

  const clearFilters = useCallback(() => {
    setSelectedFacetValues(getDefaultFacetValues(facets));
    setSkip(0);
  }, [facets]);

  const changeSort = useCallback((field: string) => {
    setSort((current) => ({
      field,
      direction: current?.field === field && current.direction === "asc" ? "desc" : "asc"
    }));
    setSkip(0);
  }, []);

  const queryControlProps = useMemo(
    () => ({
      searchText,
      searchPlaceholder,
      facets: createFacetControls(facets, result?.facets ?? [], selectedFacetValues),
      isLoading,
      hasActiveFilters: hasActiveFacetFilters(facets, selectedFacetValues),
      onSearchTextChange: changeSearchText,
      onFacetValueChange: changeFacetValue,
      onClearFilters: clearFilters,
      onRefresh: () => setRefreshNonce((current) => current + 1)
    }),
    [
      changeFacetValue,
      changeSearchText,
      clearFilters,
      facets,
      isLoading,
      result?.facets,
      searchPlaceholder,
      searchText,
      selectedFacetValues
    ]
  );

  return {
    items,
    selectedItem,
    totalCount,
    skip,
    take,
    searchText,
    includeDeleted: false,
    isLoading,
    isForbidden,
    error,
    sortField: sort?.field ?? null,
    sortDirection: sort?.direction ?? null,
    queryControlProps,
    onSearchTextChange: changeSearchText,
    onIncludeDeletedChange: () => undefined,
    onRefresh: () => setRefreshNonce((current) => current + 1),
    onSelect: (item: TItem) => {
      void select(item);
    },
    onSortChange: changeSort,
    onNextPage: () => setSkip((current) => current + take),
    onPreviousPage: () => setSkip((current) => Math.max(0, current - take))
  };
}

function getDefaultFacetValues(facets: FoundationTableQueryFacetConfig[]) {
  return Object.fromEntries(facets.map((facet) => [facet.field, facet.defaultValue ?? ""]));
}

function hasActiveFacetFilters(facets: FoundationTableQueryFacetConfig[], values: Record<string, string>) {
  return facets.some((facet) => (values[facet.field] ?? "") !== (facet.defaultValue ?? ""));
}

function createFacetControls(
  configs: FoundationTableQueryFacetConfig[],
  results: FoundationTableFacetResult[],
  selectedValues: Record<string, string>
): FoundationTableQueryFacetControl[] {
  return configs.map((config) => {
    const facetResult = results.find((facet) => facet.field === config.field);
    const configuredOptions = config.options ?? [];
    const configuredValues = new Set(configuredOptions.map((option) => option.value));
    const resultOptions =
      facetResult?.values
        ?.map((value) => ({
          value: String(value.value ?? ""),
          label: `${value.label || value.value || "Unspecified"} (${value.count ?? 0})`
        }))
        .filter((option) => option.value && !configuredValues.has(option.value)) ?? [];

    return {
      field: config.field,
      label: config.label ?? facetResult?.title ?? config.field,
      allLabel: config.allLabel ?? `All ${config.label ?? facetResult?.title ?? config.field}`,
      selectedValue: selectedValues[config.field] ?? config.defaultValue ?? "",
      options: [...configuredOptions, ...resultOptions]
    };
  });
}

function toTableQueryErrorMessage(error: unknown) {
  if (error instanceof ApiError) {
    const problem = error.problem as { title?: string; detail?: string; message?: string; errors?: Record<string, string[]> } | undefined;
    const fieldErrors = problem?.errors
      ? Object.entries(problem.errors)
          .map(([field, messages]) => `${field}: ${messages.join(", ")}`)
          .join("; ")
      : null;
    const controlledMessage = problem?.message || problem?.detail || problem?.title;

    if (error.status === 403) {
      return controlledMessage || "You do not have permission to query this Foundation table.";
    }

    if (error.status === 404) {
      return controlledMessage || "This Foundation table is not available from the current API.";
    }

    return [controlledMessage, fieldErrors].filter(Boolean).join(" ") || getApiErrorMessage(error);
  }

  return getApiErrorMessage(error);
}
