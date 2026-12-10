import { useId, useMemo, useState } from "react";
import { buildFoundationOhlcPlot, type FoundationOhlcDatum } from "@corvendor/foundation-ui";
import { MetronicStateNotice } from "./StateNotice";

export type MetronicOhlcChartProps = {
  data: readonly FoundationOhlcDatum[];
  title: string;
  description?: string;
  formatTime: (time: number) => string;
  formatValue?: (value: number) => string;
  volumeLabel?: string;
};

/** Accessible, consumer-neutral price/volume primitive; never aggregates or fills source data. */
export function MetronicOhlcChart({ data, title, description, formatTime,
  formatValue = value => value.toLocaleString(undefined, { maximumFractionDigits: 4 }), volumeLabel = "Volume"
}: MetronicOhlcChartProps) {
  const id = useId();
  const [active, setActive] = useState(0);
  const result = useMemo(() => {
    try { return { plot: buildFoundationOhlcPlot(data), error: null }; }
    catch (error) { return { plot: null, error: error instanceof Error ? error.message : "Invalid chart data." }; }
  }, [data]);
  if (result.error || !result.plot) return <MetronicStateNotice kind="error" title="Chart unavailable">{result.error}</MetronicStateNotice>;
  const plot = result.plot;
  if (!plot.points.length) return <MetronicStateNotice kind="empty" title="No candles yet">Choose a captured period.</MetronicStateNotice>;
  const selectedIndex = Math.min(active, plot.points.length - 1);
  const selected = plot.points[selectedIndex];
  const labelIndices = [...new Set([0, Math.floor((plot.points.length - 1) / 2), plot.points.length - 1])];
  return <figure className="min-w-0 space-y-3" data-slot="ohlc-chart">
    <figcaption className="space-y-1">
      <p className="text-sm font-semibold" id={`${id}-title`}>{title}</p>
      {description && <p className="text-xs text-muted-foreground">{description}</p>}
      <p className="text-xs text-muted-foreground" id={`${id}-help`}>Point at a candle, or focus the chart and use Left/Right, Home/End. Time gaps are preserved.</p>
    </figcaption>
    <svg aria-labelledby={`${id}-title`} aria-describedby={`${id}-help`} role="img" tabIndex={0}
      className="w-full rounded-lg border border-border bg-background text-muted-foreground outline-none focus-visible:ring-2 focus-visible:ring-ring"
      viewBox={`0 0 ${plot.width} ${plot.height}`}
      onKeyDown={event => {
        const next = event.key === "Home" ? 0 : event.key === "End" ? plot.points.length - 1
          : event.key === "ArrowRight" ? Math.min(selectedIndex + 1, plot.points.length - 1)
          : event.key === "ArrowLeft" ? Math.max(selectedIndex - 1, 0) : null;
        if (next !== null) { event.preventDefault(); setActive(next); }
      }}
      onPointerMove={event => {
        const rect = event.currentTarget.getBoundingClientRect();
        if (!rect.width) return;
        const x = (event.clientX - rect.left) / rect.width * plot.width;
        let closest = 0;
        for (let i = 1; i < plot.points.length; i++) if (Math.abs(plot.points[i].x - x) < Math.abs(plot.points[closest].x - x)) closest = i;
        setActive(closest);
      }}>
      {plot.ticks.map(tick => <g key={tick.y}>
        <line x1={plot.left} x2={plot.right} y1={tick.y} y2={tick.y} stroke="currentColor" opacity="0.12" />
        <text x={plot.left - 10} y={tick.y + 4} textAnchor="end" fontSize="11" fill="currentColor">{formatValue(tick.value)}</text>
      </g>)}
      <text x={plot.left} y={plot.volumeTop - 7} fontSize="11" fill="currentColor">{volumeLabel}</text>
      {plot.points.map(point => <g key={point.datum.time} data-candle-time={point.datum.time}
        className={point.rising ? "text-primary" : "text-destructive"}>
        <line x1={point.x} x2={point.x} y1={point.highY} y2={point.lowY} stroke="currentColor" strokeWidth="1" />
        <rect x={point.x - point.bodyWidth / 2} y={point.bodyY} width={point.bodyWidth} height={point.bodyHeight} fill="currentColor" />
        <rect x={point.x - point.bodyWidth / 2} y={plot.volumeBottom - point.volumeHeight} width={point.bodyWidth} height={point.volumeHeight} fill="currentColor" opacity="0.35" />
      </g>)}
      <line x1={selected.x} x2={selected.x} y1={plot.top} y2={plot.volumeBottom} stroke="currentColor" strokeDasharray="3 4" opacity="0.6" />
      {labelIndices.map(i => <text key={i} x={plot.points[i].x} y={377} fontSize="11" fill="currentColor"
        textAnchor={i === 0 ? "start" : i === plot.points.length - 1 ? "end" : "middle"}>{formatTime(plot.points[i].datum.time)}</text>)}
    </svg>
    <output className="block min-h-10 text-xs tabular-nums text-foreground" aria-live="polite">
      {formatTime(selected.datum.time)} · O {formatValue(selected.datum.open)} · H {formatValue(selected.datum.high)} · L {formatValue(selected.datum.low)} · C {formatValue(selected.datum.close)} · {volumeLabel} {formatValue(selected.datum.volume)}
    </output>
  </figure>;
}
