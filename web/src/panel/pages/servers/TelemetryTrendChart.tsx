import { useMemo } from "react";
import type { EChartsCoreOption } from "echarts/core";
import { EChartsView } from "@/shared/components/ui/EChartsView";
import type { ChartSeries } from "@/shared/components/ui/chartTypes";
import { colorWithAlpha, useChartPalette } from "@/shared/lib/chartPalette";
import { escapeHtml } from "./telemetryChartFormat";

type Props = {
  times: readonly number[];
  series: readonly ChartSeries[];
  timeDomain: readonly [number, number];
  domain?: readonly [number, number];
  formatTick: (value: number) => string;
  formatTime: (value: number) => string;
  /** 相邻采样超过该间隔时断开折线，避免把停机时段画成连续曲线。 */
  gapMs: number;
  ariaLabel: string;
  height?: number;
  reference?: { value: number; label: string };
  resetKey?: string;
};

type TooltipItem = {
  axisValue?: number;
  seriesName?: string;
  color?: string;
  data?: [number, number | null];
};

function buildPoints(times: readonly number[], values: readonly number[], gapMs: number) {
  const points: Array<[number, number | null]> = [];

  values.forEach((value, index) => {
    if (index > 0 && times[index] - times[index - 1] > gapMs) {
      points.push([times[index] - 1, null]);
    }
    points.push([times[index], value]);
  });

  return points;
}

export function TelemetryTrendChart({
  times,
  series,
  timeDomain,
  domain,
  formatTick,
  formatTime,
  gapMs,
  ariaLabel,
  height = 176,
  reference,
  resetKey,
}: Props) {
  const palette = useChartPalette();

  const option = useMemo<EChartsCoreOption>(() => {
    const toneColor = (tone: ChartSeries["tone"]) =>
      tone === "muted" ? palette.muted : tone === "ink" ? palette.ink : palette.accent;

    return {
      animation: false,
      grid: { left: 10, right: 12, top: 12, bottom: 22, containLabel: true },
      tooltip: {
        trigger: "axis",
        backgroundColor: palette.surface,
        borderColor: palette.border,
        borderWidth: 1,
        padding: [8, 10],
        textStyle: { color: palette.ink, fontSize: 12 },
        axisPointer: {
          type: "line",
          lineStyle: { color: palette.border, width: 1 },
        },
        formatter: (params: unknown) => {
          const list = (Array.isArray(params) ? params : [params]) as TooltipItem[];
          if (list.length === 0) {
            return "";
          }

          const stamp = Number(list[0].axisValue ?? list[0].data?.[0] ?? 0);
          const rows = list.map((item) => {
            const entry = series.find((candidate) => candidate.label === item.seriesName);
            const raw = item.data?.[1];
            if (!entry || raw == null || !Number.isFinite(Number(raw))) {
              return "";
            }

            return `<div class="f-echart-tip__row">`
              + `<span class="f-echart-tip__dot" style="background:${escapeHtml(item.color ?? "")}"></span>`
              + `<span>${escapeHtml(entry.label)}</span>`
              + `<strong>${escapeHtml(entry.format(Number(raw)))}</strong>`
              + `</div>`;
          }).join("");

          return `<div class="f-echart-tip">`
            + `<div class="f-echart-tip__time">${escapeHtml(formatTime(stamp))}</div>`
            + `${rows}</div>`;
        },
      },
      xAxis: {
        type: "time",
        min: timeDomain[0],
        max: timeDomain[1],
        boundaryGap: false,
        axisLine: { lineStyle: { color: palette.border } },
        axisTick: { show: false },
        axisLabel: {
          color: palette.muted,
          fontSize: 11,
          hideOverlap: true,
          formatter: (value: number) => formatTime(value),
        },
        splitLine: { show: false },
      },
      yAxis: {
        type: "value",
        min: domain?.[0],
        max: domain?.[1],
        splitNumber: 4,
        axisLine: { show: false },
        axisTick: { show: false },
        axisLabel: { color: palette.muted, fontSize: 11, formatter: (value: number) => formatTick(value) },
        splitLine: { lineStyle: { color: palette.grid, width: 1 } },
      },
      series: series.map((entry, index) => {
        const color = toneColor(entry.tone);

        return {
          name: entry.label,
          type: "line",
          showSymbol: false,
          symbol: "circle",
          symbolSize: 6,
          smooth: 0.2,
          connectNulls: false,
          data: buildPoints(times, entry.values, gapMs),
          lineStyle: {
            width: entry.dashed ? 1.5 : 2,
            color,
            type: entry.dashed ? "dashed" : "solid",
          },
          itemStyle: { color },
          areaStyle: entry.fill
            ? {
              color: {
                type: "linear",
                x: 0,
                y: 0,
                x2: 0,
                y2: 1,
                colorStops: [
                  { offset: 0, color: colorWithAlpha(color, 0.22) },
                  { offset: 1, color: colorWithAlpha(color, 0) },
                ],
              },
            }
            : undefined,
          markLine: reference && index === 0
            ? {
              silent: true,
              symbol: "none",
              lineStyle: { color: palette.border, type: "dashed", width: 1 },
              label: {
                formatter: reference.label,
                color: palette.muted,
                fontSize: 10,
                position: "insideEndTop",
              },
              data: [{ yAxis: reference.value }],
            }
            : undefined,
        };
      }),
    };
  }, [domain, formatTick, formatTime, gapMs, palette, reference, series, timeDomain, times]);

  return (
    <EChartsView
      option={option}
      height={height}
      label={ariaLabel}
      className="telemetry-trend"
      resetKey={resetKey}
    />
  );
}
