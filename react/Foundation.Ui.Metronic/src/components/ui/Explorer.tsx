import { useId, type ComponentPropsWithoutRef, type CSSProperties, type ReactNode } from "react";
import { cn } from "../../lib/cn";
import { MetronicStateNotice, type MetronicStateNoticeKind } from "./StateNotice";

export type MetronicExplorerLeftPaneState = "ready" | "loading" | "empty" | "error" | "forbidden";
export type MetronicExplorerRightPaneState = MetronicExplorerLeftPaneState | "empty-selection";
export type MetronicExplorerResponsiveMode = "stacked";
export type MetronicExplorerLayout = "bounded-left" | "equal";

export type MetronicExplorerPaneNotice = {
  description: ReactNode;
  kind: MetronicStateNoticeKind;
  title: string;
};

export type MetronicExplorerPaneBaseProps<TState extends string> = {
  ariaLabel?: string;
  ariaLabelledBy?: string;
  children?: ReactNode;
  className?: string;
  contentClassName?: string;
  description?: ReactNode;
  headerClassName?: string;
  state?: TState;
  stateDescription?: ReactNode;
  stateTitle?: string;
  tabs?: ReactNode;
  title?: ReactNode;
  toolbar?: ReactNode;
};

export type MetronicExplorerLeftPaneProps = MetronicExplorerPaneBaseProps<MetronicExplorerLeftPaneState>;
export type MetronicExplorerRightPaneProps = MetronicExplorerPaneBaseProps<MetronicExplorerRightPaneState>;

export type MetronicExplorerLeftPaneWidthOptions = {
  defaultLeftWidth?: number | string;
  maxLeftWidth?: number;
  minLeftWidth?: number;
};

export type MetronicExplorerProps = Omit<ComponentPropsWithoutRef<"section">, "children"> &
  MetronicExplorerLeftPaneWidthOptions & {
    /** Fill the containing available-height layout; pane contents become the scroll surfaces. */
    height?: "fill";
    /** Fill the stacked grid with its detail pane when the navigation pane is hidden at narrow widths. */
    fillStackedDetail?: boolean;
    /** Hides navigation while allowing the detail pane to use the full workspace width. */
    hideLeftPane?: boolean;
    leftPane: MetronicExplorerLeftPaneProps;
    layout?: MetronicExplorerLayout;
    maxHeight?: number | string;
    responsiveMode?: MetronicExplorerResponsiveMode;
    rightPane: MetronicExplorerRightPaneProps;
  };

const defaultPaneNoticeByState: Record<MetronicExplorerRightPaneState, MetronicExplorerPaneNotice> = {
  "empty-selection": {
    description: "Select an item to view details.",
    kind: "empty",
    title: "No item selected"
  },
  empty: {
    description: "There is no content to show.",
    kind: "empty",
    title: "No content"
  },
  error: {
    description: "The pane could not be loaded.",
    kind: "error",
    title: "Pane unavailable"
  },
  forbidden: {
    description: "This pane is not available to the current viewer.",
    kind: "error",
    title: "Access required"
  },
  loading: {
    description: "Pane content is loading.",
    kind: "loading",
    title: "Loading"
  },
  ready: {
    description: null,
    kind: "empty",
    title: ""
  }
};

export function MetronicExplorer({
  className,
  defaultLeftWidth,
  fillStackedDetail = false,
  height,
  hideLeftPane = false,
  leftPane,
  layout = "bounded-left",
  maxHeight,
  maxLeftWidth,
  minLeftWidth,
  responsiveMode = "stacked",
  rightPane,
  style,
  ...props
}: MetronicExplorerProps) {
  const leftPaneWidth = getMetronicExplorerLeftPaneWidth({ defaultLeftWidth, maxLeftWidth, minLeftWidth });
  const explorerStyle = {
    "--metronic-explorer-left-width": leftPaneWidth,
    "--metronic-explorer-max-height": typeof maxHeight === "number" ? `${maxHeight}px` : maxHeight,
    ...style
  } as CSSProperties;

  return (
    <section
      className={cn(
        "grid min-w-0 gap-4 lg:auto-rows-auto lg:content-stretch",
        fillStackedDetail && height === "fill"
          ? "auto-rows-auto content-stretch grid-rows-[minmax(0,1fr)]"
          : "auto-rows-max content-start",
        layout === "equal"
          ? "lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]"
          : "lg:grid-cols-[var(--metronic-explorer-left-width)_minmax(0,1fr)]",
        hideLeftPane && "lg:grid-cols-1",
        (maxHeight || height === "fill") && "lg:min-h-0",
        maxHeight && "lg:max-h-[var(--metronic-explorer-max-height)]",
        height === "fill" && "h-full lg:grid-rows-[minmax(0,1fr)]",
        className
      )}
      data-responsive-mode={responsiveMode}
      data-layout={layout}
      data-height={height}
      data-left-pane-hidden={hideLeftPane || undefined}
      data-slot="explorer"
      style={explorerStyle}
      {...props}
    >
      {!hideLeftPane ? (
        <MetronicExplorerPane
          ariaLabel="Explorer navigation"
          className={cn("lg:min-h-0", height === "fill" && "h-full")}
          pane={leftPane}
          paneKind="left"
        />
      ) : null}
      <MetronicExplorerPane
        ariaLabel="Explorer detail"
        className={cn("lg:min-h-0", height === "fill" && "h-full")}
        pane={rightPane}
        paneKind="right"
      />
    </section>
  );
}

