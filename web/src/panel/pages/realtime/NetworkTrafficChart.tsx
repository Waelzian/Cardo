import { useMemo } from "react";
import type { EChartsCoreOption } from "echarts/core";
import type { NetworkTrafficSeriesPoint } from "@/shared/api/types";
import { EChartsView } from "@/shared/components/ui/EChartsView";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { colorWithAlpha, useChartPalette } from "@/shared/lib/chartPalette";
import { escapeHtml } from "../servers/telemetryChartFormat";
import { formatBps, formatTimeTick } from "./trafficFormat";

type Props = {
  points: NetworkTrafficSeriesPoint[];
  stepSeconds: number;
};

type TooltipItem = {
  axisValue?: number;
  seriesName?: string;
  color?: string;
  data?: [number, number];
};

export function NetworkTrafficChart({ points, stepSeconds }: Props) {
  const { t } = useI18n();
  const palette = useChartPalette();

  const inboundLabel = t("networkTraffic.chart.inbound");
  const outboundLabel = t("networkTraffic.chart.outbound");

  const maxVal = useMemo(
    () => points.reduce((acc, p) => Math.max(acc, p.bytesInPerSec, p.bytesOutPerSec), 0),
    [points],
  );

  const option = useMemo<EChartsCoreOption>(() => {
    const inData: Array<[number, number]> = [];
    const outData: Array<[number, number]> = [];
    for (const p of points) {
      const ts = Date.parse(p.timestamp);
      if (!Number.isFinite(ts)) continue;
      inData.push([ts, Math.max(0, p.bytesInPerSec)]);
      outData.push([ts, Math.max(0, p.bytesOutPerSec)]);
    }

    return {
      animation: false,
      grid: { left: 68, right: 14, top: 14, bottom: 24 },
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
          if (list.length === 0) return "";
          const stamp = Number(list[0].axisValue ?? list[0].data?.[0] ?? 0);
          const timeStr = new Date(stamp).toLocaleTimeString([], {
            hour12: false,
            hour: "2-digit",
            minute: "2-digit",
            second: "2-digit",
          });
          const rows = list
            .map((item) => {
              const val = Number(item.data?.[1] ?? 0);
              return `<div class="f-echart-tip__row">`
                + `<span class="f-echart-tip__dot" style="background:${escapeHtml(item.color ?? "")}"></span>`
                + `<span>${escapeHtml(item.seriesName ?? "")}</span>`
                + `<strong>${escapeHtml(formatBps(val))}</strong>`
                + `</div>`;
            })
            .join("");
          return `<div class="f-echart-tip"><div class="f-echart-tip__time">${escapeHtml(timeStr)}</div>${rows}</div>`;
        },
      },
      xAxis: {
        type: "time",
        boundaryGap: false,
        axisLine: { lineStyle: { color: palette.border } },
        axisTick: { show: false },
        axisLabel: {
          color: palette.muted,
          fontSize: 11,
          hideOverlap: true,
          formatter: (val: number) => formatTimeTick(new Date(val).toISOString()),
        },
        splitLine: { show: false },
      },
      yAxis: {
        type: "value",
        min: 0,
        splitNumber: 4,
        axisLine: { show: false },
        axisTick: { show: false },
        axisLabel: {
          color: palette.muted,
          fontSize: 11,
          formatter: (val: number) => formatBps(val),
        },
        splitLine: { lineStyle: { color: palette.grid, width: 1 } },
      },
      series: [
        {
          name: inboundLabel,
          type: "line",
          showSymbol: false,
          smooth: 0.25,
          data: inData,
          lineStyle: { width: 2, color: palette.accent },
          itemStyle: { color: palette.accent },
          areaStyle: {
            color: {
              type: "linear",
              x: 0,
              y: 0,
              x2: 0,
              y2: 1,
              colorStops: [
                { offset: 0, color: colorWithAlpha(palette.accent, 0.24) },
                { offset: 1, color: colorWithAlpha(palette.accent, 0) },
              ],
            },
          },
        },
        {
          name: outboundLabel,
          type: "line",
          showSymbol: false,
          smooth: 0.25,
          data: outData,
          lineStyle: { width: 2, color: palette.ok },
          itemStyle: { color: palette.ok },
          areaStyle: {
            color: {
              type: "linear",
              x: 0,
              y: 0,
              x2: 0,
              y2: 1,
              colorStops: [
                { offset: 0, color: colorWithAlpha(palette.ok, 0.16) },
                { offset: 1, color: colorWithAlpha(palette.ok, 0) },
              ],
            },
          },
        },
      ],
    };
  }, [inboundLabel, outboundLabel, palette, points]);

  return (
    <section className="nt-card">
      <div className="nt-card__head">
        <h3 className="nt-card__title">{t("networkTraffic.chart.title")}</h3>
        <div className="nt-chart__legend">
          <span className="nt-legend-item">
            <i className="nt-swatch nt-swatch--in" aria-hidden="true" />
            {inboundLabel}
          </span>
          <span className="nt-legend-item">
            <i className="nt-swatch nt-swatch--out" aria-hidden="true" />
            {outboundLabel}
          </span>
          <span className="nt-meta">
            {t("networkTraffic.chart.step", { seconds: stepSeconds })}
            {maxVal > 0 ? ` · max ${formatBps(maxVal)}` : ""}
          </span>
        </div>
      </div>

      {points.length < 2 ? (
        <p className="nt-empty">{t("networkTraffic.chart.empty")}</p>
      ) : (
        <EChartsView option={option} height={210} label={t("networkTraffic.chart.title")} />
      )}
    </section>
  );
}
