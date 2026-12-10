import { ChevronDown } from "lucide-react";
import { NavLink } from "react-router-dom";
import { cn } from "../utilities/cn";
import type { FoundationNavItem } from "../types/appManifest";

type SidebarNavProps = {
  items: FoundationNavItem[];
  isCollapsed: boolean;
};

export function SidebarNav({ items, isCollapsed }: SidebarNavProps) {
  return (
    <nav className="grid gap-1 px-3 py-4">
      {items.map((item) => (
        <NavNode item={item} isCollapsed={isCollapsed} key={item.id} />
      ))}
    </nav>
  );
}

function NavNode({ item, isCollapsed }: { item: FoundationNavItem; isCollapsed: boolean }) {
  const Icon = item.icon;

  if (item.children?.length) {
    return (
      <div className="grid gap-1">
        <div
          className={cn(
            "flex h-9 items-center gap-3 rounded-[var(--foundation-radius-control)] px-3 text-sm font-medium text-[var(--foundation-color-text-subtle)]",
            isCollapsed && "justify-center px-0"
          )}
          title={isCollapsed ? item.label : undefined}
        >
          {Icon ? <Icon className="h-4 w-4 shrink-0" /> : null}
          {!isCollapsed ? (
            <>
              <span className="flex-1">{item.label}</span>
              <ChevronDown className="h-4 w-4" />
            </>
          ) : null}
        </div>
        {!isCollapsed ? (
          <div className="ml-5 grid gap-1 border-l border-[var(--foundation-color-border)] pl-3">
            {item.children.map((child) => (
              <NavLinkItem item={child} isCollapsed={false} key={child.id} />
            ))}
          </div>
        ) : null}
      </div>
    );
  }

  return <NavLinkItem item={item} isCollapsed={isCollapsed} />;
}

function NavLinkItem({ item, isCollapsed }: { item: FoundationNavItem; isCollapsed: boolean }) {
  const Icon = item.icon;

  return (
    <NavLink
      to={item.path ?? "#"}
      className={({ isActive }) =>
        cn(
          "flex h-9 items-center gap-3 rounded-[var(--foundation-radius-control)] px-3 text-sm font-medium transition",
          isCollapsed && "justify-center px-0",
          isActive
            ? "bg-[var(--foundation-color-sidebar-active-background)] text-[var(--foundation-color-primary)]"
            : "text-[var(--foundation-color-text-muted)] hover:bg-[var(--foundation-color-surface-muted)]"
        )
      }
      title={isCollapsed ? item.label : undefined}
    >
      {Icon ? <Icon className="h-4 w-4 shrink-0" /> : null}
      {!isCollapsed ? <span>{item.label}</span> : null}
    </NavLink>
  );
}
