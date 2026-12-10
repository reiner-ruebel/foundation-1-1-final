import { NavLink } from "react-router-dom";
import type { FoundationAppManifest, FoundationNavItem } from "../types/appManifest";
import { TimeoutIndicator } from "../session/TimeoutIndicator";
import { UserMenu } from "./UserMenu";
import { CircleHelp } from "lucide-react";
import { cn } from "../utilities/cn";

type TopBarProps = {
  manifest: FoundationAppManifest;
  navItems?: FoundationNavItem[];
  variant?: "default" | "top-nav";
};

export function TopBar({ manifest, navItems = [], variant = "default" }: TopBarProps) {
  const helpHref = manifest.help?.authenticatedHref;
  const isTopNav = variant === "top-nav";

  return (
    <header
      className={cn(
        "flex h-16 shrink-0 items-center justify-between border-b border-[var(--foundation-color-border)] bg-[var(--foundation-color-topbar-background)] px-4 lg:px-6",
        isTopNav && "gap-6"
      )}
    >
      <div className="shrink-0">
        <p className="text-xs font-medium uppercase text-[var(--foundation-color-text-subtle)]">{manifest.appName}</p>
        <h1 className="text-base font-semibold text-[var(--foundation-color-text)]">{manifest.productName}</h1>
      </div>
      {isTopNav ? <TopNavigation items={navItems} /> : null}
      <div className="flex items-center gap-3">
        {helpHref ? (
          <a
            className="inline-flex h-8 items-center justify-center gap-2 rounded-[var(--foundation-radius-control)] px-3 text-sm font-medium text-[var(--foundation-color-text-muted)] transition hover:bg-[var(--foundation-color-surface-muted)] focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--foundation-color-border-strong)]"
            href={helpHref}
          >
            <CircleHelp className="h-4 w-4" />
            <span className="hidden sm:inline">{manifest.help?.label ?? "Help"}</span>
          </a>
        ) : null}
        {manifest.session?.timeoutIndicator?.enabled ? <TimeoutIndicator enabled /> : null}
        <UserMenu manifest={manifest} />
      </div>
    </header>
  );
}

function TopNavigation({ items }: { items: FoundationNavItem[] }) {
  return (
    <nav className="hidden min-w-0 flex-1 items-center gap-1 lg:flex" aria-label="Primary navigation">
      {items.map((item) => {
        const Icon = item.icon;
        return (
          <NavLink
            key={item.id}
            to={item.path ?? item.children?.[0]?.path ?? "#"}
            className={({ isActive }) =>
              cn(
                "inline-flex h-10 min-w-0 items-center gap-2 rounded-[var(--foundation-radius-control)] px-3 text-sm font-medium transition",
                isActive
                  ? "bg-[var(--foundation-color-sidebar-active-background)] text-[var(--foundation-color-primary)]"
                  : "text-[var(--foundation-color-text-muted)] hover:bg-[var(--foundation-color-surface-muted)]"
              )
            }
          >
            {Icon ? <Icon className="h-4 w-4 shrink-0" /> : null}
            <span className="truncate">{item.label}</span>
          </NavLink>
        );
      })}
    </nav>
  );
}
