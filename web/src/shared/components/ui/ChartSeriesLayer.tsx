import { Fragment } from "react";
import { linePath, type ChartPoint } from "./chartMath";
import type { ChartSeries } from "./chartTypes";

export function ChartSeriesLayer({ series, times, xAt, yAt, baseline, maxGapMs }: {
  series: readonly ChartSeries[];
  times: readonly number[];
  xAt: (time: number, index: number) => number;
  yAt: (value: number) => number;
  baseline: number;
  maxGapMs?: number;
}) {
  return (
    <>
      {series.map((entry) => {
        const tone = entry.tone ?? "accent";
        const segments: ChartPoint[][] = [];
        let current: ChartPoint[] = [];
        let previous: number | null = null;

        entry.values.forEach((value, index) => {
          if (!Number.isFinite(value)) {
            if (current.length > 0) {
              segments.push(current);
              current = [];
            }

            previous = null;
            return;
          }

          if (previous != null && maxGapMs && times[index] - previous > maxGapMs) {
            if (current.length > 0) {
              segments.push(current);
              current = [];
            }
          }

          current.push({ x: xAt(times[index], index), y: yAt(value) });
          previous = times[index];
        });

        if (current.length > 0) {
          segments.push(current);
        }

        const base = baseline.toFixed(2);

        return (
          <g key={entry.id} className={`f-chart__series f-chart__series--${tone}`}>
            {segments.map((segment, segmentIndex) => {
              const first = segment[0];
              const last = segment[segment.length - 1];

              return (
                <Fragment key={segmentIndex}>
                  {entry.fill && segment.length > 1 ? (
                    <path
                      className="f-chart__area"
                      d={`${linePath(segment)}L${last.x.toFixed(2)},${base}L${first.x.toFixed(2)},${base}Z`}
                    />
                  ) : null}
                  {segment.length > 1 ? (
                    <path
                      className={`f-chart__line${entry.dashed ? " f-chart__line--dashed" : ""}`}
                      d={linePath(segment)}
                    />
                  ) : (
                    <circle
                      className={`f-chart__dot f-chart__dot--${tone}`}
                      cx={first.x}
                      cy={first.y}
                      r={2.5}
                    />
                  )}
                </Fragment>
              );
            })}
          </g>
        );
      })}
    </>
  );
}
