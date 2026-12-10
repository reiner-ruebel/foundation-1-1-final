import type { FoundationAppManifest } from "../types/appManifest";
import type { NormalizedFoundationLayout } from "./layoutConfig";
import { cn } from "../utilities/cn";

type ShellFooterProps = {
  manifest: FoundationAppManifest;
  layout: NormalizedFoundationLayout;
};

export function ShellFooter({ manifest, layout }: ShellFooterProps) {
  if (!layout.footer.enabled) {
    return null;
  }

  return (
    <footer
      className={cn(
        "shrink-0 border-t border-[var(--foundation-color-border)] bg-[var(--foundation-color-surface)] px-4 py-3 text-xs text-[var(--foundation-color-text-muted)] lg:px-6",
        layout.footer.fixed && "sticky bottom-0 z-20"
      )}
    >
      <div className="flex flex-col gap-1 sm:flex-row sm:items-center sm:justify-between">
        <span>{manifest.productName}</span>
        {manifest.companyName ? <span>{manifest.companyName}</span> : null}
      </div>
    </footer>
  );
}
