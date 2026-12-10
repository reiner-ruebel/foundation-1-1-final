import { Fragment, useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type ReactNode } from "react";
import { Bell, ChevronDown, ChevronRight, ChevronUp, ChevronsLeft, ChevronsRight, LogOut, Menu, UserCircle } from "lucide-react";
import { Link, NavLink, Outlet, useLocation } from "react-router-dom";
import type {
  FoundationContentWidth,
  FoundationNavigationItem,
  FoundationNavigationSection,
  FoundationPageHeader,
  FoundationShellConfig,
  FoundationUserSummary
} from "../contracts";
import { MetronicBadge } from "../components/ui/Badge";
import { MetronicButton } from "../components/ui/Button";
import {
  MetronicDropdownMenu,
  MetronicDropdownMenuContent,
  MetronicDropdownMenuHeading,
  MetronicDropdownMenuItem,
  MetronicDropdownMenuLabel,
  MetronicDropdownMenuSeparator,
  MetronicDropdownMenuSub,
  MetronicDropdownMenuSubContent,
  MetronicDropdownMenuSubTrigger,
  MetronicDropdownMenuTrigger
} from "../components/ui/DropdownMenu";
import {
  MetronicSheet,
  MetronicSheetBody,
  MetronicSheetContent,
  MetronicSheetDescription,
  MetronicSheetHeader,
  MetronicSheetTitle,
  MetronicSheetTrigger
} from "../components/ui/Sheet";
import {
  MetronicTooltip,
  MetronicTooltipContent,
  MetronicTooltipProvider,
  MetronicTooltipTrigger
} from "../components/ui/Tooltip";
import { cn } from "../lib/cn";

export type FoundationMetronicShellProps = {
  config: FoundationShellConfig;
  children?: ReactNode;
};

type ShellStyle = CSSProperties & {
  "--foundation-metronic-footer-height"?: string;
  "--foundation-metronic-header-height"?: string;
  "--foundation-metronic-sidebar-collapsed-width"?: string;
  "--foundation-metronic-sidebar-expanded-width"?: string;
  "--foundation-metronic-sidebar-width"?: string;
};

export function FoundationMetronicShell({ config, children }: FoundationMetronicShellProps) {
  const [mobileOpen, setMobileOpen] = useState(false);
  const location = useLocation();
  const initials = useMemo(() => getUserInitials(config.user), [config.user]);
  const pageLayout = config.pageLayout ?? {};
  const contentWidth = pageLayout.contentWidth ?? "contained";
  const contentHeight = pageLayout.contentHeight;
  const showToolbar = pageLayout.showToolbar ?? true;
  const showBreadcrumbs = pageLayout.showBreadcrumbs ?? true;
  const showPageHeader = pageLayout.showPageHeader ?? true;
  const fallbackLogo = config.logo ?? "F";
  const footerFixed = config.footer?.fixed ?? false;
  const [footerHeight, setFooterHeight] = useState(44);
  const sidebarConfig = config.sidebar ?? {};
  const sidebarCollapsedControlled = sidebarConfig.collapsed !== undefined;
  const [uncontrolledDesktopCollapsed, setUncontrolledDesktopCollapsed] = useState(Boolean(config.sidebar?.defaultCollapsed));
  const desktopCollapsed = sidebarCollapsedControlled ? Boolean(sidebarConfig.collapsed) : uncontrolledDesktopCollapsed;
  const setDesktopCollapsed = useCallback(
    (nextCollapsed: boolean) => {
      if (!sidebarCollapsedControlled) {
        setUncontrolledDesktopCollapsed(nextCollapsed);
      }

      sidebarConfig.onCollapsedChange?.(nextCollapsed);
    },
    [sidebarCollapsedControlled, sidebarConfig]
  );
  const toggleDesktopCollapsed = useCallback(() => {
    setDesktopCollapsed(!desktopCollapsed);
  }, [desktopCollapsed, setDesktopCollapsed]);
  const sidebarCollapsible = sidebarConfig.collapsible ?? true;
  const sidebarExpandedWidth = sidebarConfig.expandedWidth ?? "280px";
  const sidebarCollapsedWidth = sidebarConfig.collapsedWidth ?? "72px";
  const homeHref = sidebarConfig.homeHref ?? "/";
  const shellStyle = useMemo<ShellStyle>(
    () => ({
      ...config.foundationTheme?.style,
      "--foundation-metronic-footer-height": `${footerHeight}px`,
      "--foundation-metronic-header-height": "60px",
      "--foundation-metronic-sidebar-collapsed-width": sidebarCollapsedWidth,
      "--foundation-metronic-sidebar-expanded-width": sidebarExpandedWidth,
      "--foundation-metronic-sidebar-width": desktopCollapsed ? sidebarCollapsedWidth : sidebarExpandedWidth
    }),
    [config.foundationTheme?.style, desktopCollapsed, footerHeight, sidebarCollapsedWidth, sidebarExpandedWidth]
  );
  const shellBodyStyle = useMemo<CSSProperties>(
    () => ({
      marginInlineStart: "var(--foundation-metronic-sidebar-width)",
      width: "calc(100% - var(--foundation-metronic-sidebar-width))"
    }),
    []
  );

  return (
    <MetronicTooltipProvider delayDuration={120}>
      <div
        className="min-h-screen bg-muted text-foreground"
        data-content-width={contentWidth}
        data-foundation-theme={config.foundationTheme?.id}
        data-footer-fixed={footerFixed || undefined}
        data-sidebar-collapsed={desktopCollapsed || undefined}
        style={shellStyle}
      >
      <MobileHeader
        config={config}
        fallbackLogo={fallbackLogo}
        homeHref={homeHref}
        initials={initials}
        mobileOpen={mobileOpen}
        setMobileOpen={setMobileOpen}
      />

      <aside
        className={cn(
          "foundation-metronic-shell-sidebar fixed bottom-0 top-0 z-20 shrink-0 flex-col border-e border-border bg-background",
          desktopCollapsed ? "items-center" : "items-stretch"
        )}
      >
        <SidebarBrand
          collapsed={desktopCollapsed}
          config={config}
          fallbackLogo={fallbackLogo}
          homeHref={homeHref}
          onToggle={toggleDesktopCollapsed}
          showToggle={sidebarCollapsible}
        />
        <DesktopNavigation collapsed={desktopCollapsed} currentPath={location.pathname} sections={config.navigation} />
        <SidebarFooter collapsed={desktopCollapsed} config={config} initials={initials} />
      </aside>

      <div className="foundation-metronic-shell-body flex h-screen min-h-screen min-w-0 flex-col overflow-hidden bg-background" style={shellBodyStyle}>
        <div
          className={cn(
            "kt-scrollable-y-auto flex min-h-0 grow flex-col pt-5",
            footerFixed && "pb-[var(--foundation-metronic-footer-height)]"
          )}
          data-shell-scroll-container
        >
          <main className={cn("grow", contentHeight === "available" && "flex min-h-0 flex-col")} role="main">
            {showToolbar ? <Toolbar contentWidth={contentWidth} header={config.pageHeader} showBreadcrumbs={showBreadcrumbs} /> : null}
            <div className={cn(
              contentContainerClassName(contentWidth),
              "flex flex-col gap-6",
              contentHeight === "available" ? "min-h-0 flex-1 pb-0" : "pb-6"
            )} data-shell-content-container>
              {config.pageHeader && showPageHeader ? <PageHeader header={config.pageHeader} /> : null}
              {children ?? <Outlet />}
            </div>
          </main>
          {!footerFixed ? <Footer appName={config.appName} config={config.footer} onHeightChange={setFooterHeight} /> : null}
        </div>
        {footerFixed ? <Footer appName={config.appName} config={config.footer} fixed onHeightChange={setFooterHeight} /> : null}
      </div>
      </div>
    </MetronicTooltipProvider>
  );
}

