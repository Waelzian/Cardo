import type { ChartSeries } from "./chartTypes";
import { niceScale } from "./chartMath";

export const PAD = { top: 14, right: 46, bottom: 24, left: 2 };
export const MIN_TIP_GAP = 74;

export type TimeSeriesChartScale = {
  lo: number;
  hi: number;
  ticks: readonly number[];
};

export function computeChartScale(
  series: readonly ChartSeries[],
  domain: readonly [number, number] | "auto",
  ticks?: readonly number[],
): TimeSeriesChartScale {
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
}

export function chartXAt(
  time: number,
  index: number,
  times: readonly number[],
  domainStart: number,
  span: number,
  plotWidth: number,
): number {
  if (times.length <= 1) {
    return PAD.left + plotWidth / 2;
  }

  if (span > 0) {
    const ratio = Math.min(1, Math.max(0, (time - domainStart) / span));
    return PAD.left + ratio * plotWidth;
  }

  return PAD.left + (index / (times.length - 1)) * plotWidth;
}

export function chartYAt(
  value: number,
  scale: Pick<TimeSeriesChartScale, "lo" | "hi">,
  plotHeight: number,
): number {
  const ratio = (value - scale.lo) / Math.max(scale.hi - scale.lo, Number.EPSILON);
  return PAD.top + plotHeight - ratio * plotHeight;
}

export function pickChartIndex(
  clientX: number,
  rect: DOMRect,
  times: readonly number[],
  plotWidth: number,
  domainStart: number,
  span: number,
): number {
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
}
