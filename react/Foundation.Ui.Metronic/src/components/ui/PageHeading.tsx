import type { ComponentPropsWithoutRef, ReactNode } from "react";
import { cn } from "../../lib/cn";

export type MetronicPageHeadingProps = Omit<ComponentPropsWithoutRef<"header">, "title"> & {
  title: ReactNode;
  subtitle?: ReactNode;
  showSeparator?: boolean;
  actions?: ReactNode;
};

export function MetronicPageHeading({
  actions,
  className,
  showSeparator = false,
  subtitle,
  title,
  ...props
}: MetronicPageHeadingProps) {
  return (
    <header
      className={cn("flex min-w-0 flex-wrap items-center justify-between gap-x-4 gap-y-2", className)}
      data-slot="page-heading"
      {...props}
    >
      <div
        className="flex min-w-0 flex-[1_1_auto] flex-col items-start gap-x-3 gap-y-1 sm:flex-row sm:flex-wrap sm:items-center"
        data-slot="page-heading-content"
      >
        <h1 className="shrink-0 text-base font-medium leading-6 tracking-normal text-foreground" data-slot="page-heading-title">
          {title}
        </h1>
        {subtitle ? (
          <>
            {showSeparator ? (
              <span
                aria-hidden="true"
                className="hidden h-4 w-px shrink-0 bg-border sm:block"
                data-slot="page-heading-separator"
              />
            ) : null}
            <div className="min-w-0 text-sm leading-6 text-muted-foreground" data-slot="page-heading-subtitle">
              {subtitle}
            </div>
          </>
        ) : null}
      </div>
      {actions ? (
        <div className="flex min-w-0 flex-wrap items-center gap-2" data-slot="page-heading-actions">
          {actions}
        </div>
      ) : null}
    </header>
  );
}