function MobileHeader({
  config,
  fallbackLogo,
  homeHref,
  initials,
  mobileOpen,
  setMobileOpen
}: {
  config: FoundationShellConfig;
  fallbackLogo: ReactNode;
  homeHref: string;
  initials: string;
  mobileOpen: boolean;
  setMobileOpen: (open: boolean) => void;
}) {
  const mobileLogo = config.logoSlots?.mobile ?? fallbackLogo;
  const hasCustomMobileLogo = Boolean(config.logoSlots?.mobile);

  return (
    <header className="foundation-metronic-shell-mobile-header fixed inset-x-0 top-0 z-30 h-(--foundation-metronic-header-height) shrink-0 items-center border-b border-border bg-background">
      <div className="container flex items-center justify-between gap-3">
        <Link className="flex min-w-0 items-center gap-2" to={homeHref}>
          {hasCustomMobileLogo ? (
            <span className="flex h-9 w-24 shrink-0 items-center text-foreground">{mobileLogo}</span>
          ) : (
            <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-primary text-sm font-semibold text-primary-foreground">
              {mobileLogo}
            </span>
          )}
          <span className="min-w-0">
            <span className="block truncate text-sm font-semibold">{config.appName}</span>
            {config.appSubtitle ? <span className="block truncate text-xs text-muted-foreground">{config.appSubtitle}</span> : null}
          </span>
        </Link>

        <div className="flex shrink-0 items-center gap-1 sm:gap-2">
          {config.notification ?? <DisabledNotificationsButton />}
          <UserDropdown collapsed config={config} initials={initials} side="bottom" />
          {config.onSignOut ? (
            <SidebarTooltip content="Logout" side="bottom">
              <MetronicButton aria-label="Logout" mode="icon" onClick={() => void config.onSignOut?.()} size="icon" type="button" variant="dim">
                <LogOut />
              </MetronicButton>
            </SidebarTooltip>
          ) : null}
          <MetronicSheet open={mobileOpen} onOpenChange={setMobileOpen}>
            <MetronicSheetTrigger asChild>
              <MetronicButton aria-label="Open navigation" mode="icon" size="icon" type="button" variant="dim">
                <Menu />
              </MetronicButton>
            </MetronicSheetTrigger>
            <MetronicSheetContent className="w-[min(22rem,calc(100vw-2rem))] gap-0 p-0" close side="left">
              <MetronicSheetHeader className="border-b border-border p-5">
                <MetronicSheetTitle>{config.appName}</MetronicSheetTitle>
                {config.appSubtitle ? <MetronicSheetDescription>{config.appSubtitle}</MetronicSheetDescription> : null}
              </MetronicSheetHeader>
              <MetronicSheetBody className="foundation-scroll-area flex flex-col gap-4 overflow-y-auto px-4 py-5">
                {config.navigation.map((section) => (
                  <MobileNavigationSection key={section.id} onNavigate={() => setMobileOpen(false)} section={section} />
                ))}
              </MetronicSheetBody>
            </MetronicSheetContent>
          </MetronicSheet>
        </div>
      </div>
    </header>
  );
}

function SidebarTooltip({
  children,
  content,
  onOpenChange,
  open,
  side = "right"
}: {
  children: ReactNode;
  content: ReactNode;
  onOpenChange?: (open: boolean) => void;
  open?: boolean;
  side?: "bottom" | "left" | "right" | "top";
}) {
  return (
    <MetronicTooltip open={open} onOpenChange={onOpenChange}>
      <MetronicTooltipTrigger asChild>{children}</MetronicTooltipTrigger>
      <MetronicTooltipContent align="center" side={side} variant="light">
        {content}
      </MetronicTooltipContent>
    </MetronicTooltip>
  );
}

function NavigationBadges({ compact = false, item }: { compact?: boolean; item: FoundationNavigationItem }) {
  const badgeSize: "sm" | "xs" = compact ? "xs" : "sm";

  return (
    <>
      {item.badge ? (
        <MetronicBadge appearance="light" size={badgeSize} variant="secondary">
          {item.badge}
        </MetronicBadge>
      ) : null}
      {item.soon ? (
        <MetronicBadge appearance="light" size={badgeSize} variant="secondary">
          {item.soonLabel ?? "Soon"}
        </MetronicBadge>
      ) : null}
      {item.disabledReason ? <span className="sr-only">{item.disabledReason}</span> : null}
    </>
  );
}

