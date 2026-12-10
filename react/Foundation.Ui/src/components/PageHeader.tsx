import type { ReactNode } from "react";

type PageHeaderProps = {
  eyebrow?: string;
  title: string;
  description?: string;
  actions?: ReactNode;
};

export function PageHeader({ eyebrow, title, description, actions }: PageHeaderProps) {
  return (
    <header className="mb-6 flex flex-col gap-4 lg:flex-row lg:items-start lg:justify-between">
      <div>
        {eyebrow ? <p className="mb-1 text-sm font-medium text-[var(--foundation-color-primary)]">{eyebrow}</p> : null}
        <h1 className="text-2xl font-semibold text-[var(--foundation-color-text)]">{title}</h1>
        {description ? <p className="mt-2 max-w-3xl text-sm text-[var(--foundation-color-text-muted)]">{description}</p> : null}
      </div>
      {actions}
    </header>
  );
}
