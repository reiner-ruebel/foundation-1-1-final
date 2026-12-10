import type { PropsWithChildren } from "react";
import type { NormalizedFoundationLayout } from "./layoutConfig";
import { cn } from "../utilities/cn";

type ShellBodyProps = PropsWithChildren<{
  layout: NormalizedFoundationLayout;
}>;

export function ShellBody({ layout, children }: ShellBodyProps) {
  return (
    <main
      className={cn(
        "min-w-0 flex-1",
        layout.content.scrollMode === "content" && "overflow-auto",
        layout.content.density === "compact" ? "p-3 lg:p-4" : "p-4 lg:p-[var(--foundation-page-padding)]",
        layout.content.width === "contained" && "mx-auto w-full max-w-7xl",
        layout.content.width === "workbench" && "w-full"
      )}
      data-foundation-content-width={layout.content.width}
      data-foundation-scroll-mode={layout.content.scrollMode}
    >
      {children}
    </main>
  );
}
