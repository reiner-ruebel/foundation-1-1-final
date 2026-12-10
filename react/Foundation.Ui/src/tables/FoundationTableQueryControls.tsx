import { Button } from "../components/Button";
import { SelectInput } from "../components/SelectInput";
import { TextInput } from "../components/TextInput";
import type { FoundationTableQueryFacetControl } from "./tableQueryTypes";

export type FoundationTableQueryControlsProps = {
  searchText: string;
  searchLabel?: string;
  searchPlaceholder?: string;
  searchEnabled?: boolean;
  facets: FoundationTableQueryFacetControl[];
  isLoading: boolean;
  hasActiveFilters: boolean;
  onSearchTextChange: (value: string) => void;
  onFacetValueChange: (field: string, value: string) => void;
  onClearFilters: () => void;
  onRefresh: () => void;
};

export function FoundationTableQueryControls({
  searchText,
  searchLabel = "Search",
  searchPlaceholder = "Search table rows",
  searchEnabled = true,
  facets,
  isLoading,
  hasActiveFilters,
  onSearchTextChange,
  onFacetValueChange,
  onClearFilters,
  onRefresh
}: FoundationTableQueryControlsProps) {
  return (
    <div className="mb-4 grid gap-3" data-testid="foundation-table-query-controls">
      <div className="grid gap-3 lg:grid-cols-[minmax(260px,1fr)_auto] lg:items-end">
        {searchEnabled ? (
          <TextInput
            label={searchLabel}
            value={searchText}
            placeholder={searchPlaceholder}
            data-testid="foundation-table-query-search"
            onChange={(event) => onSearchTextChange(event.target.value)}
          />
        ) : (
          <span />
        )}
        <div className="flex flex-wrap items-end gap-2">
          {hasActiveFilters ? (
            <Button type="button" variant="ghost" isLoading={false} onClick={onClearFilters}>
              Clear filters
            </Button>
          ) : null}
          <Button type="button" variant="secondary" isLoading={isLoading} onClick={onRefresh}>
            Refresh
          </Button>
        </div>
      </div>
      {facets.length ? (
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
          {facets.map((facet) => (
            <SelectInput
              key={facet.field}
              id={`foundation-table-query-facet-${facet.field.replace(/[^a-z0-9_-]+/gi, "-").toLowerCase()}`}
              label={facet.label}
              value={facet.selectedValue}
              data-testid={`foundation-table-query-facet-${facet.field}`}
              options={[
                { value: "", label: facet.allLabel },
                ...facet.options.map((option) => ({
                  value: option.value,
                  label: option.label
                }))
              ]}
              onChange={(event) => onFacetValueChange(facet.field, event.target.value)}
            />
          ))}
        </div>
      ) : null}
    </div>
  );
}
