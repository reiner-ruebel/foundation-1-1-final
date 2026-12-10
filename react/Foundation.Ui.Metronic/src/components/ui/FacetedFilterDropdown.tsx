import type { ComponentPropsWithoutRef } from "react";
import { ListFilter } from "lucide-react";
import { cn } from "../../lib/cn";
import { MetronicBadge } from "./Badge";
import { MetronicButton, MetronicButtonArrow } from "./Button";
import {
  MetronicDropdownMenu,
  MetronicDropdownMenuCheckboxItem,
  MetronicDropdownMenuClearFilterItem,
  MetronicDropdownMenuContent,
  MetronicDropdownMenuItem,
  MetronicDropdownMenuLabel,
  MetronicDropdownMenuSeparator,
  MetronicDropdownMenuTrigger
} from "./DropdownMenu";

export type MetronicFacetedFilterOption = {
  value: string;
  label: string;
  count?: number | null;
};

export type MetronicFacetedFilterAction = {
  label: string;
  accessibleLabel?: string;
  onSelect: () => void;
};

export type MetronicFacetedFilterDropdownProps = Omit<ComponentPropsWithoutRef<"button">, "children" | "onChange"> & {
  label: string;
  options: readonly MetronicFacetedFilterOption[];
  selectedValues: readonly string[];
  onChange: (nextValues: string[]) => void;
  actions?: readonly MetronicFacetedFilterAction[];
  emptyText?: string;
  loading?: boolean;
};

export function getNextMetronicFacetedFilterValues(
  options: readonly MetronicFacetedFilterOption[],
  selectedValues: readonly string[],
  changedValue: string,
  checked: boolean
) {
  const selected = new Set(selectedValues);
  if (checked) {
    selected.add(changedValue);
  } else {
    selected.delete(changedValue);
  }

  const seen = new Set<string>();
  const nextValues: string[] = [];
  for (const option of options) {
    if (!seen.has(option.value) && selected.has(option.value)) {
      seen.add(option.value);
      nextValues.push(option.value);
    }
  }

  return nextValues;
}

export function MetronicFacetedFilterDropdown({
  actions = [],
  className,
  disabled = false,
  emptyText = "No options available",
  label,
  loading = false,
  onChange,
  options,
  selectedValues,
  ...triggerProps
}: MetronicFacetedFilterDropdownProps) {
  const uniqueOptions = options.filter(
    (option, index) => options.findIndex((candidate) => candidate.value === option.value) === index
  );
  const availableValues = new Set(uniqueOptions.map((option) => option.value));
  const selected = new Set(selectedValues.filter((value) => availableValues.has(value)));
  const selectedCount = selected.size;
  const triggerLabel = selectedCount > 0 ? `${label}, ${selectedCount} selected` : label;

  return (
    <MetronicDropdownMenu>
      <MetronicDropdownMenuTrigger asChild>
        <MetronicButton
          {...triggerProps}
          aria-label={triggerLabel}
          className={cn("gap-2", className)}
          disabled={disabled || loading}
          size="sm"
          type="button"
          variant="outline"
        >
          <ListFilter aria-hidden="true" />
          <span>{label}</span>
          {selectedCount > 0 ? (
            <MetronicBadge appearance="light" aria-label={`${selectedCount} selected`} size="xs" variant="primary">
              {selectedCount}
            </MetronicBadge>
          ) : null}
          <MetronicButtonArrow aria-hidden="true" />
        </MetronicButton>
      </MetronicDropdownMenuTrigger>
      <MetronicDropdownMenuContent align="start" aria-label={`${label} filter options`} className="min-w-52">
        {loading ? (
          <MetronicDropdownMenuLabel>Loading options</MetronicDropdownMenuLabel>
        ) : uniqueOptions.length === 0 ? (
          <MetronicDropdownMenuLabel>{emptyText}</MetronicDropdownMenuLabel>
        ) : (
          uniqueOptions.map((option) => (
            <MetronicDropdownMenuCheckboxItem
              checked={selected.has(option.value)}
              key={option.value}
              onCheckedChange={(checked) =>
                onChange(
                  getNextMetronicFacetedFilterValues(
                    uniqueOptions,
                    selectedValues,
                    option.value,
                    checked === true
                  )
                )
              }
              onSelect={(event) => event.preventDefault()}
            >
              <span className="min-w-0 flex-1 truncate">{option.label}</span>
              {option.count !== undefined && option.count !== null ? (
                <span
                  aria-label={`${option.count} matches`}
                  className="ms-auto shrink-0 ps-2 tabular-nums text-muted-foreground"
                >
                  {option.count}
                </span>
              ) : null}
            </MetronicDropdownMenuCheckboxItem>
          ))
        )}
        {actions.length > 0 ? (
          <>
            <MetronicDropdownMenuSeparator />
            {actions.map((action) => (
              <MetronicDropdownMenuItem
                aria-label={action.accessibleLabel ?? action.label}
                key={`${action.label}:${action.accessibleLabel ?? ""}`}
                onSelect={action.onSelect}
              >
                {action.label}
              </MetronicDropdownMenuItem>
            ))}
          </>
        ) : null}
        {selectedCount > 0 ? (
          <>
            <MetronicDropdownMenuSeparator />
            <MetronicDropdownMenuClearFilterItem filterLabel={label} onSelect={() => onChange([])} />
          </>
        ) : null}
      </MetronicDropdownMenuContent>
    </MetronicDropdownMenu>
  );
}
