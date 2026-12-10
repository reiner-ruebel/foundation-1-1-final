export const FoundationTableFilterOperator = {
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
} as const;

export const FoundationTableSortDirection = {
  Asc: 1,
  Desc: 2
} as const;

export type FoundationTableFieldDataType = 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 99;
export type FoundationTableFilterOperatorValue =
  (typeof FoundationTableFilterOperator)[keyof typeof FoundationTableFilterOperator];
export type FoundationTableSortDirectionValue =
  (typeof FoundationTableSortDirection)[keyof typeof FoundationTableSortDirection];

export type FoundationTableFilterCondition = {
  field: string;
  operator: FoundationTableFilterOperatorValue;
  value?: string | null;
  values?: string[] | null;
  valueTo?: string | null;
};

export type FoundationTableSortCondition = {
  field: string;
  direction: FoundationTableSortDirectionValue;
};

export type FoundationTableFacetRequest = {
  field: string;
};

export type FoundationTableQueryRequest = {
  search?: string | null;
  filters?: FoundationTableFilterCondition[];
  sort?: FoundationTableSortCondition[];
  facets?: FoundationTableFacetRequest[];
  skip?: number;
  take?: number | null;
};

export type FoundationTableExportFormat = "json" | "csv" | "xlsx";

export type FoundationTableExportRequest = {
  format: FoundationTableExportFormat;
  search?: string | null;
  filters?: FoundationTableFilterCondition[];
  sort?: FoundationTableSortCondition[];
  skip?: number;
  take?: number | null;
};

export type FoundationTableExportResponse = {
  tableKey: string;
  format: FoundationTableExportFormat;
  rowCount: number;
  artifactId: string;
  fileName: string;
  mimeType: string;
  downloadUrl?: string | null;
  utcNow?: string | null;
};

export type FoundationTableExportOperationReceipt = {
  operationId: string;
  status: string;
  knownRowCount: number;
  statusUrl: string;
  resultUrl: string;
  cancelUrl: string;
};

export type FoundationTableExportDispatchResponse =
  | FoundationTableExportResponse
  | FoundationTableExportOperationReceipt;

export type FoundationTableColumnDefinition = {
  field?: string | null;
  title?: string | null;
  dataType?: FoundationTableFieldDataType;
  filterable?: boolean;
  sortable?: boolean;
  visibleByDefault?: boolean;
  rendererKey?: string | null;
  format?: string | null;
  group?: string | null;
  width?: number | null;
  isKey?: boolean;
  isEditable?: boolean;
  isCalculated?: boolean;
  filterOperators?: FoundationTableFilterOperatorValue[] | null;
  maxFilterValues?: number | null;
};

export type FoundationTableFacetOptionDefinition = {
  value?: string | null;
  label?: string | null;
};

export type FoundationTableFacetDefinition = {
  field?: string | null;
  title?: string | null;
  dataType?: FoundationTableFieldDataType;
  multiple?: boolean;
  options?: FoundationTableFacetOptionDefinition[] | null;
};

export type FoundationTablePagingDefinition = {
  defaultTake?: number;
  maxTake?: number;
};

export type FoundationTableDefinition = {
  tableKey?: string | null;
  title?: string | null;
  columns?: FoundationTableColumnDefinition[] | null;
  canEdit?: boolean;
  canInsert?: boolean;
  canDelete?: boolean;
  canExport?: boolean;
  canImport?: boolean;
  keyFields?: string[] | null;
  facets?: FoundationTableFacetDefinition[] | null;
  requiredPermissionName?: string | null;
  searchEnabled?: boolean;
  searchFields?: string[] | null;
  stableSort?: FoundationTableSortCondition[] | null;
  paging?: FoundationTablePagingDefinition | null;
};

export type FoundationTableFacetValueCount = {
  value?: string | null;
  label?: string | null;
  count?: number;
  selected?: boolean;
};

export type FoundationTableFacetResult = {
  field?: string | null;
  title?: string | null;
  values?: FoundationTableFacetValueCount[] | null;
};

export type FoundationTableRow = Record<string, unknown>;

export type FoundationTableQueryResult = {
  tableKey?: string | null;
  title?: string | null;
  columns?: FoundationTableColumnDefinition[] | null;
  facets?: FoundationTableFacetResult[] | null;
  rows?: FoundationTableRow[] | null;
  totalCount?: number;
  unfilteredTotalCount?: number | null;
  skip?: number;
  take?: number;
};

export type FoundationTableQuerySortDirection = "asc" | "desc";

export type FoundationTableQuerySortState = {
  field: string;
  direction: FoundationTableQuerySortDirection;
};

export type FoundationTableQueryFacetOption = {
  value: string;
  label: string;
  values?: string[];
};

export type FoundationTableQueryFacetConfig = {
  field: string;
  label?: string;
  allLabel?: string;
  defaultValue?: string;
  options?: FoundationTableQueryFacetOption[];
};

export type FoundationTableQueryFacetControl = {
  field: string;
  label: string;
  allLabel: string;
  selectedValue: string;
  options: FoundationTableQueryFacetOption[];
};