function navigationTooltipContent(item: FoundationNavigationItem) {
  return (
    <span className="inline-flex items-center gap-2">
      <span>{item.label}</span>
      {item.soon ? (
        <MetronicBadge appearance="light" size="xs" variant="secondary">
          {item.soonLabel ?? "Soon"}
        </MetronicBadge>
      ) : null}
    </span>
  );
}

function navigationState(item: FoundationNavigationItem) {
  if (item.soon) {
    return "soon";
  }

  if (item.disabled || (!item.href && !item.children?.length)) {
    return "disabled";
  }

  return undefined;
}

function isNavigationUnavailable(item: FoundationNavigationItem) {
  return Boolean(navigationState(item));
}

function SidebarBrand({
  collapsed,
  config,
  fallbackLogo,
  homeHref,
  onToggle,
  showToggle
}: {
  collapsed: boolean;
  config: FoundationShellConfig;
  fallbackLogo: ReactNode;
  homeHref: string;
  onToggle: () => void;
  showToggle: boolean;
}) {
  if (collapsed) {
    const collapsedLogo = config.logoSlots?.collapsed ?? fallbackLogo;

    return (
      <div className="flex shrink-0 flex-col items-center gap-2.5 px-2 pb-3 pt-4">
        <SidebarTooltip content={`${config.appName} home`}>
          <Link
            aria-label={`${config.appName} home`}
            className="grid size-10 place-items-center rounded-lg text-sm font-semibold text-foreground transition-colors hover:bg-muted"
            to={homeHref}
          >
            {collapsedLogo}
          </Link>
        </SidebarTooltip>
        {showToggle ? (
          <SidebarTooltip content="Expand sidebar">
            <MetronicButton
              aria-label="Expand sidebar"
              className="foundation-metronic-shell-sidebar-toggle"
              mode="icon"
              onClick={onToggle}
              size="sm"
              type="button"
              variant="dim"
            >
              <ChevronsRight aria-hidden="true" />
            </MetronicButton>
          </SidebarTooltip>
        ) : null}
      </div>
    );
  }

  const expandedLogo = config.logoSlots?.expanded;

  return (
    <div className="flex shrink-0 items-center gap-2 px-4 pb-4 pt-4">
      <Link
        aria-label={`${config.appName} home`}
        className="flex min-w-0 flex-1 items-center gap-3 rounded-md px-2 py-1.5 text-foreground transition-colors hover:bg-muted"
        to={homeHref}
      >
        {expandedLogo ? (
          <span className="flex min-w-0 flex-1 items-center">{expandedLogo}</span>
        ) : (
          <>
            <span className="grid size-9 shrink-0 place-items-center rounded-lg bg-primary text-sm font-semibold text-primary-foreground">{fallbackLogo}</span>
            <span className="min-w-0">
              <span className="block truncate text-sm font-semibold">{config.appName}</span>
              {config.appSubtitle ? <span className="block truncate text-xs text-muted-foreground">{config.appSubtitle}</span> : null}
            </span>
          </>
        )}
      </Link>
      {showToggle ? (
        <SidebarTooltip content="Collapse sidebar" side="bottom">
          <MetronicButton
            aria-label="Collapse sidebar"
            className="foundation-metronic-shell-sidebar-toggle"
            mode="icon"
            onClick={onToggle}
            size="sm"
            type="button"
            variant="dim"
          >
            <ChevronsLeft aria-hidden="true" />
          </MetronicButton>
        </SidebarTooltip>
      ) : null}
    </div>
  );
}

function DesktopNavigation({
  collapsed,
  currentPath,
  sections
}: {
  collapsed: boolean;
  currentPath: string;
  sections: FoundationNavigationSection[];
}) {
  const [openCollapsedItem, setOpenCollapsedItem] = useState<{ itemId: string; sectionId: string } | null>(null);
  const collapsedGroups = useMemo(
    () => sections.flatMap((section) =>
      section.items
        .filter((item) => item.children?.length)
        .map((item) => ({ itemId: item.id, sectionId: section.id }))
    ),
    [sections]
  );

  useEffect(() => {
    setOpenCollapsedItem(null);
  }, [collapsed, currentPath]);

  useEffect(() => {
    setOpenCollapsedItem((current) =>
      current && collapsedGroups.some((group) => group.itemId === current.itemId && group.sectionId === current.sectionId)
        ? current
        : null
    );
  }, [collapsedGroups]);

  return (
    <nav
      className={cn("kt-scrollable-y-auto flex min-h-0 grow flex-col py-2", collapsed ? "items-center gap-3 px-2" : "gap-5 px-4")}
      aria-label="Main navigation"
    >
      {sections.map((section) => (
        <DesktopNavigationSection
          collapsed={collapsed}
          currentPath={currentPath}
          key={section.id}
          onCollapsedItemOpenChange={(itemId, open) => {
            setOpenCollapsedItem((current) =>
              open
                ? { itemId, sectionId: section.id }
                : current?.itemId === itemId && current.sectionId === section.id
                  ? null
                  : current
            );
          }}
          openCollapsedItem={openCollapsedItem}
          section={section}
        />
      ))}
    </nav>
  );
}

function getCurrentGroupId(items: FoundationNavigationItem[], currentPath: string) {
  return items.find((item) => item.children?.length && hasCurrentLocation(item, currentPath))?.id ?? null;
}

