import type { FoundationTableQuerySortDirection, FoundationTableQuerySortState } from "./tableQueryTypes";

export type FoundationTableUrlFilterState = Record<string, string[]>;

export type FoundationTableUrlState = {
  searchText: string;
  filters: FoundationTableUrlFilterState;
  sorts: FoundationTableQuerySortState[];
  pageIndex: number;
};

export type FoundationTableUrlStateManifest = {
  filterFields?: readonly string[];
  filterOptions?: Record<string, readonly string[]>;
  sortFields?: readonly string[];
  defaultState?: Partial<FoundationTableUrlState>;
  maxSearchLength?: number;
  maxFilterValuesPerField?: number;
  maxFilterValueLength?: number;
  maxSorts?: number;
  pageCount?: number;
};

export type FoundationTableUrlStateSerializeOptions = {
  omitDefaults?: boolean;
};

const searchParamName = "q";
const filterPrefix = "f.";
const sortParamName = "sort";
const pageParamName = "page";
const defaultMaxSearchLength = 200;
const defaultMaxFilterValuesPerField = 20;
const defaultMaxFilterValueLength = 200;
const defaultMaxSorts = 5;

export function createDefaultFoundationTableUrlState(
  manifest: FoundationTableUrlStateManifest = {}
): FoundationTableUrlState {
  return normalizeFoundationTableUrlState(
    {
      searchText: manifest.defaultState?.searchText ?? "",
      filters: manifest.defaultState?.filters ?? {},
      sorts: manifest.defaultState?.sorts ?? [],
      pageIndex: manifest.defaultState?.pageIndex ?? 0
    },
    { ...manifest, defaultState: undefined }
  );
}

export function parseFoundationTableUrlState(
  query: string | URLSearchParams,
  manifest: FoundationTableUrlStateManifest = {}
): FoundationTableUrlState {
  const params = toSearchParams(query);
  const defaults = createDefaultFoundationTableUrlState(manifest);
  const filters = { ...defaults.filters };
  const searchValues = params.getAll(searchParamName);
  const searchText = normalizeSearchText(
    searchValues.length > 0 ? searchValues[searchValues.length - 1] : defaults.searchText,
    manifest
  );
  const filterFields = createAllowedFieldSet(manifest.filterFields, Object.keys(defaults.filters), Object.keys(manifest.filterOptions ?? {}));
  const explicitFilterValues = new Map<string, string[]>();

  for (const [name, value] of params.entries()) {
    if (!name.startsWith(filterPrefix)) {
      continue;
    }

    const field = name.slice(filterPrefix.length).trim();
    if (!filterFields.has(field)) {
      continue;
    }

    explicitFilterValues.set(field, [...(explicitFilterValues.get(field) ?? []), ...splitFilterValues(value)]);
  }

  for (const [field, values] of explicitFilterValues.entries()) {
    filters[field] = normalizeFilterValues(field, values, manifest);
  }

  const sortValues = params.getAll(sortParamName);
  const sorts = sortValues.length > 0
    ? normalizeSorts(parseSortValues(sortValues), manifest, defaults.sorts)
    : defaults.sorts;
  const pageIndex = normalizePageIndex(lastValue(params.getAll(pageParamName)), defaults.pageIndex, manifest);

  return {
    searchText,
    filters: removeEmptyFilters(filters),
    sorts,
    pageIndex
  };
}

export function serializeFoundationTableUrlState(
  state: Partial<FoundationTableUrlState>,
  manifest: FoundationTableUrlStateManifest = {},
  options: FoundationTableUrlStateSerializeOptions = {}
) {
  const omitDefaults = options.omitDefaults ?? true;
  const normalized = normalizeFoundationTableUrlState(state, manifest);
  const defaults = createDefaultFoundationTableUrlState(manifest);
  const params = new URLSearchParams();

  if (normalized.searchText && (!omitDefaults || normalized.searchText !== defaults.searchText)) {
    params.set(searchParamName, normalized.searchText);
  }

  for (const field of Object.keys(normalized.filters).sort(compareText)) {
    const values = normalized.filters[field] ?? [];
    const defaultValues = defaults.filters[field] ?? [];
    if (values.length === 0 || (omitDefaults && arraysEqual(values, defaultValues))) {
      continue;
    }

    params.set(`${filterPrefix}${field}`, values.join(","));
  }

  if (normalized.sorts.length > 0 && (!omitDefaults || !sortsEqual(normalized.sorts, defaults.sorts))) {
    params.set(
      sortParamName,
      normalized.sorts.map((sort) => `${sort.field}:${sort.direction}`).join(",")
    );
  }

  if (normalized.pageIndex > 0 && (!omitDefaults || normalized.pageIndex !== defaults.pageIndex)) {
    params.set(pageParamName, String(normalized.pageIndex + 1));
  }

  return params.toString();
}

export function normalizeFoundationTableUrlState(
  state: Partial<FoundationTableUrlState>,
  manifest: FoundationTableUrlStateManifest = {}
): FoundationTableUrlState {
  const defaults = manifest.defaultState
    ? normalizeFoundationTableUrlState({ ...manifest.defaultState }, { ...manifest, defaultState: undefined })
    : {
        searchText: "",
        filters: {},
        sorts: [],
        pageIndex: 0
      };
  const filterFields = createAllowedFieldSet(
    manifest.filterFields,
    Object.keys(defaults.filters),
    Object.keys(state.filters ?? {}),
    Object.keys(manifest.filterOptions ?? {})
  );
  const filters: FoundationTableUrlFilterState = {};

  for (const field of filterFields) {
    const values = normalizeFilterValues(field, state.filters?.[field] ?? defaults.filters[field] ?? [], manifest);
    if (values.length > 0) {
      filters[field] = values;
    }
  }

  return {
    searchText: normalizeSearchText(state.searchText ?? defaults.searchText, manifest),
    filters,
    sorts: normalizeSorts(state.sorts ?? defaults.sorts, manifest, defaults.sorts),
    pageIndex: clampPageIndex(Number.isFinite(state.pageIndex) ? Math.trunc(state.pageIndex ?? 0) : defaults.pageIndex, manifest)
  };
}

