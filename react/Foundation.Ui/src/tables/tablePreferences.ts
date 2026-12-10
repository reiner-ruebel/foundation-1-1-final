import {
  createDefaultFoundationTableUrlState,
  normalizeFoundationTableUrlState,
  type FoundationTableUrlFilterState,
  type FoundationTableUrlState,
  type FoundationTableUrlStateManifest
} from "./tableUrlState";
import type { FoundationTableQuerySortState } from "./tableQueryTypes";

export type FoundationTablePreferenceColumnPin = "left" | "right";

export type FoundationTablePreferenceColumn = {
  key: string;
  visibleByDefault?: boolean;
  defaultPin?: FoundationTablePreferenceColumnPin | null;
};

export type FoundationTablePreferenceSort = {
  field: string;
  direction: "asc" | "desc";
};

export type FoundationTablePreferenceSavedFilter = {
  field: string;
  operator: number;
  value?: string;
  values?: string[];
};

export type FoundationTablePreferenceWorkbenchManifest = {
  sortFields?: readonly string[];
  filterFields?: readonly {
    field: string;
    operators?: readonly number[];
    optionValues?: readonly string[];
    multiple?: boolean;
    maxValues?: number;
  }[];
};

export type FoundationTablePreferenceWorkbenchView = {
  sorts?: FoundationTablePreferenceSort[];
  savedFilters?: FoundationTablePreferenceSavedFilter[];
};

export type FoundationTablePreferenceManifest = {
  scope: string;
  key: string;
  version: string;
  columns: readonly FoundationTablePreferenceColumn[];
  defaultPageSize: number;
  pageSizeOptions?: readonly number[];
  defaultDisplayMode?: string | null;
  displayModes?: readonly string[];
  workbenchView?: FoundationTablePreferenceWorkbenchManifest;
};

export type FoundationTablePreferenceValue = {
  columnOrder: string[];
  hiddenColumnKeys: string[];
  pinnedColumnKeys: Record<string, FoundationTablePreferenceColumnPin>;
  pageSize: number;
  displayMode: string | null;
  workbenchView?: FoundationTablePreferenceWorkbenchView;
};

export type FoundationTableSavedPreference = {
  scope?: string | null;
  key?: string | null;
  version?: string | null;
  value?: unknown;
};

export type FoundationTablePreferenceNormalizationResult = {
  value: FoundationTablePreferenceValue;
  isCompatible: boolean;
  reason: "default" | "saved" | "version-mismatch" | "invalid-value";
};

export type FoundationTableLayeredState = FoundationTablePreferenceValue & FoundationTableUrlState;

export type FoundationTableLayeredStateInput = {
  preferenceManifest: FoundationTablePreferenceManifest;
  urlManifest?: FoundationTableUrlStateManifest;
  savedPreference?: FoundationTableSavedPreference | null;
  urlState?: Partial<FoundationTableUrlState>;
  liveState?: Partial<FoundationTableLayeredState>;
};

export function createDefaultFoundationTablePreferenceValue(
  manifest: FoundationTablePreferenceManifest
): FoundationTablePreferenceValue {
  const manifestColumns = normalizeManifestColumns(manifest.columns);
  return {
    columnOrder: manifestColumns.map((column) => column.key),
    hiddenColumnKeys: manifestColumns
      .filter((column) => column.visibleByDefault === false)
      .map((column) => column.key)
      .sort(compareText),
    pinnedColumnKeys: Object.fromEntries(
      manifestColumns.flatMap((column) =>
        column.defaultPin === "left" || column.defaultPin === "right"
          ? ([[column.key, column.defaultPin]] satisfies Array<[string, FoundationTablePreferenceColumnPin]>)
          : []
      )
    ),
    pageSize: normalizePageSize(manifest.defaultPageSize, manifest),
    displayMode: normalizeDisplayMode(manifest.defaultDisplayMode ?? null, manifest),
    ...(manifest.workbenchView ? { workbenchView: {} } : {})
  };
}

export function normalizeFoundationTablePreferenceValue(
  manifest: FoundationTablePreferenceManifest,
  savedPreference?: FoundationTableSavedPreference | null
): FoundationTablePreferenceNormalizationResult {
  const defaults = createDefaultFoundationTablePreferenceValue(manifest);
  if (!savedPreference) {
    return { value: defaults, isCompatible: true, reason: "default" };
  }

  if (savedPreference.version !== manifest.version) {
    return { value: defaults, isCompatible: false, reason: "version-mismatch" };
  }

  if (!isRecord(savedPreference.value)) {
    return { value: defaults, isCompatible: false, reason: "invalid-value" };
  }

  return {
    value: normalizePreferenceRecord(manifest, savedPreference.value, defaults),
    isCompatible: true,
    reason: "saved"
  };
}