function DesktopNavigationSection({
  collapsed,
  currentPath,
  onCollapsedItemOpenChange,
  openCollapsedItem,
  section
}: {
  collapsed: boolean;
  currentPath: string;
  onCollapsedItemOpenChange: (itemId: string, open: boolean) => void;
  openCollapsedItem: { itemId: string; sectionId: string } | null;
  section: FoundationNavigationSection;
}) {
  const [openGroupId, setOpenGroupId] = useState<string | null>(() => getCurrentGroupId(section.items, currentPath));
  const previousPath = useRef(currentPath);

  useEffect(() => {
    if (previousPath.current === currentPath) {
      return;
    }
    previousPath.current = currentPath;
    const currentGroupId = getCurrentGroupId(section.items, currentPath);

    if (currentGroupId) {
      setOpenGroupId(currentGroupId);
    }
  }, [currentPath, section.items]);

  useEffect(() => {
    setOpenGroupId((current) => {
      if (current === null) return null;
      return section.items.some((item) =>
        item.id === current && item.children?.length && !isNavigationUnavailable(item))
        ? current
        : getCurrentGroupId(section.items, currentPath);
    });
  }, [currentPath, section.items]);

  return (
    <section className={cn(collapsed ? "flex w-full flex-col items-center gap-1.5" : "w-full space-y-2")}>
      {section.label && !collapsed ? <h2 className="px-2.5 text-2xs font-semibold uppercase text-muted-foreground">{section.label}</h2> : null}
      <div className={cn(collapsed ? "flex w-full flex-col items-center gap-1.5" : "space-y-0.5")}>
        {section.items.map((item) =>
          collapsed ? (
            <CollapsedSidebarItem
              currentPath={currentPath}
              dropdownOpen={openCollapsedItem?.sectionId === section.id && openCollapsedItem.itemId === item.id}
              item={item}
              key={item.id}
              onDropdownOpenChange={(open) => onCollapsedItemOpenChange(item.id, open)}
            />
          ) : (
            <ExpandedSidebarItem
              currentPath={currentPath}
              groupOpen={item.children?.length ? openGroupId === item.id : undefined}
              item={item}
              key={item.id}
              onGroupOpenChange={item.children?.length ? (open) => setOpenGroupId(open ? item.id : null) : undefined}
            />
          )
        )}
      </div>
    </section>
  );
}

function ExpandedSidebarItem({
  currentPath,
  depth = 0,
  groupOpen,
  item,
  onGroupOpenChange
}: {
  currentPath: string;
  depth?: number;
  groupOpen?: boolean;
  item: FoundationNavigationItem;
  onGroupOpenChange?: (open: boolean) => void;
}) {
  const current = isCurrentLocation(item, currentPath);
  const containsCurrent = hasCurrentLocation(item, currentPath);
  const hasChildren = Boolean(item.children?.length);
  const unavailable = isNavigationUnavailable(item);
  const [localGroupOpen, setLocalGroupOpen] = useState(hasChildren && containsCurrent);
  const itemGroupOpen = groupOpen ?? localGroupOpen;
  const setItemGroupOpen = onGroupOpenChange ?? setLocalGroupOpen;
  const childItems = useMemo(() => item.children ?? [], [item.children]);
  const activeChildGroupId = getCurrentGroupId(childItems, currentPath);
  const [openChildGroupId, setOpenChildGroupId] = useState<string | null>(null);
  const GroupIndicator = itemGroupOpen ? ChevronUp : ChevronDown;
  const labelClassName = cn("min-w-0 flex-1 truncate text-left", depth > 0 ? "text-2sm font-normal" : "text-sm font-medium");
  const content = (
    <>
      {item.icon ? (
        <span className="grid size-4 shrink-0 place-items-center [&_svg:not([class*=size-])]:size-4">{item.icon}</span>
      ) : (
        <span className="size-4 shrink-0" />
      )}
      <span className={labelClassName}>{item.label}</span>
      <NavigationBadges compact={depth > 0} item={item} />
      {hasChildren ? (
        <GroupIndicator
          className="size-4 shrink-0 text-muted-foreground"
          aria-hidden="true"
          data-sidebar-group-indicator={itemGroupOpen ? "open" : "closed"}
        />
      ) : null}
    </>
  );

  useEffect(() => {
    if (hasChildren && containsCurrent && groupOpen === undefined) {
      setLocalGroupOpen(true);
    }
  }, [containsCurrent, groupOpen, hasChildren]);

  useEffect(() => {
    if (!itemGroupOpen) {
      setOpenChildGroupId(null);
    }
  }, [itemGroupOpen]);

  useEffect(() => {
    setOpenChildGroupId((currentOpenChildGroupId) => {
      if (!currentOpenChildGroupId) {
        return null;
      }

      const stillAvailable = childItems.some(
        (child) => child.id === currentOpenChildGroupId && child.children?.length && !isNavigationUnavailable(child)
      );

      if (!stillAvailable || currentOpenChildGroupId === activeChildGroupId) {
        return null;
      }

      return currentOpenChildGroupId;
    });
  }, [activeChildGroupId, childItems]);

  if (!hasChildren) {
    return renderExpandedSidebarRow(item, content, current, depth);
  }

  const toggleLabel = `${itemGroupOpen ? "Collapse" : "Expand"} ${item.label}`;

  return (
    <div className="space-y-1">
      <button
        aria-disabled={unavailable || undefined}
        aria-expanded={itemGroupOpen}
        aria-label={toggleLabel}
        className={cn(expandedSidebarItemClassName(depth, current), item.disabled && "opacity-60")}
        data-navigation-state={navigationState(item)}
        onClick={() => {
          if (!unavailable) {
            setItemGroupOpen(!itemGroupOpen);
          }
        }}
        type="button"
      >
        {content}
      </button>
      {itemGroupOpen ? (
        <div className="ms-5 space-y-1 border-s border-border/80 ps-2">
          {childItems.map((child) => {
            const childHasChildren = Boolean(child.children?.length);
            const childContainsCurrent = childHasChildren && child.id === activeChildGroupId;

            return (
              <ExpandedSidebarItem
                currentPath={currentPath}
                depth={depth + 1}
                groupOpen={childHasChildren ? childContainsCurrent || openChildGroupId === child.id : undefined}
                item={child}
                key={child.id}
                onGroupOpenChange={childHasChildren ? (open) => {
                  if (childContainsCurrent) {
                    return;
                  }

                  setOpenChildGroupId((currentOpenChildGroupId) =>
                    open ? child.id : currentOpenChildGroupId === child.id ? null : currentOpenChildGroupId
                  );
                } : undefined}
              />
            );
          })}
        </div>
      ) : null}
    </div>
  );
}

