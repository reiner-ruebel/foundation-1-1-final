import { PanelLeftClose, PanelLeftOpen } from "lucide-react";
import { useState } from "react";
import { Outlet } from "react-router-dom";
import { useAuth } from "../auth/useAuth";
import { filterNavItemsByAccess } from "../auth/permissionModel";
import { Button } from "../components/Button";
import { SidebarNav } from "../navigation/SidebarNav";
import { createFoundationThemeStyle } from "../theme/themeUtils";
import type { FoundationAppManifest } from "../types/appManifest";
import { cn } from "../utilities/cn";
import { OverlayHost } from "./OverlayHost";
import { ShellBody } from "./ShellBody";
import { ShellFooter } from "./ShellFooter";
import { TopBar } from "./TopBar";
import { normalizeFoundationLayout } from "./layoutConfig";

export function AppShell({ manifest }: { manifest: FoundationAppManifest }) {
  const { user } = useAuth();
  const layout = normalizeFoundationLayout(manifest.layout);
  const [isCollapsed, setIsCollapsed] = useState(layout.sidebar.defaultCollapsed);
  const navItems = filterNavItemsByAccess(manifest.navItems, user);
  const showSidebar = layout.sidebar.enabled && layout.shellVariant !== "top-nav";
  const showTopNav = layout.shellVariant === "top-nav";

  return (
    <div
      className={cn(
        "min-h-screen bg-[var(--foundation-color-background)] text-[var(--foundation-color-text)]",
        showTopNav ? "flex flex-col" : "flex"
      )}
      data-foundation-theme={manifest.appId}
      data-foundation-shell-variant={layout.shellVariant}
      style={createFoundationThemeStyle(manifest.theme)}
    >
      {showTopNav ? (
        <>
          <TopBar manifest={manifest} navItems={navItems} variant="top-nav" />
          <div className="flex min-w-0 flex-1 flex-col">
            <ShellBody layout={layout}>
              <Outlet />
            </ShellBody>
            <ShellFooter manifest={manifest} layout={layout} />
          </div>
          <OverlayHost layout={layout} />
        </>
      ) : (
        <>
          {showSidebar ? (
            <aside
              className={cn(
                "hidden shrink-0 border-r border-[var(--foundation-color-border)] bg-[var(--foundation-color-sidebar-background)] transition-all lg:block",
                isCollapsed ? "w-20" : "w-72"
              )}
            >
              <div className="flex h-16 items-center justify-between border-b border-[var(--foundation-color-border)] px-4">
                <div className={cn("flex items-center gap-3", isCollapsed && "justify-center")}>
                  <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-[var(--foundation-radius-control)] bg-[var(--foundation-color-primary)] font-bold text-[var(--foundation-color-on-primary)]">
                    {manifest.branding.logoText ?? "P"}
                  </div>
                  {!isCollapsed ? (
                    <div>
                      <p className="text-sm font-semibold text-[var(--foundation-color-text)]">{manifest.productName}</p>
                      <p className="text-xs text-[var(--foundation-color-text-subtle)]">{manifest.companyName}</p>
                    </div>
                  ) : null}
                </div>
                {layout.sidebar.collapsible && !isCollapsed ? (
                  <Button
                    variant="ghost"
                    size="sm"
                    icon={<PanelLeftClose className="h-4 w-4" />}
                    onClick={() => setIsCollapsed(true)}
                    title="Collapse sidebar"
                  />
                ) : null}
              </div>

              {isCollapsed ? (
                <div className="flex justify-center border-b border-[var(--foundation-color-border)] py-3">
                  <Button
                    variant="ghost"
                    size="sm"
                    icon={<PanelLeftOpen className="h-4 w-4" />}
                    onClick={() => setIsCollapsed(false)}
                    title="Expand sidebar"
                  />
                </div>
              ) : null}

              <SidebarNav items={navItems} isCollapsed={isCollapsed} />
            </aside>
          ) : null}

          <div className="flex min-w-0 flex-1 flex-col">
            {layout.header.enabled ? <TopBar manifest={manifest} /> : null}
            <ShellBody layout={layout}>
              <Outlet />
            </ShellBody>
            <ShellFooter manifest={manifest} layout={layout} />
            <OverlayHost layout={layout} />
          </div>
        </>
      )}
    </div>
  );
}
