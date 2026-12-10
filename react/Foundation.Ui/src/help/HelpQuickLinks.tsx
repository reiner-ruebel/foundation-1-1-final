import type { FoundationHelpLink } from "./helpTypes";

export function HelpQuickLinks({ links }: { links: FoundationHelpLink[] }) {
  if (!links.length) {
    return null;
  }

  return (
    <nav className="flex flex-wrap gap-2" aria-label="Help quick links">
      {links.map((link) => (
        <a
          key={link.href}
          className="inline-flex h-9 items-center rounded-[var(--foundation-radius-control)] border border-[var(--foundation-color-control-border)] bg-[var(--foundation-color-surface)] px-3 text-sm font-medium text-[var(--foundation-color-text)] hover:bg-[var(--foundation-color-surface-muted)]"
          href={link.href}
        >
          {link.label}
        </a>
      ))}
    </nav>
  );
}