export function createFoundationTablePreferenceSaveRequest(
  manifest: FoundationTablePreferenceManifest,
  value: Partial<FoundationTablePreferenceValue>
) {
  return {
    version: manifest.version,
    value: normalizePreferenceRecord(manifest, value, createDefaultFoundationTablePreferenceValue(manifest))
  };
}

export function resetFoundationTablePreferenceValue(
  manifest: FoundationTablePreferenceManifest
): FoundationTablePreferenceValue {
  return createDefaultFoundationTablePreferenceValue(manifest);
}

export function layerFoundationTableState({
  preferenceManifest,
  urlManifest = {},
  savedPreference,
  urlState,
  liveState
}: FoundationTableLayeredStateInput): FoundationTableLayeredState {
  const preference = normalizeFoundationTablePreferenceValue(preferenceManifest, savedPreference).value;
  const url = urlState
    ? normalizeFoundationTableUrlState(urlState, urlManifest)
    : createDefaultFoundationTableUrlState(urlManifest);

  return {
    columnOrder: liveState?.columnOrder ?? preference.columnOrder,
    hiddenColumnKeys: liveState?.hiddenColumnKeys ?? preference.hiddenColumnKeys,
    pinnedColumnKeys: liveState?.pinnedColumnKeys ?? preference.pinnedColumnKeys,
    pageSize: liveState?.pageSize ?? preference.pageSize,
    displayMode: liveState?.displayMode ?? preference.displayMode,
    searchText: liveState?.searchText ?? url.searchText,
    filters: liveState?.filters ?? url.filters,
    sorts: liveState?.sorts ?? url.sorts,
    pageIndex: liveState?.pageIndex ?? url.pageIndex
  };
}

export function createFoundationTablePreferenceSavedRecord(
  manifest: FoundationTablePreferenceManifest,
  value: Partial<FoundationTablePreferenceValue>
): FoundationTableSavedPreference {
  return {
    scope: manifest.scope,
    key: manifest.key,
    ...createFoundationTablePreferenceSaveRequest(manifest, value)
  };
}

function normalizePreferenceRecord(
  manifest: FoundationTablePreferenceManifest,
  record: Record<string, unknown>,
  defaults: FoundationTablePreferenceValue
): FoundationTablePreferenceValue {
  const manifestColumns = normalizeManifestColumns(manifest.columns);
  const manifestKeys = new Set(manifestColumns.map((column) => column.key));
  const savedOrder = readStringArray(record.columnOrder).filter((key) => manifestKeys.has(key));
  const hiddenKeys = new Set(readStringArray(record.hiddenColumnKeys).filter((key) => manifestKeys.has(key)));
  const savedPinRecord = isRecord(record.pinnedColumnKeys) ? record.pinnedColumnKeys : {};
  const workbenchView = normalizeWorkbenchView(manifest.workbenchView, record.workbenchView);
  const savedKeys = new Set([
    ...savedOrder,
    ...hiddenKeys,
    ...Object.keys(savedPinRecord).filter((key) => manifestKeys.has(key))
  ]);

  const columnOrder = [
    ...unique(savedOrder),
    ...manifestColumns.map((column) => column.key).filter((key) => !savedOrder.includes(key))
  ];
  const hiddenColumnKeys = manifestColumns
    .filter((column) => {
      if (savedKeys.has(column.key)) {
        return hiddenKeys.has(column.key);
      }

      return column.visibleByDefault === false;
    })
    .map((column) => column.key)
    .sort(compareText);
  const pinnedColumnKeys: Record<string, FoundationTablePreferenceColumnPin> = {};

  for (const column of manifestColumns) {
    const savedPin = savedPinRecord[column.key];
    if (savedKeys.has(column.key)) {
      if (savedPin === "left" || savedPin === "right") {
        pinnedColumnKeys[column.key] = savedPin;
      }
      continue;
    }

    if (column.defaultPin === "left" || column.defaultPin === "right") {
      pinnedColumnKeys[column.key] = column.defaultPin;
    }
  }

  return {
    columnOrder,
    hiddenColumnKeys,
    pinnedColumnKeys,
    pageSize: normalizePageSize(toNumber(record.pageSize) ?? defaults.pageSize, manifest),
    displayMode: normalizeDisplayMode(toStringOrNull(record.displayMode) ?? defaults.displayMode, manifest),
    ...(workbenchView ? { workbenchView } : {})
  };
}

