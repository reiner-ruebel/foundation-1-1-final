import { Button } from "../components/Button";
import { TextInput } from "../components/TextInput";

type AdminListControlsProps = {
  searchText: string;
  includeDeleted: boolean;
  includeDeletedHelpText?: string;
  isLoading: boolean;
  onSearchTextChange: (value: string) => void;
  onIncludeDeletedChange: (value: boolean) => void;
  onRefresh: () => void;
};

export function AdminListControls({
  searchText,
  includeDeleted,
  includeDeletedHelpText,
  isLoading,
  onSearchTextChange,
  onIncludeDeletedChange,
  onRefresh
}: AdminListControlsProps) {
  return (
    <div className="mb-4 grid gap-3 lg:grid-cols-[minmax(0,1fr)_auto_auto] lg:items-end">
      <TextInput
        label="Search"
        value={searchText}
        onChange={(event) => onSearchTextChange(event.target.value)}
        placeholder="Search by name, email, role, or company"
      />
      <div className="grid gap-1">
        <label className="flex h-10 items-center gap-2 text-sm text-[var(--foundation-color-text-muted)]">
          <input
            checked={includeDeleted}
            className="h-4 w-4 rounded border-[var(--foundation-color-control-border)]"
            type="checkbox"
            onChange={(event) => onIncludeDeletedChange(event.target.checked)}
          />
          Include deleted
        </label>
        {includeDeletedHelpText ? (
          <p className="max-w-56 text-xs text-[var(--foundation-color-text-subtle)]">{includeDeletedHelpText}</p>
        ) : null}
      </div>
      <Button type="button" variant="secondary" isLoading={isLoading} onClick={onRefresh}>
        Refresh
      </Button>
    </div>
  );
}
