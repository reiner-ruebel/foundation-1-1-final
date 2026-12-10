/** Source-neutral OHLC layout. Consumers own units, sessions, aggregation and provenance. */
export type FoundationOhlcDatum = {
  time: number;
  open: number;
  high: number;
  low: number;
  close: number;
  volume: number;
};

export function buildFoundationOhlcPlot(data: readonly FoundationOhlcDatum[]) {
  if (data.length > 3000) throw new Error("Choose a shorter period or a coarser interval (maximum 3,000 candles).");
  const rows = [...data].sort((a, b) => a.time - b.time);
  if (rows.some((p, i) => ![p.time, p.open, p.high, p.low, p.close, p.volume].every(Number.isFinite) || p.low > Math.min(p.open, p.close)
    || p.high < Math.max(p.open, p.close) || p.volume < 0 || (i > 0 && p.time === rows[i - 1].time))) {
    throw new Error("Chart requires finite, unique timestamps, valid OHLC ranges and non-negative volume.");
  }
  const width = 1000, height = 390, left = 72, right = 976, top = 20, bottom = 266, volumeTop = 294, volumeBottom = 350;
  if (rows.length === 0) return { rows, points: [], width, height, left, right, top, bottom, volumeTop, volumeBottom, ticks: [] };
  const low = Math.min(...rows.map(p => p.low)), high = Math.max(...rows.map(p => p.high));
  const padding = Math.max((high - low) * 0.07, Math.abs(high) * 0.001, 0.01);
  const min = low - padding, max = high + padding;
  const first = rows[0].time, last = rows[rows.length - 1].time;
  const span = last - first || 1;
  if (![min, max, max - min, span].every(Number.isFinite) || max <= min) {
    throw new Error("Chart requires finite geometry; choose a narrower numeric or time range.");
  }
  const y = (price: number) => bottom - (price - min) / (max - min) * (bottom - top);
  const maxVolume = Math.max(1, ...rows.map(p => p.volume));
  const spacing = rows.length < 2 ? 18 : Math.min(...rows.slice(1).map((p, i) => (p.time - rows[i].time) / span * (right - left)));
  const bodyWidth = Math.max(0.5, Math.min(16, spacing * 0.72));
  const points = rows.map(p => ({
    datum: p,
    x: rows.length === 1 ? (left + right) / 2 : left + (p.time - first) / span * (right - left),
    highY: y(p.high), lowY: y(p.low), openY: y(p.open), closeY: y(p.close),
    bodyY: y(Math.max(p.open, p.close)), bodyHeight: Math.max(1, Math.abs(y(p.open) - y(p.close))),
    bodyWidth, rising: p.close >= p.open,
    volumeHeight: p.volume / maxVolume * (volumeBottom - volumeTop)
  }));
  const ticks = Array.from({ length: 5 }, (_, i) => ({ value: min + (max - min) * i / 4, y: y(min + (max - min) * i / 4) }));
  if (points.some(({ datum: _datum, rising: _rising, ...geometry }) => !Object.values(geometry).every(Number.isFinite))
    || ticks.some(tick => !Number.isFinite(tick.value) || !Number.isFinite(tick.y))) {
    throw new Error("Chart requires finite geometry; choose a narrower numeric or time range.");
  }
  return { rows, points, width, height, left, right, top, bottom, volumeTop, volumeBottom, ticks };
}