function normalizeWorkbenchView(
  manifest: FoundationTablePreferenceWorkbenchManifest | undefined,
  value: unknown
): FoundationTablePreferenceWorkbenchView | undefined {
  if (!manifest) return undefined;
  if (!isRecord(value)) return {};

  const allowedSortFields = new Map(
    (manifest.sortFields ?? [])
      .map((field) => field.trim())
      .filter(Boolean)
      .map((field) => [field.toLocaleLowerCase(), field])
  );
  const seenSorts = new Set<string>();
  const sorts = Array.isArray(value.sorts)
    ? value.sorts.flatMap((item) => {
        if (!isRecord(item)) return [];
        const requestedField = typeof item.field === "string" ? item.field.trim() : "";
        const field = allowedSortFields.get(requestedField.toLocaleLowerCase());
        const direction = item.direction === "asc" || item.direction === "desc" ? item.direction : null;
        if (!field || !direction || seenSorts.has(field.toLocaleLowerCase())) return [];
        seenSorts.add(field.toLocaleLowerCase());
        return [{ field, direction } satisfies FoundationTablePreferenceSort];
      })
    : undefined;

  const filterFields = new Map(
    (manifest.filterFields ?? []).flatMap((definition) => {
      const field = definition.field.trim();
      return field ? [[field.toLocaleLowerCase(), { ...definition, field }] as const] : [];
    })
  );
  const seenFilters = new Set<string>();
  const savedFilters = Array.isArray(value.savedFilters)
    ? value.savedFilters.flatMap((item) => {
        if (!isRecord(item)) return [];
        const requestedField = typeof item.field === "string" ? item.field.trim() : "";
        const definition = filterFields.get(requestedField.toLocaleLowerCase());
        if (!definition || seenFilters.has(definition.field.toLocaleLowerCase())) return [];
        const allowedOperators = (definition.operators ?? [])
          .filter((operator) => Number.isInteger(operator) && operator >= 1 && operator <= 14);
        const requestedOperator = toNumber(item.operator);
        const operator = requestedOperator && (!allowedOperators.length || allowedOperators.includes(requestedOperator))
          ? requestedOperator
          : allowedOperators[0];
        if (!operator) return [];

        const allowedValues = definition.optionValues !== undefined
          ? new Map(definition.optionValues.map((option) => [option.toLocaleLowerCase(), option]))
          : null;
        const maxValues = Math.max(1, Math.min(100, definition.maxValues ?? 100));
        const normalizedValues = readStringArray(item.values)
          .flatMap((candidate) => {
            if (!allowedValues) return [candidate.slice(0, 256)];
            const allowed = allowedValues.get(candidate.toLocaleLowerCase());
            return allowed ? [allowed] : [];
          });
        const values = unique(normalizedValues).slice(0, definition.multiple === false ? 1 : maxValues);
        const valueText = typeof item.value === "string" ? item.value.trim().slice(0, 1024) : "";
        const isValueOptional = operator === 12 || operator === 13;
        if (!values.length && !valueText && !isValueOptional) return [];

        seenFilters.add(definition.field.toLocaleLowerCase());
        return [{
          field: definition.field,
          operator,
          ...(values.length ? { values } : {}),
          ...(valueText ? { value: valueText } : {})
        } satisfies FoundationTablePreferenceSavedFilter];
      })
    : undefined;

  return {
    ...(sorts ? { sorts } : {}),
    ...(savedFilters ? { savedFilters } : {})
  };
}

function normalizeManifestColumns(columns: readonly FoundationTablePreferenceColumn[]) {
  const seen = new Set<string>();
  return columns.flatMap((column) => {
    const key = column.key.trim();
    if (!key || seen.has(key)) {
      return [];
    }

    seen.add(key);
    return [{ ...column, key }];
  });
}

function normalizePageSize(value: number, manifest: FoundationTablePreferenceManifest) {
  const normalized = Number.isFinite(value) ? Math.max(1, Math.trunc(value)) : 1;
  if (!manifest.pageSizeOptions?.length) {
    return normalized;
  }

  return manifest.pageSizeOptions.includes(normalized) ? normalized : manifest.pageSizeOptions[0] ?? normalized;
}

function normalizeDisplayMode(value: string | null, manifest: FoundationTablePreferenceManifest) {
  const normalized = value?.trim() || null;
  if (!manifest.displayModes?.length) {
    return normalized;
  }

  if (normalized && manifest.displayModes.includes(normalized)) {
    return normalized;
  }

  return manifest.defaultDisplayMode && manifest.displayModes.includes(manifest.defaultDisplayMode)
    ? manifest.defaultDisplayMode
    : manifest.displayModes[0] ?? null;
}

function readStringArray(value: unknown) {
  return Array.isArray(value)
    ? value.map((item) => String(item ?? "").trim()).filter(Boolean)
    : [];
}

function unique(values: readonly string[]) {
  return [...new Set(values)];
}

function toNumber(value: unknown) {
  return typeof value === "number" && Number.isFinite(value) ? value : null;
}

function toStringOrNull(value: unknown) {
  return typeof value === "string" ? value : value === null ? null : undefined;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}

function compareText(left: string, right: string) {
  return left.localeCompare(right, "en");
}

export type {
  FoundationTableUrlFilterState,
  FoundationTableUrlState,
  FoundationTableQuerySortState
};
