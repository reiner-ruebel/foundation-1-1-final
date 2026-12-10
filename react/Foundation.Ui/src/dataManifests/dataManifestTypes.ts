import type {
  FoundationTableFacetRequest,
  FoundationTableFacetResult,
  FoundationTableFilterCondition,
  FoundationTableSortCondition
} from "../tables/tableQueryTypes";

export const FoundationDataManifestVersion = "1.0" as const;

export type FoundationDataManifestKind = "Table" | "Report";
export type FoundationDataManifestActionKind =
  | "Query"
  | "Run"
  | "Export"
  | "Import"
  | "Edit"
  | "Insert"
  | "Delete"
  | "Empty"
  | "Open";

export type FoundationDataManifestFieldDataType =
  | "String"
  | "Integer"
  | "Long"
  | "Decimal"
  | "Boolean"
  | "Date"
  | "DateTime"
  | "Guid"
  | "Json"
  | "Other";

export type FoundationDataManifestFilterOperator =
  | "Equals"
  | "NotEquals"
  | "Contains"
  | "StartsWith"
  | "EndsWith"
  | "GreaterThan"
  | "GreaterOrEqual"
  | "LessThan"
  | "LessOrEqual"
  | "In"
  | "NotIn"
  | "IsNull"
  | "IsNotNull"
  | "Between";

export type FoundationDataManifestFilterControl =
  | "Text"
  | "SingleSelect"
  | "MultiSelect"
  | "Boolean"
  | "NumberRange"
  | "DateRange"
  | "DatePreset";

export type FoundationDataManifestSortDirection = "Asc" | "Desc";
export type FoundationDataManifestProcessingMode = "ServerSide" | "SmallTableInMemoryAllowed" | "Mixed";
export type FoundationDataManifestFilterPresentation = "Sheet" | "ToolbarFacets";
export type FoundationDataManifestColumnEditControl = "Text" | "SingleSelect";

export type FoundationDataManifestColumnValueOption = {
  value: string;
  label: string;
};

export type FoundationDataManifestColumn = {
  field: string;
  title: string;
  dataType: FoundationDataManifestFieldDataType;
  visibleByDefault?: boolean;
  includeInUi?: boolean;
  includeInExport?: boolean;
  excelHeader?: string | null;
  rendererKey?: string | null;
  format?: string | null;
  group?: string | null;
  width?: number | null;
  isKey?: boolean;
  isEditable?: boolean;
  isCalculated?: boolean;
  editControl?: FoundationDataManifestColumnEditControl | null;
  valueOptions?: FoundationDataManifestColumnValueOption[] | null;
};

export type FoundationDataManifestFilter = {
  field: string;
  title: string;
  dataType: FoundationDataManifestFieldDataType;
  operators: FoundationDataManifestFilterOperator[];
  maxValues?: number | null;
  isParameter?: boolean;
  includeInUi?: boolean;
  control?: FoundationDataManifestFilterControl | null;
};

export type FoundationDataManifestFacetOption = {
  value: string;
  label: string;
};

export type FoundationDataManifestFacet = {
  field: string;
  title: string;
  dataType: FoundationDataManifestFieldDataType;
  multiple?: boolean;
  options?: FoundationDataManifestFacetOption[] | null;
};

export type FoundationDataManifestSort = {
  field: string;
  title: string;
  defaultDirection?: FoundationDataManifestSortDirection | null;
};

export type FoundationDataManifestRowActionMenu = {
  title?: string | null;
  showTitle?: boolean;
  showTitleSeparator?: boolean;
  separateDestructiveActions?: boolean;
};

export type FoundationDataManifestTablePresentation = {
  compactToolbarActionLabels?: boolean;
  filterPresentation?: FoundationDataManifestFilterPresentation;
  rowActionMenu?: FoundationDataManifestRowActionMenu | null;
  actionLabels?: Record<string, string> | null;
  saveFilterLabel?: string | null;
  removeFilterLabel?: string | null;
};

export type FoundationDataManifestPaging = {
  defaultTake: number;
  maxTake: number;
};

export type FoundationDataManifestProcessing = {
  mode: FoundationDataManifestProcessingMode;
  maxMaterializedRows?: number | null;
  allowsCalculatedFieldFiltering?: boolean;
};

export type FoundationDataManifestClaimRequirement = {
  claimType: string;
  allowedValues: string[];
};

export type FoundationDataManifestCapabilities = {
  canQuery?: boolean;
  canRun?: boolean;
  canExport?: boolean;
  canImport?: boolean;
  canEdit?: boolean;
  canInsert?: boolean;
  canDelete?: boolean;
  canEmpty?: boolean;
  canOpen?: boolean;
};

export type FoundationDataManifestAction = {
  actionKey: string;
  kind: FoundationDataManifestActionKind;
  providerKey: string;
  requiredPermissionNames: string[];
  requiredAnyPermissionNames?: string[] | null;
  requiredClaimRequirements?: FoundationDataManifestClaimRequirement[] | null;
  requiredConfirmation?: string | null;
};

export type FoundationDataManifestDefinition = {
  version: string;
  manifestKey: string;
  kind: FoundationDataManifestKind;
  title: string;
  description?: string | null;
  columns: FoundationDataManifestColumn[];
  actions: FoundationDataManifestAction[];
  discoveryPermissionNames: string[];
  discoveryAnyPermissionNames?: string[] | null;
  capabilities: FoundationDataManifestCapabilities;
  keyFields?: string[] | null;
  filters?: FoundationDataManifestFilter[] | null;
  facets?: FoundationDataManifestFacet[] | null;
  sorts?: FoundationDataManifestSort[] | null;
  paging?: FoundationDataManifestPaging | null;
  searchEnabled?: boolean;
  searchFields?: string[] | null;
  processing?: FoundationDataManifestProcessing | null;
  supportedFormats?: string[] | null;
  supportedExecutionModes?: string[] | null;
  supportedOutputModes?: string[] | null;
  discoveryClaimRequirements?: FoundationDataManifestClaimRequirement[] | null;
  tablePresentation?: FoundationDataManifestTablePresentation | null;
};

export type FoundationDataWorkbenchRequest = {
  search?: string | null;
  filters: FoundationTableFilterCondition[];
  sort: FoundationTableSortCondition[];
  facets: FoundationTableFacetRequest[];
  statistics?: FoundationDataWorkbenchStatisticRequest[];
  skip: number;
  take: number;
};

export type FoundationDataWorkbenchStatisticRequest = {
  field: string;
  kind: "Range";
};

export type FoundationDataWorkbenchFilterStatistic = {
  field: string;
  minimum?: string | number | null;
  maximum?: string | number | null;
};

export type FoundationDataWorkbenchSummaryItem = {
  key: string;
  title: string;
  dataType?: FoundationDataManifestFieldDataType | null;
  value: string | number | boolean | null;
  format?: string | null;
};

export type FoundationDataWorkbenchResult = {
  rows: Record<string, unknown>[];
  facets?: FoundationTableFacetResult[];
  summary?: FoundationDataWorkbenchSummaryItem[];
  filterStatistics?: FoundationDataWorkbenchFilterStatistic[];
  totalCount: number;
  unfilteredTotalCount?: number | null;
  skip: number;
  take: number;
};

export type FoundationDataManifestExecutor = (
  manifest: FoundationDataManifestDefinition,
  request: FoundationDataWorkbenchRequest
) => Promise<FoundationDataWorkbenchResult>;
