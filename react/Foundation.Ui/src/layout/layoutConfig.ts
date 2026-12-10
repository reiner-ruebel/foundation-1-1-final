import type { FoundationLayoutConfig, FoundationLayoutDensity } from "../types/appManifest";

export type NormalizedFoundationLayout = {
  shellVariant: "sidebar" | "top-nav" | "hybrid";
  navigationStyle: "sidebar" | "top";
  density: FoundationLayoutDensity;
  sidebar: {
    enabled: boolean;
    collapsible: boolean;
    defaultCollapsed: boolean;
  };
  header: {
    enabled: boolean;
    fixed: boolean;
    height: "compact" | "comfortable";
  };
  footer: {
    enabled: boolean;
    fixed: boolean;
  };
  content: {
    scrollMode: "page" | "content";
    width: "full" | "contained" | "workbench";
    density: FoundationLayoutDensity;
  };
  overlays: {
    modalRoot: boolean;
    drawerRoot: boolean;
    toastRoot: boolean;
  };
};

export function normalizeFoundationLayout(layout: FoundationLayoutConfig): NormalizedFoundationLayout {
  const navigationStyle = layout.navigationStyle ?? (layout.shellVariant === "top-nav" ? "top" : "sidebar");
  const shellVariant = layout.shellVariant ?? (navigationStyle === "top" ? "top-nav" : "sidebar");
  const density = layout.density ?? "comfortable";
  const sidebarEnabled = layout.sidebar?.enabled ?? shellVariant !== "top-nav";
  const collapsible = layout.sidebar?.collapsible ?? layout.collapsibleSidebar ?? false;

  return {
    shellVariant,
    navigationStyle,
    density,
    sidebar: {
      enabled: sidebarEnabled,
      collapsible,
      defaultCollapsed: layout.sidebar?.defaultCollapsed ?? false
    },
    header: {
      enabled: layout.header?.enabled ?? true,
      fixed: layout.header?.fixed ?? false,
      height: layout.header?.height ?? "comfortable"
    },
    footer: {
      enabled: layout.footer?.enabled ?? false,
      fixed: layout.footer?.fixed ?? false
    },
    content: {
      scrollMode: layout.content?.scrollMode ?? "page",
      width: layout.content?.width ?? "full",
      density: layout.content?.density ?? density
    },
    overlays: {
      modalRoot: layout.overlays?.modalRoot ?? true,
      drawerRoot: layout.overlays?.drawerRoot ?? true,
      toastRoot: layout.overlays?.toastRoot ?? true
    }
  };
}
