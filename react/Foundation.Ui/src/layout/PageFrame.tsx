import type { ReactNode } from "react";
import { cn } from "../utilities/cn";

export type PageFrameProps = {
  eyebrow?: string;
  title: string;
  description?: string;
  toolbar?: ReactNode;
  actions?: ReactNode;
  children: ReactNode;
  footer?: ReactNode;
  overlays?: ReactNode;
  density?: "default" | "compact";
  width?: "full" | "contained" | "workbench";
};

export function PageFrame({
  eyebrow,
  title,
  description,
  toolbar,
  actions,
  children,
  footer,
  overlays,
  density = "default",
  width = "full"
}: PageFrameProps) {
  return (
    <section
      className={cn(
        "grid min-w-0",
        density === "compact" ? "gap-4" : "gap-6",
        width === "contained" && "mx-auto w-full max-w-7xl",
        width === "workbench" && "w-full"
      )}
      data-foundation-page-frame=""
      data-foundation-page-density={density}
      data-foundation-page-width={width}
    >
      <header className="flex flex-col gap-4 lg:flex-row lg:items-start lg:justify-between">
        <div className="min-w-0">
          {eyebrow ? <p className="mb-1 text-sm font-medium text-[var(--foundation-color-primary)]">{eyebrow}</p> : null}
          <h1 className="text-2xl font-semibold text-[var(--foundation-color-text)]">{title}</h1>
          {description ? <p className="mt-2 max-w-3xl text-sm text-[var(--foundation-color-text-muted)]">{description}</p> : null}
        </div>
        {actions ? <div className="flex shrink-0 flex-wrap gap-2">{actions}</div> : null}
      </header>

      {toolbar ? (
        <div
          className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] p-3"
          data-foundation-page-toolbar=""
        >
          {toolbar}
        </div>
      ) : null}

      <div className="min-w-0" data-foundation-page-content="">
        {children}
      </div>

      {footer ? (
        <footer
          className="rounded-[var(--foundation-radius-panel)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface-muted)] p-3 text-sm text-[var(--foundation-color-text-muted)]"
          data-foundation-page-footer=""
        >
          {footer}
        </footer>
      ) : null}

      {overlays ? <div data-foundation-page-overlays="">{overlays}</div> : null}
    </section>
  );
}