function renderExpandedSidebarRow(item: FoundationNavigationItem, content: ReactNode, current: boolean, depth: number) {
  const unavailable = isNavigationUnavailable(item);
  const state = navigationState(item);

  if (unavailable) {
    return (
      <button
        className={cn(expandedSidebarItemClassName(depth, current), item.disabled && "opacity-60")}
        aria-current={current ? "page" : undefined}
        aria-disabled="true"
        data-navigation-state={state}
        onClick={(event) => event.preventDefault()}
        type="button"
      >
        {content}
      </button>
    );
  }

  const href = item.href;

  if (!href) {
    return null;
  }

  if (item.external) {
    return (
      <a className={expandedSidebarItemClassName(depth, current)} href={href} rel="noreferrer" target="_blank">
        {content}
      </a>
    );
  }

  return (
    <NavLink className={({ isActive }) => expandedSidebarItemClassName(depth, isActive || current)} to={href}>
      {content}
    </NavLink>
  );
}

function expandedSidebarItemClassName(depth: number, current: boolean) {
  return cn(
    "group flex w-full items-center justify-start gap-2 rounded-md px-2.5 py-1.5 text-left text-muted-foreground transition-colors hover:bg-muted/70 hover:text-foreground focus-visible:bg-muted/80 focus-visible:text-foreground",
    depth > 0 ? "min-h-8 ps-2 text-2sm font-normal" : "min-h-9 text-sm font-medium",
    current && "bg-muted/80 text-foreground"
  );
}

function CollapsedSidebarItem({
  currentPath,
  dropdownOpen,
  item,
  onDropdownOpenChange
}: {
  currentPath: string;
  dropdownOpen: boolean;
  item: FoundationNavigationItem;
  onDropdownOpenChange: (open: boolean) => void;
}) {
  const current = hasCurrentLocation(item, currentPath);
  const icon = item.icon ? <span className="grid size-[1.125rem] place-items-center">{item.icon}</span> : <span className="size-[1.125rem]" />;
  const [tooltipOpen, setTooltipOpen] = useState(false);
  const previousPathRef = useRef(currentPath);
  const suppressTooltipRef = useRef(false);
  const suppressTooltipTimeoutRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  const suppressTooltipBriefly = useCallback(() => {
    suppressTooltipRef.current = true;

    if (suppressTooltipTimeoutRef.current) {
      clearTimeout(suppressTooltipTimeoutRef.current);
    }

    suppressTooltipTimeoutRef.current = setTimeout(() => {
      suppressTooltipRef.current = false;
      suppressTooltipTimeoutRef.current = null;
    }, 500);
  }, []);
  const handleTooltipOpenChange = useCallback(
    (nextOpen: boolean) => {
      setTooltipOpen(nextOpen && !dropdownOpen && !suppressTooltipRef.current);
    },
    [dropdownOpen]
  );
  const handleDropdownOpenChange = useCallback((nextOpen: boolean) => {
    onDropdownOpenChange(nextOpen);

    if (nextOpen) {
      setTooltipOpen(false);
    }
  }, [onDropdownOpenChange]);
  const handleDropdownNavigation = useCallback(() => {
    suppressTooltipBriefly();
    onDropdownOpenChange(false);
    setTooltipOpen(false);
  }, [onDropdownOpenChange, suppressTooltipBriefly]);
  const releaseTooltipSuppression = useCallback(() => {
    suppressTooltipRef.current = false;
  }, []);
  const handleLeafClick = useCallback((event: { currentTarget: HTMLElement; detail: number }) => {
    if (event.detail === 0) {
      return;
    }

    const target = event.currentTarget;
    window.setTimeout(() => target.blur(), 0);
  }, []);

  useEffect(() => {
    if (previousPathRef.current !== currentPath) {
      previousPathRef.current = currentPath;
      suppressTooltipBriefly();
      onDropdownOpenChange(false);
      setTooltipOpen(false);
    }
  }, [currentPath, onDropdownOpenChange, suppressTooltipBriefly]);

  useEffect(
    () => () => {
      if (suppressTooltipTimeoutRef.current) {
        clearTimeout(suppressTooltipTimeoutRef.current);
      }
    },
    []
  );

  if (item.children?.length) {
    return (
      <MetronicDropdownMenu modal={false} open={dropdownOpen} onOpenChange={handleDropdownOpenChange}>
        <SidebarTooltip content={navigationTooltipContent(item)} onOpenChange={handleTooltipOpenChange} open={tooltipOpen}>
          <MetronicDropdownMenuTrigger asChild>
            <MetronicButton
              aria-label={item.label}
              className={collapsedSidebarItemClassName}
              data-here={current || undefined}
              mode="icon"
              onBlur={releaseTooltipSuppression}
              onPointerLeave={releaseTooltipSuppression}
              size="icon"
              type="button"
              variant="inverse"
            >
              {icon}
            </MetronicButton>
          </MetronicDropdownMenuTrigger>
        </SidebarTooltip>
        <MetronicDropdownMenuContent align="start" className="w-64" side="right">
          <NavigationFlyoutHeading>{item.label}</NavigationFlyoutHeading>
          {item.children.map((child) => (
            <DropdownNavigationItem currentPath={currentPath} item={child} key={child.id} onNavigate={handleDropdownNavigation} />
          ))}
        </MetronicDropdownMenuContent>
      </MetronicDropdownMenu>
    );
  }

  if (isNavigationUnavailable(item)) {
    return (
      <SidebarTooltip content={navigationTooltipContent(item)}>
        <button
          className={cn(collapsedSidebarItemClassName, item.disabled && "opacity-60")}
          aria-current={current ? "page" : undefined}
          aria-disabled="true"
          aria-label={item.soon ? `${item.label} (${item.soonLabel ?? "Soon"})` : item.label}
          data-navigation-state={navigationState(item)}
          onClick={(event) => event.preventDefault()}
          type="button"
        >
          {icon}
        </button>
      </SidebarTooltip>
    );
  }

  if (item.external) {
    const href = item.href;

    if (!href) {
      return null;
    }

    return (
      <SidebarTooltip content={navigationTooltipContent(item)}>
        <a
          aria-label={item.label}
          className={cn(collapsedSidebarItemClassName, current && "bg-muted/80 text-foreground")}
          href={href}
          onClick={handleLeafClick}
          rel="noreferrer"
          target="_blank"
        >
          {icon}
        </a>
      </SidebarTooltip>
    );
  }

  const href = item.href;

  if (!href) {
    return null;
  }

  return (
    <SidebarTooltip content={navigationTooltipContent(item)}>
      <NavLink
        aria-label={item.label}
        className={cn(collapsedSidebarItemClassName, current && "bg-muted/80 text-foreground")}
        onClick={handleLeafClick}
        to={href}
      >
        {icon}
      </NavLink>
    </SidebarTooltip>
  );
}

