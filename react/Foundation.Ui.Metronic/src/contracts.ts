import type { CSSProperties, ReactNode } from "react";

export type FoundationNavigationItem = {
  id: string;
  label: string;
  href?: string;
  icon?: ReactNode;
  badge?: string;
  disabled?: boolean;
  disabledReason?: ReactNode;
  soon?: boolean;
  soonLabel?: ReactNode;
  external?: boolean;
  children?: FoundationNavigationItem[];
};

export type FoundationNavigationSection = {
  id: string;
  label?: string;
  items: FoundationNavigationItem[];
};

export type FoundationPageHeader = {
  title: string;
  description?: ReactNode;
  eyebrow?: string;
  breadcrumbs?: Array<{
    label: string;
    href?: string;
  }>;
  actions?: ReactNode;
  toolbar?: ReactNode;
};

export type FoundationContentWidth = "contained" | "fluid" | "workbench";

export type FoundationPageLayout = {
  contentWidth?: FoundationContentWidth;
  /**
   * Lets a route reserve the shell's remaining viewport height for a workspace
   * whose own panes manage scrolling. This is deliberately application-neutral.
   */
  contentHeight?: "available";
  showToolbar?: boolean;
  showBreadcrumbs?: boolean;
  showPageHeader?: boolean;
};

export type FoundationSidebarConfig = {
  collapsible?: boolean;
  collapsed?: boolean;
  onCollapsedChange?: (collapsed: boolean) => void;
  defaultCollapsed?: boolean;
  expandedWidth?: string;
  collapsedWidth?: string;
  homeHref?: string;
};

export type FoundationFooterConfig = {
  fixed?: boolean;
  content?: ReactNode;
  className?: string;
};

export type FoundationUserSummary = {
  displayName: string;
  email?: string;
  initials?: string;
  roleLabel?: string;
  avatarUrl?: string;
};

export type FoundationShellLogoSlots = {
  expanded?: ReactNode;
  collapsed?: ReactNode;
  mobile?: ReactNode;
};

export type FoundationShellConfig = {
  appName: string;
  appSubtitle?: string;
  logo?: ReactNode;
  logoSlots?: FoundationShellLogoSlots;
  navigation: FoundationNavigationSection[];
  pageHeader?: FoundationPageHeader;
  pageLayout?: FoundationPageLayout;
  sidebar?: FoundationSidebarConfig;
  footer?: FoundationFooterConfig;
  /**
   * Application-composed session presentation. Metronic deliberately does not
   * import an application's auth context or session controller. `docked` is the
   * canonical presentation and is placed identically at either sidebar width;
   * compact/expanded remain compatibility fallbacks for existing hosts.
   */
  sessionIndicator?: {
    docked?: ReactNode;
    compact?: ReactNode;
    expanded?: ReactNode;
  };
  /** Application-composed authenticated notification control. The shell owns
   * placement only; notification data and authorization remain host-owned. */
  notification?: ReactNode;
  user?: FoundationUserSummary;
  onSignOut?: () => void;
  foundationTheme?: {
    id?: string;
    style?: CSSProperties;
  };
};
