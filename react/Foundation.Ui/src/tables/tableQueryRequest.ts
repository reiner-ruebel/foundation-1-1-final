import {
  FoundationTableFilterOperator,
  FoundationTableSortDirection,
  type FoundationTableQueryFacetConfig,
  type FoundationTableQueryRequest,
  type FoundationTableQuerySortState
} from "./tableQueryTypes";

export type FoundationTableQueryRequestState = {
  searchText: string;
  skip: number;
  take: number;
  sort: FoundationTableQuerySortState | null;
  sorts?: FoundationTableQuerySortState[];
  facets: FoundationTableQueryFacetConfig[];
  selectedFacetValues: Record<string, string | readonly string[] | null | undefined>;
};

export function createFoundationTableQueryRequest({
  searchText,
  skip,
  take,
  sort,
  sorts,
  facets,
  selectedFacetValues
}: FoundationTableQueryRequestState): FoundationTableQueryRequest {
  const filters = facets.flatMap((facet) => {
    const selectedValues = normalizeSelectedFacetValues(selectedFacetValues[facet.field]);
    if (!selectedValues.length) {
      return [];
    }

    const filterValues = unique(
      selectedValues.flatMap((selectedValue) => {
        const configuredOption = facet.options?.find((option) => option.value === selectedValue);
        return (configuredOption?.values ?? [selectedValue])
          .map((value) => value.trim())
          .filter(Boolean);
      })
    );

    if (!filterValues.length) {
      return [];
    }

    return [
      {
        field: facet.field,
        operator: filterValues.length > 1 ? FoundationTableFilterOperator.In : FoundationTableFilterOperator.Equals,
        value: filterValues.length === 1 ? filterValues[0] : null,
        values: filterValues
      }
    ];
  });

  return {
    search: searchText.trim() || null,
    filters,
    sort: createSortConditions(sorts?.length ? sorts : sort ? [sort] : []),
    facets: facets.map((facet) => ({ field: facet.field })),
    skip,
    take
  };
}

function normalizeSelectedFacetValues(value: string | readonly string[] | null | undefined) {
  const values = Array.isArray(value) ? value : [value];
  return unique(
    values
      .map((item) => item?.trim() ?? "")
      .filter(Boolean)
  );
}

function createSortConditions(sorts: FoundationTableQuerySortState[]) {
  const seen = new Set<string>();
  return sorts.flatMap((sort) => {
    const field = sort.field?.trim();
    if (!field || seen.has(field)) {
      return [];
    }

    seen.add(field);
    return [
      {
        field,
        direction: sort.direction === "desc" ? FoundationTableSortDirection.Desc : FoundationTableSortDirection.Asc
      }
    ];
  });
}

function unique(values: readonly string[]) {
  return [...new Set(values)];
}