const collapsedSidebarItemClassName =
  "flex size-10 items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-muted/70 hover:text-foreground data-[state=open]:bg-muted/80 data-[state=open]:text-foreground data-[here=true]:bg-muted/80 data-[here=true]:text-foreground [&_svg:not([class*=size-])]:size-[1.125rem]";

function NavigationFlyoutHeading({ children }: { children: ReactNode }) {
  return (
    <MetronicDropdownMenuHeading data-navigation-flyout-heading>
      {children}
    </MetronicDropdownMenuHeading>
  );
}

function DropdownNavigationItem({
  currentPath,
  item,
  onNavigate
}: {
  currentPath: string;
  item: FoundationNavigationItem;
  onNavigate?: () => void;
}) {
  const current = hasCurrentLocation(item, currentPath);

  if (isNavigationUnavailable(item)) {
    return (
      <MetronicDropdownMenuItem
        aria-disabled="true"
        className={cn(item.disabled && "opacity-60")}
        data-navigation-state={navigationState(item)}
        onSelect={(event) => event.preventDefault()}
      >
        {item.icon}
        <span className="min-w-0 flex-1 truncate">{item.label}</span>
        <NavigationBadges item={item} />
      </MetronicDropdownMenuItem>
    );
  }

  if (item.children?.length) {
    return (
      <MetronicDropdownMenuSub>
        <MetronicDropdownMenuSubTrigger data-here={current || undefined}>
          {item.icon}
          {item.label}
        </MetronicDropdownMenuSubTrigger>
        <MetronicDropdownMenuSubContent className="w-60">
          <NavigationFlyoutHeading>{item.label}</NavigationFlyoutHeading>
          {item.children.map((child) => (
            <DropdownNavigationItem currentPath={currentPath} item={child} key={child.id} onNavigate={onNavigate} />
          ))}
        </MetronicDropdownMenuSubContent>
      </MetronicDropdownMenuSub>
    );
  }

  if (!item.href) {
    return (
      <MetronicDropdownMenuItem disabled>
        {item.icon}
        {item.label}
      </MetronicDropdownMenuItem>
    );
  }

  if (item.external) {
    return (
      <MetronicDropdownMenuItem asChild data-active={current || undefined} onSelect={onNavigate}>
        <a href={item.href} rel="noreferrer" target="_blank">
          {item.icon}
          <span>{item.label}</span>
          <NavigationBadges item={item} />
        </a>
      </MetronicDropdownMenuItem>
    );
  }

  return (
    <MetronicDropdownMenuItem asChild data-active={current || undefined} onSelect={onNavigate}>
      <NavLink to={item.href}>
        {item.icon}
        <span>{item.label}</span>
        <NavigationBadges item={item} />
      </NavLink>
    </MetronicDropdownMenuItem>
  );
}

function MobileNavigationSection({
  onNavigate,
  section
}: {
  onNavigate: () => void;
  section: FoundationNavigationSection;
}) {
  return (
    <section className="space-y-2">
      {section.label ? <h2 className="px-2 text-xs font-semibold uppercase text-muted-foreground">{section.label}</h2> : null}
      <div className="space-y-1">
        {section.items.map((item) => (
          <MobileNavigationItem item={item} key={item.id} onNavigate={onNavigate} />
        ))}
      </div>
    </section>
  );
}

function MobileNavigationItem({
  depth = 0,
  item,
  onNavigate
}: {
  depth?: number;
  item: FoundationNavigationItem;
  onNavigate: () => void;
}) {
  const content = (
    <>
      {item.icon ? <span className="grid size-5 shrink-0 place-items-center">{item.icon}</span> : null}
      <span className="min-w-0 flex-1 truncate">{item.label}</span>
      <NavigationBadges item={item} />
    </>
  );
  const unavailable = isNavigationUnavailable(item);

  return (
    <div className="space-y-1">
      {item.href && !unavailable ? (
        item.external ? (
          <a className={mobileItemClassName(depth)} href={item.href} rel="noreferrer" target="_blank">
            {content}
          </a>
        ) : (
          <NavLink className={({ isActive }) => cn(mobileItemClassName(depth), isActive && "bg-muted/80 text-foreground")} onClick={onNavigate} to={item.href}>
            {content}
          </NavLink>
        )
      ) : (
        <button
          className={cn(mobileItemClassName(depth), "w-full", item.disabled && "opacity-60")}
          aria-disabled={unavailable || undefined}
          data-navigation-state={navigationState(item)}
          onClick={(event) => event.preventDefault()}
          type="button"
        >
          {content}
          {item.children?.length ? <ChevronRight className="size-4 text-muted-foreground" /> : null}
        </button>
      )}
      {item.children?.length ? (
        <div className="space-y-1">
          {item.children.map((child) => (
            <MobileNavigationItem depth={depth + 1} item={child} key={child.id} onNavigate={onNavigate} />
          ))}
        </div>
      ) : null}
    </div>
  );
}

function mobileItemClassName(depth: number) {
  return cn(
    "flex min-h-10 items-center gap-3 rounded-lg px-3 text-sm font-medium text-muted-foreground transition-colors hover:bg-muted/70 hover:text-foreground",
    depth > 0 && "ms-4"
  );
}

