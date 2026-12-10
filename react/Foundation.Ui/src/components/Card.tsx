import type { ReactNode } from "react";
import { cn } from "../utilities/cn";

type CardProps = {
  title?: string;
  description?: string;
  actions?: ReactNode;
  children: ReactNode;
  className?: string;
  variant?: "default" | "workbench";
  density?: "default" | "compact";
};

export function Card({ title, description, actions, children, className, variant = "default", density = "default" }: CardProps) {
  const isWorkbench = variant === "workbench";
  const isCompact = density === "compact";

  return (
    <section
      className={cn(
        "rounded-[var(--foundation-radius-card)] border border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] shadow-[var(--foundation-shadow-card)]",
        isCompact ? "p-4" : "p-[var(--foundation-card-padding)]",
        isWorkbench && "border-[var(--foundation-color-border-strong)] shadow-[0_8px_24px_rgb(15_23_42_/_0.08)]",
        className
      )}
    >
      {(title || description || actions) && (
        <header className={cn("flex items-start justify-between gap-4 border-b border-[var(--foundation-color-neutral-border)]", isCompact ? "mb-3 pb-3" : "mb-4 pb-4")}>
          <div>
            {title ? <h2 className="text-base font-semibold text-[var(--foundation-color-text)]">{title}</h2> : null}
            {description ? <p className="mt-1 text-sm text-[var(--foundation-color-text-subtle)]">{description}</p> : null}
          </div>
          {actions}
        </header>
      )}
      {children}
    </section>
  );
}
