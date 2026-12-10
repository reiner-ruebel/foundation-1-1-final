import type { CSSProperties } from "react";
import { foundationThemeDefaults, type ResolvedFoundationTheme } from "./foundationThemeDefaults";
import type { FoundationTheme, FoundationThemeTokens } from "./foundationThemeTypes";

const cssVariableByToken = {
  colorBackground: "--foundation-color-background",
  colorSurface: "--foundation-color-surface",
  colorSurfaceMuted: "--foundation-color-surface-muted",
  colorSurfaceStrong: "--foundation-color-surface-strong",
  colorBorder: "--foundation-color-border",
  colorBorderStrong: "--foundation-color-border-strong",
  colorText: "--foundation-color-text",
  colorTextMuted: "--foundation-color-text-muted",
  colorTextSubtle: "--foundation-color-text-subtle",
  colorPrimary: "--foundation-color-primary",
  colorPrimaryHover: "--foundation-color-primary-hover",
  colorPrimarySoft: "--foundation-color-primary-soft",
  colorOnPrimary: "--foundation-color-on-primary",
  colorControlBorder: "--foundation-color-control-border",
  colorFocusBorder: "--foundation-color-focus-border",
  colorFocusRing: "--foundation-color-focus-ring",
  colorScrollbarThumb: "--foundation-color-scrollbar-thumb",
  colorScrollbarThumbHover: "--foundation-color-scrollbar-thumb-hover",
  colorScrollbarTrack: "--foundation-color-scrollbar-track",
  colorSidebarBackground: "--foundation-color-sidebar-background",
  colorSidebarActiveBackground: "--foundation-color-sidebar-active-background",
  colorTopbarBackground: "--foundation-color-topbar-background",
  colorOverlay: "--foundation-color-overlay",
  colorCodeBackground: "--foundation-color-code-background",
  colorCodeText: "--foundation-color-code-text",
  colorSuccess: "--foundation-color-success",
  colorSuccessSoft: "--foundation-color-success-soft",
  colorSuccessText: "--foundation-color-success-text",
  colorSuccessBorder: "--foundation-color-success-border",
  colorWarning: "--foundation-color-warning",
  colorWarningSoft: "--foundation-color-warning-soft",
  colorWarningText: "--foundation-color-warning-text",
  colorWarningBorder: "--foundation-color-warning-border",
  colorError: "--foundation-color-error",
  colorErrorSoft: "--foundation-color-error-soft",
  colorErrorText: "--foundation-color-error-text",
  colorErrorBorder: "--foundation-color-error-border",
  colorInfo: "--foundation-color-info",
  colorInfoSoft: "--foundation-color-info-soft",
  colorInfoText: "--foundation-color-info-text",
  colorInfoBorder: "--foundation-color-info-border",
  colorNeutral: "--foundation-color-neutral",
  colorNeutralSoft: "--foundation-color-neutral-soft",
  colorNeutralText: "--foundation-color-neutral-text",
  colorNeutralBorder: "--foundation-color-neutral-border",
  radiusControl: "--foundation-radius-control",
  radiusCard: "--foundation-radius-card",
  radiusPanel: "--foundation-radius-panel",
  shadowCard: "--foundation-shadow-card",
  pagePadding: "--foundation-page-padding",
  cardPadding: "--foundation-card-padding",
  toolbarGap: "--foundation-toolbar-gap",
  tableCellPaddingX: "--foundation-table-cell-padding-x",
  tableCellPaddingY: "--foundation-table-cell-padding-y",
  scrollbarSize: "--foundation-scrollbar-size"
} satisfies Record<keyof FoundationThemeTokens, `--foundation-${string}`>;

type FoundationThemeStyle = CSSProperties & Record<`--foundation-${string}`, string>;

export function mergeFoundationTheme(theme?: FoundationTheme): ResolvedFoundationTheme {
  return {
    tokens: {
      ...foundationThemeDefaults.tokens,
      ...theme?.tokens
    }
  };
}

export function createFoundationThemeStyle(theme?: FoundationTheme): FoundationThemeStyle {
  const mergedTheme = mergeFoundationTheme(theme);
  const style = {} as FoundationThemeStyle;

  for (const [tokenKey, variableName] of Object.entries(cssVariableByToken) as Array<
    [keyof FoundationThemeTokens, `--foundation-${string}`]
  >) {
    style[variableName] = mergedTheme.tokens[tokenKey];
  }

  return style;
}