function SidebarFooter({
  collapsed,
  config,
  initials
}: {
  collapsed: boolean;
  config: FoundationShellConfig;
  initials: string;
}) {
  const sessionIndicator = config.sessionIndicator?.docked ??
    (collapsed ? config.sessionIndicator?.compact : config.sessionIndicator?.expanded);

  if (collapsed) {
    return (
      <div className="w-full shrink-0 border-t border-border">
        <div className="flex flex-col items-center gap-2.5 px-2 py-4" data-foundation-sidebar-footer-controls="compact">
          {config.notification ?? <DisabledNotificationsButton />}
          <UserDropdown collapsed config={config} initials={initials} />
          {config.onSignOut ? (
            <SidebarTooltip content="Logout">
              <MetronicButton aria-label="Logout" mode="icon" onClick={() => void config.onSignOut?.()} size="icon" type="button" variant="dim">
                <LogOut />
              </MetronicButton>
            </SidebarTooltip>
          ) : null}
        </div>
        {sessionIndicator ? (
          <div
            className="h-[var(--foundation-metronic-footer-height)] w-full shrink-0 overflow-hidden"
            data-foundation-session-slot="docked"
          >
            {sessionIndicator}
          </div>
        ) : null}
      </div>
    );
  }

  return (
    <div className="w-full shrink-0 border-t border-border">
      <div className="px-4 py-4" data-foundation-sidebar-footer-controls="expanded">
        <div className="mb-3 flex items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            {config.notification ?? <DisabledNotificationsButton />}
          </div>
          {config.onSignOut ? (
            <SidebarTooltip content="Logout" side="top">
              <MetronicButton aria-label="Logout" mode="icon" onClick={() => void config.onSignOut?.()} size="icon" type="button" variant="dim">
                <LogOut />
              </MetronicButton>
            </SidebarTooltip>
          ) : null}
        </div>
        <UserDropdown collapsed={false} config={config} initials={initials} />
      </div>
      {sessionIndicator ? (
        <div
          className="h-[var(--foundation-metronic-footer-height)] w-full shrink-0 overflow-hidden"
          data-foundation-session-slot="docked"
        >
          {sessionIndicator}
        </div>
      ) : null}
    </div>
  );
}

function DisabledNotificationsButton() {
  return (
    <SidebarTooltip content="Notifications are not enabled" side="top">
      <MetronicButton aria-disabled="true" aria-label="Notifications are not enabled" className="cursor-not-allowed opacity-60" mode="icon" onClick={(event) => event.preventDefault()} size="icon" type="button" variant="dim">
        <Bell />
      </MetronicButton>
    </SidebarTooltip>
  );
}

function UserDropdown({
  collapsed,
  config,
  initials,
  side = "right"
}: {
  collapsed: boolean;
  config: FoundationShellConfig;
  initials: string;
  side?: "bottom" | "right";
}) {
  const user = config.user;
  const [collapsedMenuOpen, setCollapsedMenuOpen] = useState(false);
  const [collapsedTooltipOpen, setCollapsedTooltipOpen] = useState(false);
  const suppressCollapsedTooltipRef = useRef(false);
  const suppressCollapsedTooltipTimeoutRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  const suppressCollapsedTooltipBriefly = useCallback(() => {
    suppressCollapsedTooltipRef.current = true;

    if (suppressCollapsedTooltipTimeoutRef.current) {
      clearTimeout(suppressCollapsedTooltipTimeoutRef.current);
    }

    suppressCollapsedTooltipTimeoutRef.current = setTimeout(() => {
      suppressCollapsedTooltipRef.current = false;
      suppressCollapsedTooltipTimeoutRef.current = null;
    }, 500);
  }, []);
  const handleCollapsedMenuOpenChange = useCallback(
    (nextOpen: boolean) => {
      setCollapsedMenuOpen(nextOpen);
      setCollapsedTooltipOpen(false);

      if (!nextOpen) {
        suppressCollapsedTooltipBriefly();
      }
    },
    [suppressCollapsedTooltipBriefly]
  );
  const handleCollapsedTooltipOpenChange = useCallback(
    (nextOpen: boolean) => {
      setCollapsedTooltipOpen(nextOpen && !collapsedMenuOpen && !suppressCollapsedTooltipRef.current);
    },
    [collapsedMenuOpen]
  );

  useEffect(
    () => () => {
      if (suppressCollapsedTooltipTimeoutRef.current) {
        clearTimeout(suppressCollapsedTooltipTimeoutRef.current);
      }
    },
    []
  );

  return (
    <MetronicDropdownMenu open={collapsed ? collapsedMenuOpen : undefined} onOpenChange={collapsed ? handleCollapsedMenuOpenChange : undefined}>
      {collapsed ? (
        <MetronicTooltip open={collapsedTooltipOpen} onOpenChange={handleCollapsedTooltipOpenChange}>
          <MetronicTooltipTrigger asChild>
            <MetronicDropdownMenuTrigger asChild>
              <MetronicButton
                aria-label="User menu"
                className="foundation-metronic-shell-user-trigger"
                mode="icon"
                size="icon"
                type="button"
                variant="dim"
              >
                <UserCircle aria-hidden="true" />
              </MetronicButton>
            </MetronicDropdownMenuTrigger>
          </MetronicTooltipTrigger>
          <MetronicTooltipContent align="center" side={side} variant="light">
            {user?.displayName ?? "User menu"}
          </MetronicTooltipContent>
        </MetronicTooltip>
      ) : (
        <MetronicDropdownMenuTrigger asChild>
            <button
              aria-label="User menu"
              className="flex w-full min-w-0 items-center gap-3 rounded-lg border border-border bg-background p-2 text-left shadow-xs transition hover:border-primary/40"
              type="button"
            >
              <UserAvatar initials={initials} user={user} />
              <span className="min-w-0">
                <span className="block truncate text-sm font-medium text-foreground">{user?.displayName ?? "Foundation user"}</span>
                <span className="block truncate text-xs text-muted-foreground">{user?.roleLabel ?? user?.email ?? "Authenticated session"}</span>
              </span>
            </button>
        </MetronicDropdownMenuTrigger>
      )}
      <MetronicDropdownMenuContent align="end" className="w-64" side={side}>
        <MetronicDropdownMenuLabel>
          <span className="block truncate text-sm font-medium text-foreground">{user?.displayName ?? "Foundation user"}</span>
          <span className="block truncate text-xs text-muted-foreground">{user?.email ?? user?.roleLabel ?? "Authenticated session"}</span>
        </MetronicDropdownMenuLabel>
        <MetronicDropdownMenuSeparator />
        <MetronicDropdownMenuItem disabled>
          <UserCircle />
          {user?.roleLabel ?? "Application user"}
        </MetronicDropdownMenuItem>
        {config.onSignOut ? (
          <>
            <MetronicDropdownMenuSeparator />
            <MetronicDropdownMenuItem onSelect={() => void config.onSignOut?.()} variant="destructive">
              <LogOut />
              Logout
            </MetronicDropdownMenuItem>
          </>
        ) : null}
      </MetronicDropdownMenuContent>
    </MetronicDropdownMenu>
  );
}

