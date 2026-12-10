import { Button } from "../components/Button";

type AdminPaginationProps = {
  skip: number;
  take: number;
  totalCount: number;
  isLoading: boolean;
  onNextPage: () => void;
  onPreviousPage: () => void;
};

export function AdminPagination({
  skip,
  take,
  totalCount,
  isLoading,
  onNextPage,
  onPreviousPage
}: AdminPaginationProps) {
  const from = totalCount === 0 ? 0 : skip + 1;
  const to = Math.min(skip + take, totalCount);
  const canPrevious = skip > 0;
  const canNext = skip + take < totalCount;

  return (
    <div className="mt-4 flex flex-wrap items-center justify-between gap-3 text-sm text-[var(--foundation-color-text-subtle)]">
      <span>
        Showing {from}-{to} of {totalCount}
      </span>
      <div className="flex gap-2">
        <Button type="button" variant="secondary" size="sm" disabled={!canPrevious || isLoading} onClick={onPreviousPage}>
          Previous
        </Button>
        <Button type="button" variant="secondary" size="sm" disabled={!canNext || isLoading} onClick={onNextPage}>
          Next
        </Button>
      </div>
    </div>
  );
}
