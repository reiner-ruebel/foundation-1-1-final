import type { ReactNode } from "react";

export function ActionToolbar({ children }: { children: ReactNode }) {
  return <div className="flex flex-wrap items-center gap-[var(--foundation-toolbar-gap)]">{children}</div>;
}