export function resetFoundationTableUrlState(
  manifest: FoundationTableUrlStateManifest = {}
): FoundationTableUrlState {
  return createDefaultFoundationTableUrlState(manifest);
}

function toSearchParams(query: string | URLSearchParams) {
  if (query instanceof URLSearchParams) {
    return new URLSearchParams(query);
  }

  const withoutHash = query.split("#", 1)[0] ?? "";
  const searchStart = withoutHash.indexOf("?");
  const normalized = searchStart >= 0 ? withoutHash.slice(searchStart + 1) : withoutHash.replace(/^\?/, "");
  return new URLSearchParams(normalized);
}

function normalizeSearchText(value: string | undefined, manifest: FoundationTableUrlStateManifest) {
  return String(value ?? "").trim().slice(0, manifest.maxSearchLength ?? defaultMaxSearchLength);
}

function splitFilterValues(value: string) {
  return value
    .split(",")
    .map((item) => item.trim())
    .filter(Boolean);
}

function normalizeFilterValues(
  field: string,
  values: readonly string[],
  manifest: FoundationTableUrlStateManifest
) {
  const allowedValues = manifest.filterOptions?.[field]
    ? new Set(manifest.filterOptions[field].map((value) => value.trim()).filter(Boolean))
    : null;
  const maxLength = manifest.maxFilterValueLength ?? defaultMaxFilterValueLength;
  const maxValues = manifest.maxFilterValuesPerField ?? defaultMaxFilterValuesPerField;
  const normalized = values
    .map((value) => value.trim().slice(0, maxLength))
    .filter((value) => value && (!allowedValues || allowedValues.has(value)))
    .sort(compareText);

  return [...new Set(normalized)].slice(0, maxValues);
}

function parseSortValues(values: readonly string[]) {
  return values.flatMap((value) =>
    value
      .split(",")
      .map((item) => item.trim())
      .filter(Boolean)
      .map((item) => {
        const [field, direction] = item.split(":");
        return {
          field: field?.trim() ?? "",
          direction: direction?.trim() as FoundationTableQuerySortDirection
        };
      })
  );
}

function normalizeSorts(
  sorts: readonly FoundationTableQuerySortState[],
  manifest: FoundationTableUrlStateManifest,
  fallbackSorts: readonly FoundationTableQuerySortState[] = []
) {
  const sortFields = createAllowedFieldSet(manifest.sortFields, fallbackSorts.map((sort) => sort.field));
  const maxSorts = manifest.maxSorts ?? defaultMaxSorts;
  const seen = new Set<string>();
  const normalized: FoundationTableQuerySortState[] = [];

  for (const sort of sorts) {
    const field = sort.field?.trim();
    if (!field || seen.has(field) || !sortFields.has(field)) {
      continue;
    }

    const direction = sort.direction === "desc" ? "desc" : sort.direction === "asc" ? "asc" : null;
    if (!direction) {
      continue;
    }

    normalized.push({ field, direction });
    seen.add(field);
    if (normalized.length >= maxSorts) {
      break;
    }
  }

  return normalized;
}

function normalizePageIndex(
  rawValue: string | undefined,
  defaultPageIndex: number,
  manifest: FoundationTableUrlStateManifest
) {
  if (!rawValue) {
    return clampPageIndex(defaultPageIndex, manifest);
  }

  const pageNumber = Number.parseInt(rawValue, 10);
  if (!Number.isFinite(pageNumber)) {
    return clampPageIndex(defaultPageIndex, manifest);
  }

  return clampPageIndex(pageNumber - 1, manifest);
}

function clampPageIndex(pageIndex: number, manifest: FoundationTableUrlStateManifest) {
  const minPageIndex = Math.max(0, Math.trunc(pageIndex));
  if (!manifest.pageCount || manifest.pageCount <= 0) {
    return minPageIndex;
  }

  return Math.min(minPageIndex, manifest.pageCount - 1);
}

function createAllowedFieldSet(...fieldGroups: Array<readonly string[] | undefined>) {
  return new Set(
    fieldGroups
      .flatMap((fields) => fields ?? [])
      .map((field) => field.trim())
      .filter(Boolean)
  );
}

function removeEmptyFilters(filters: FoundationTableUrlFilterState) {
  return Object.fromEntries(Object.entries(filters).filter(([, values]) => values.length > 0));
}

function lastValue(values: readonly string[]) {
  return values.length > 0 ? values[values.length - 1] : undefined;
}

function compareText(left: string, right: string) {
  return left.localeCompare(right, "en");
}

function arraysEqual(left: readonly string[], right: readonly string[]) {
  return left.length === right.length && left.every((value, index) => value === right[index]);
}

function sortsEqual(left: readonly FoundationTableQuerySortState[], right: readonly FoundationTableQuerySortState[]) {
  return (
    left.length === right.length &&
    left.every((sort, index) => sort.field === right[index]?.field && sort.direction === right[index]?.direction)
  );
}