function UserAvatar({ initials, user }: { initials: string; user?: FoundationUserSummary }) {
  if (user?.avatarUrl) {
    return <img alt="" className="size-9 shrink-0 rounded-md object-cover" src={user.avatarUrl} />;
  }

  return <span className="grid size-9 shrink-0 place-items-center rounded-md bg-background text-sm font-semibold text-foreground">{initials}</span>;
}

function Toolbar({
  contentWidth,
  header,
  showBreadcrumbs
}: {
  contentWidth: FoundationContentWidth;
  header?: FoundationPageHeader;
  showBreadcrumbs: boolean;
}) {
  if (!header) {
    return null;
  }

  return (
    <div className="pb-5">
      <div className={cn(contentContainerClassName(contentWidth), "flex flex-wrap items-center justify-between gap-3")}>
        <div className="flex min-w-0 flex-wrap items-center gap-1 lg:gap-5">
          <h1 className="text-base font-medium text-foreground">{header.title}</h1>
          {showBreadcrumbs ? <ToolbarBreadcrumbs breadcrumbs={header.breadcrumbs ?? []} /> : null}
        </div>
        {header.actions ? <div className="flex flex-wrap items-center gap-2.5">{header.actions}</div> : null}
      </div>
    </div>
  );
}

function ToolbarBreadcrumbs({ breadcrumbs }: { breadcrumbs: NonNullable<FoundationPageHeader["breadcrumbs"]> }) {
  if (!breadcrumbs.length) {
    return null;
  }

  return (
    <nav className="flex flex-wrap items-center gap-1 text-sm" aria-label="Breadcrumb">
      {breadcrumbs.map((breadcrumb, index) => {
        const isLast = index === breadcrumbs.length - 1;
        return (
          <Fragment key={`${breadcrumb.label}-${index}`}>
            {breadcrumb.href && !isLast ? (
              <Link className="text-secondary-foreground hover:text-primary" to={breadcrumb.href}>
                {breadcrumb.label}
              </Link>
            ) : (
              <span className={isLast ? "text-foreground" : "text-secondary-foreground"}>{breadcrumb.label}</span>
            )}
            {!isLast ? <span className="text-muted-foreground">/</span> : null}
          </Fragment>
        );
      })}
    </nav>
  );
}

function PageHeader({ header }: { header: FoundationPageHeader }) {
  return (
    <div className="flex flex-col gap-4 border-b border-border pb-5 lg:flex-row lg:items-end lg:justify-between">
      <div className="min-w-0 space-y-2">
        {header.eyebrow ? <p className="text-xs font-semibold uppercase text-muted-foreground">{header.eyebrow}</p> : null}
        <h2 className="text-2xl font-semibold tracking-normal text-foreground">{header.title}</h2>
        {header.description ? <div className="max-w-3xl text-sm text-muted-foreground">{header.description}</div> : null}
        {header.toolbar ? <div className="pt-2">{header.toolbar}</div> : null}
      </div>
    </div>
  );
}

function Footer({
  appName,
  config,
  fixed = false,
  onHeightChange
}: {
  appName: string;
  config?: FoundationShellConfig["footer"];
  fixed?: boolean;
  onHeightChange?: (height: number) => void;
}) {
  const content = config?.content ?? <span className="block text-center">2026 {appName}</span>;
  const footerRef = useRef<HTMLElement>(null);

  useEffect(() => {
    const footer = footerRef.current;
    if (!footer || !onHeightChange) {
      return;
    }

    const publishHeight = () => {
      const nextHeight = Math.ceil(footer.getBoundingClientRect().height);
      if (nextHeight > 0) {
        onHeightChange(nextHeight);
      }
    };

    publishHeight();
    if (typeof ResizeObserver === "undefined") {
      window.addEventListener("resize", publishHeight);
      return () => window.removeEventListener("resize", publishHeight);
    }

    const observer = new ResizeObserver(publishHeight);
    observer.observe(footer);
    return () => observer.disconnect();
  }, [onHeightChange]);

  return (
    <footer
      ref={footerRef}
      className={cn(
        "foundation-metronic-shell-footer",
        config?.content ? "text-xs" : "border-t border-border py-3 text-xs text-muted-foreground",
        fixed && "shrink-0 bg-background",
        config?.className
      )}
      data-footer-fixed={fixed || undefined}
    >
      {content}
    </footer>
  );
}

function contentContainerClassName(contentWidth: FoundationContentWidth) {
  if (contentWidth === "fluid") {
    return "w-full max-w-none px-3 sm:px-4";
  }

  if (contentWidth === "workbench") {
    return "w-full max-w-none px-2.5 sm:px-3 lg:px-4";
  }

  return "container";
}

function hasCurrentLocation(item: FoundationNavigationItem, currentPath: string): boolean {
  if (isCurrentLocation(item, currentPath)) {
    return true;
  }

  return Boolean(item.children?.some((child) => hasCurrentLocation(child, currentPath)));
}

function isCurrentLocation(item: FoundationNavigationItem, currentPath: string): boolean {
  if (item.href && currentPath === item.href) {
    return true;
  }

  return false;
}

function getUserInitials(user?: FoundationUserSummary): string {
  if (user?.initials) {
    return user.initials;
  }

  const source = user?.displayName ?? user?.email ?? "Foundation User";
  const initials = source
    .split(/[ @._-]+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((part) => part[0]?.toUpperCase())
    .join("");

  return initials || "FU";
}
