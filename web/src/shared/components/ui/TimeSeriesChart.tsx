import { useMemo } from "react";
import { ChartSeriesLayer } from "./ChartSeriesLayer";
import { ChartTooltip } from "./ChartTooltip";
import type { TimeSeriesChartProps } from "./chartTypes";
import {
  chartXAt,
  chartYAt,
  computeChartScale,
  MIN_TIP_GAP,
  PAD,
} from "./timeSeriesChartModel";
import { useElementWidth } from "./useElementWidth";
import { useTimeSeriesCursor } from "./useTimeSeriesCursor";
import "./TimeSeriesChart.css";

export function TimeSeriesChart({
  times,
  series,
  domain = "auto",
  height = 168,
  ariaLabel,
  axisLabels,
  formatTime,
  formatTick,
  ticks,
  timeDomain,
  maxGapMs,
  reference,
}: TimeSeriesChartProps) {
  const [ref, width] = useElementWidth<HTMLDivElement>();
  const scale = useMemo(
    () => computeChartScale(series, domain, ticks),
    [domain, series, ticks],
  );

  const plotWidth = Math.max(0, width - PAD.left - PAD.right);
  const plotHeight = height - PAD.top - PAD.bottom;
  const domainStart = timeDomain?.[0] ?? times[0] ?? 0;
  const domainEnd = timeDomain?.[1] ?? times[times.length - 1] ?? 0;
  const span = domainEnd - domainStart;

  const xAt = (time: number, index: number) =>
    chartXAt(time, index, times, domainStart, span, plotWidth);
  const yAt = (value: number) => chartYAt(value, scale, plotHeight);
  const { cursor, setCursor, handlePointer, handleKey } = useTimeSeriesCursor({
    times,
    plotWidth,
    domainStart,
    span,
  });

  const cursorX = cursor != null && times[cursor] != null
    ? xAt(times[cursor], cursor)
    : 0;
  const tipX = Math.min(Math.max(cursorX, MIN_TIP_GAP), Math.max(width - MIN_TIP_GAP, MIN_TIP_GAP));
  const referenceY = reference ? yAt(reference.value) : 0;
  const showReference = Boolean(
    reference && reference.value >= scale.lo && reference.value <= scale.hi,
  );

  return (
    <div
      ref={ref}
      className="f-chart"
      style={{ blockSize: height }}
      role="group"
      aria-label={ariaLabel}
      tabIndex={0}
      onPointerMove={handlePointer}
      onPointerLeave={() => setCursor(null)}
      onFocus={() => setCursor((current) => current ?? (times.length - 1))}
      onBlur={() => setCursor(null)}
      onKeyDown={handleKey}
    >
      {width > 0 && times.length > 0 ? (
        <svg width={width} height={height} aria-hidden="true">
          {scale.ticks.map((tick) => {
            const y = yAt(tick);
            return (
              <g key={tick}>
                <line
                  className="f-chart__grid"
                  x1={PAD.left}
                  x2={PAD.left + plotWidth}
                  y1={y}
                  y2={y}
                />
                <text
                  className="f-chart__tick"
                  x={PAD.left + plotWidth + 8}
                  y={y}
                  dominantBaseline="middle"
                >
                  {formatTick(tick)}
                </text>
              </g>
            );
          })}

          {showReference ? (
            <g>
              <line
                className="f-chart__ref"
                x1={PAD.left}
                x2={PAD.left + plotWidth}
                y1={referenceY}
                y2={referenceY}
              />
              <text className="f-chart__ref-label" x={PAD.left + 4} y={referenceY - 4}>
                {reference?.label}
              </text>
            </g>
          ) : null}

          <ChartSeriesLayer
            series={series}
            times={times}
            xAt={xAt}
            yAt={yAt}
            baseline={PAD.top + plotHeight}
            maxGapMs={maxGapMs}
          />

          {cursor != null ? (
            <g>
              <line
                className="f-chart__cursor"
                x1={cursorX}
                x2={cursorX}
                y1={PAD.top}
                y2={PAD.top + plotHeight}
              />
              {series.map((entry) => {
                const value = entry.values[cursor];
                if (!Number.isFinite(value)) {
                  return null;
                }

                return (
                  <circle
                    key={entry.id}
                    className={`f-chart__dot f-chart__dot--${entry.tone ?? "accent"}`}
                    cx={cursorX}
                    cy={yAt(value)}
                    r={3.5}
                  />
                );
              })}
            </g>
          ) : null}

          <text className="f-chart__tick" x={PAD.left} y={height - 6}>
            {axisLabels[0]}
          </text>
          <text
            className="f-chart__tick"
            x={PAD.left + plotWidth / 2}
            y={height - 6}
            textAnchor="middle"
          >
            {axisLabels[1]}
          </text>
          <text
            className="f-chart__tick"
            x={PAD.left + plotWidth}
            y={height - 6}
            textAnchor="end"
          >
            {axisLabels[2]}
          </text>
        </svg>
      ) : null}

      {cursor != null && times[cursor] != null ? (
        <ChartTooltip
          left={tipX}
          time={times[cursor]}
          index={cursor}
          series={series}
          formatTime={formatTime}
        />
      ) : null}
    </div>
  );
}
