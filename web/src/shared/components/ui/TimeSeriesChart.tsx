import { useEffect, useMemo, useRef, useState } from "react";
import type {
  KeyboardEvent as ReactKeyboardEvent,
  PointerEvent as ReactPointerEvent,
} from "react";
import { ChartSeriesLayer } from "./ChartSeriesLayer";
import { ChartTooltip } from "./ChartTooltip";
import { niceScale } from "./chartMath";
import type { TimeSeriesChartProps } from "./chartTypes";
import "./TimeSeriesChart.css";

const PAD = { top: 14, right: 46, bottom: 24, left: 2 };
const MIN_TIP_GAP = 74;

function useElementWidth<T extends HTMLElement>() {
  const ref = useRef<T>(null);
  const [width, setWidth] = useState(0);

  useEffect(() => {
    const node = ref.current;
    if (!node) {
      return;
    }

    const update = () => setWidth(node.getBoundingClientRect().width);
    update();
    const observer = new ResizeObserver(update);
    observer.observe(node);
    return () => observer.disconnect();
  }, []);

  return [ref, width] as const;
}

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
  const [cursor, setCursor] = useState<number | null>(null);

  const scale = useMemo(() => {
    if (domain !== "auto") {
      const [lo, hi] = domain;
      return ticks ? { lo, hi, ticks } : niceScale(lo, hi);
    }

    const finite = series
      .flatMap((entry) => entry.values)
      .filter((value) => Number.isFinite(value));

    if (finite.length === 0) {
      return niceScale(0, 1);
    }

    return niceScale(Math.min(...finite), Math.max(...finite));
  }, [domain, series, ticks]);

  const plotWidth = Math.max(0, width - PAD.left - PAD.right);
  const plotHeight = height - PAD.top - PAD.bottom;
  const domainStart = timeDomain?.[0] ?? times[0] ?? 0;
  const domainEnd = timeDomain?.[1] ?? times[times.length - 1] ?? 0;
  const span = domainEnd - domainStart;

  const xAt = (time: number, index: number) => {
    if (times.length <= 1) {
      return PAD.left + plotWidth / 2;
    }

    if (span > 0) {
      const ratio = Math.min(1, Math.max(0, (time - domainStart) / span));
      return PAD.left + ratio * plotWidth;
    }

    return PAD.left + (index / (times.length - 1)) * plotWidth;
  };

  const yAt = (value: number) => {
    const ratio = (value - scale.lo) / Math.max(scale.hi - scale.lo, Number.EPSILON);
    return PAD.top + plotHeight - ratio * plotHeight;
  };

  const pickIndex = (clientX: number, rect: DOMRect) => {
    const local = Math.min(Math.max(clientX - rect.left - PAD.left, 0), plotWidth);

    if (span > 0) {
      const target = domainStart + (local / Math.max(plotWidth, 1)) * span;
      let best = 0;
      let bestDistance = Number.POSITIVE_INFINITY;
      times.forEach((time, index) => {
        const distance = Math.abs(time - target);
        if (distance < bestDistance) {
          best = index;
          bestDistance = distance;
        }
      });
      return best;
    }

    return Math.round((local / Math.max(plotWidth, 1)) * (times.length - 1));
  };

  const handlePointer = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (plotWidth <= 0 || times.length === 0) {
      return;
    }

    setCursor(pickIndex(event.clientX, event.currentTarget.getBoundingClientRect()));
  };

  const handleKey = (event: ReactKeyboardEvent<HTMLDivElement>) => {
    if (times.length === 0) {
      return;
    }

    const last = times.length - 1;

    if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
      event.preventDefault();
      setCursor((current) => {
        const base = current ?? last;
        return Math.max(0, Math.min(last, base + (event.key === "ArrowLeft" ? -1 : 1)));
      });
      return;
    }

    if (event.key === "Home") {
      event.preventDefault();
      setCursor(0);
      return;
    }

    if (event.key === "End") {
      event.preventDefault();
      setCursor(last);
      return;
    }

    if (event.key === "Escape") {
      setCursor(null);
    }
  };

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
