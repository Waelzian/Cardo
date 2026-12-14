import type { ChartSeries } from "./chartTypes";

export function ChartTooltip({ left, time, index, series, formatTime }: {
  left: number;
  time: number;
  index: number;
  series: readonly ChartSeries[];
  formatTime: (time: number) => string;
}) {
  return (
    <div className="f-chart__tip" style={{ left }} aria-hidden="true">
      <span className="f-chart__tip-time">{formatTime(time)}</span>
      {series.map((entry) => {
        const value = entry.values[index];
        return (
          <span className="f-chart__tip-row" key={entry.id}>
            <span
              className={`f-chart__swatch f-chart__swatch--${entry.tone ?? "accent"}${entry.dashed ? " f-chart__swatch--dash" : ""}`}
            />
            <span>{entry.label}</span>
            <b>{Number.isFinite(value) ? entry.format(value) : "—"}</b>
          </span>
        );
      })}
    </div>
  );
}