export function getMetronicExplorerLeftPaneWidth({
  defaultLeftWidth = 320,
  maxLeftWidth = 420,
  minLeftWidth = 260
}: MetronicExplorerLeftPaneWidthOptions = {}) {
  const min = Math.max(180, Math.floor(minLeftWidth));
  const max = Math.max(min, Math.floor(maxLeftWidth));

  if (typeof defaultLeftWidth === "number") {
    return `${clamp(defaultLeftWidth, min, max)}px`;
  }

  return `clamp(${min}px, ${defaultLeftWidth}, ${max}px)`;
}

export function getMetronicExplorerPaneNotice(
  state: MetronicExplorerRightPaneState,
  options: { stateDescription?: ReactNode; stateTitle?: string } = {}
): MetronicExplorerPaneNotice | null {
  if (state === "ready") {
    return null;
  }

  const defaults = defaultPaneNoticeByState[state];
  return {
    description: options.stateDescription ?? defaults.description,
    kind: defaults.kind,
    title: options.stateTitle ?? defaults.title
  };
}

function MetronicExplorerPane<TState extends MetronicExplorerRightPaneState>({
  ariaLabel,
  className,
  pane,
  paneKind
}: {
  ariaLabel: string;
  className?: string;
  pane: MetronicExplorerPaneBaseProps<TState>;
  paneKind: "left" | "right";
}) {
  const generatedTitleId = useId();
  const state = pane.state ?? "ready";
  const notice = getMetronicExplorerPaneNotice(state, {
    stateDescription: pane.stateDescription,
    stateTitle: pane.stateTitle
  });
  const labelledBy = pane.ariaLabelledBy ?? (pane.title ? generatedTitleId : undefined);

  return (
    <section
      aria-busy={state === "loading" || undefined}
      aria-label={labelledBy ? undefined : pane.ariaLabel ?? ariaLabel}
      aria-labelledby={labelledBy}
      className={cn(
        "flex min-w-0 flex-col overflow-hidden rounded-lg border border-border bg-background shadow-xs",
        className,
        pane.className
      )}
      data-pane={paneKind}
      data-slot="explorer-pane"
      data-state={state}
    >
      {pane.title || pane.description || pane.toolbar ? (
        <header
          className={cn(
            "flex min-h-14 shrink-0 flex-wrap items-center justify-between gap-3 border-b border-border px-4 py-3",
            pane.headerClassName
          )}
          data-slot="explorer-pane-header"
        >
          {pane.title || pane.description ? (
            <div className="min-w-0 flex-1 space-y-1">
              {pane.title ? (
                <h3 className="text-sm font-semibold leading-5 text-foreground" id={pane.ariaLabelledBy ? undefined : generatedTitleId}>
                  {pane.title}
                </h3>
              ) : null}
              {pane.description ? <div className="text-xs leading-5 text-muted-foreground">{pane.description}</div> : null}
            </div>
          ) : null}
          {pane.toolbar ? (
            <div className="flex shrink-0 flex-wrap items-center justify-end gap-2" data-slot="explorer-pane-toolbar">
              {pane.toolbar}
            </div>
          ) : null}
        </header>
      ) : null}

      {pane.tabs ? (
        <div className="shrink-0 border-b border-border px-4 py-2.5" data-slot="explorer-pane-tabs">
          {pane.tabs}
        </div>
      ) : null}

      <div className={cn("kt-scrollable shrink-0 overflow-auto p-4 lg:min-h-0 lg:flex-1 lg:shrink", pane.contentClassName)} data-slot="explorer-pane-content">
        {notice ? (
          <MetronicStateNotice kind={notice.kind} title={notice.title}>
            {notice.description}
          </MetronicStateNotice>
        ) : (
          pane.children
        )}
      </div>
    </section>
  );
}

function clamp(value: number, min: number, max: number) {
  return Math.min(Math.max(Math.floor(value), min), max);
}
