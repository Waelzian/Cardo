import { useMemo } from "react";
import type { EChartsCoreOption } from "echarts/core";
import type { GatewayDetailedPoint } from "@/shared/api/types";
import { EChartsView } from "@/shared/components/ui/EChartsView";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { colorWithAlpha, useChartPalette } from "@/shared/lib/chartPalette";
import { formatBps } from "../../realtime/trafficFormat";

type Props = {
  points: GatewayDetailedPoint[];
  resetKey: string;
};

function fmtTime(ms: number): string {
  return new Date(ms).toLocaleTimeString([], { hour12: false, hour: "2-digit", minute: "2-digit", second: "2-digit" });
}

export function GatewayDetailCharts({ points, resetKey }: Props) {
  const { t } = useI18n();
  const palette = useChartPalette();

  const statusOption = useMemo<EChartsCoreOption>(() => {
    const s2: Array<[number, number]> = [];
    const s3: Array<[number, number]> = [];
    const s4: Array<[number, number]> = [];
    const s5: Array<[number, number]> = [];
    for (const p of points) {
      const ts = Date.parse(p.timestamp);
      if (!Number.isFinite(ts)) continue;
      s2.push([ts, p.status2xx]);
      s3.push([ts, p.status3xx]);
      s4.push([ts, p.status4xx]);
      s5.push([ts, p.status5xx]);
    }
    return {
      animation: false,
      grid: { left: 48, right: 12, top: 18, bottom: 24 },
      tooltip: {
        trigger: "axis",
        backgroundColor: palette.surface,
        borderColor: palette.border,
        textStyle: { color: palette.ink, fontSize: 12 },
      },
      legend: { top: 0, right: 8, textStyle: { color: palette.muted, fontSize: 11 }, itemWidth: 10, itemHeight: 4 },
      xAxis: {
        type: "time",
        boundaryGap: false,
        axisLine: { lineStyle: { color: palette.border } },
        axisLabel: { color: palette.muted, fontSize: 11, hideOverlap: true, formatter: (v: number) => fmtTime(v) },
      },
      yAxis: {
        type: "value",
        min: 0,
        axisLabel: { color: palette.muted, fontSize: 11 },
        splitLine: { lineStyle: { color: palette.grid } },
      },
      series: [
        { name: "2xx", type: "line", stack: "code", showSymbol: false, data: s2, lineStyle: { width: 1.5, color: palette.ok }, itemStyle: { color: palette.ok }, areaStyle: { color: colorWithAlpha(palette.ok, 0.22) } },
        { name: "3xx", type: "line", stack: "code", showSymbol: false, data: s3, lineStyle: { width: 1.5, color: palette.info }, itemStyle: { color: palette.info }, areaStyle: { color: colorWithAlpha(palette.info, 0.16) } },
        { name: "4xx", type: "line", stack: "code", showSymbol: false, data: s4, lineStyle: { width: 1.5, color: palette.warning }, itemStyle: { color: palette.warning }, areaStyle: { color: colorWithAlpha(palette.warning, 0.18) } },
        { name: "5xx", type: "line", stack: "code", showSymbol: false, data: s5, lineStyle: { width: 1.5, color: palette.danger }, itemStyle: { color: palette.danger }, areaStyle: { color: colorWithAlpha(palette.danger, 0.22) } },
      ],
    };
  }, [palette, points]);

  const latencyOption = useMemo<EChartsCoreOption>(() => {
    const p50: Array<[number, number]> = [];
    const p95: Array<[number, number]> = [];
    const p99: Array<[number, number]> = [];
    for (const p of points) {
      const ts = Date.parse(p.timestamp);
      if (!Number.isFinite(ts)) continue;
      p50.push([ts, p.p50Ms]);
      p95.push([ts, p.p95Ms]);
      p99.push([ts, p.p99Ms]);
    }
    return {
      animation: false,
      grid: { left: 52, right: 12, top: 18, bottom: 24 },
      tooltip: {
        trigger: "axis",
        backgroundColor: palette.surface,
        borderColor: palette.border,
        textStyle: { color: palette.ink, fontSize: 12 },
      },
      legend: { top: 0, right: 8, textStyle: { color: palette.muted, fontSize: 11 }, itemWidth: 10, itemHeight: 4 },
      xAxis: {
        type: "time",
        boundaryGap: false,
        axisLine: { lineStyle: { color: palette.border } },
        axisLabel: { color: palette.muted, fontSize: 11, hideOverlap: true, formatter: (v: number) => fmtTime(v) },
      },
      yAxis: {
        type: "value",
        min: 0,
        axisLabel: { color: palette.muted, fontSize: 11, formatter: (v: number) => `${v}ms` },
        splitLine: { lineStyle: { color: palette.grid } },
      },
      series: [
        { name: "P50", type: "line", showSymbol: false, data: p50, lineStyle: { width: 1.5, color: palette.ok }, itemStyle: { color: palette.ok } },
        { name: "P95", type: "line", showSymbol: false, data: p95, lineStyle: { width: 2, color: palette.accent }, itemStyle: { color: palette.accent } },
        { name: "P99", type: "line", showSymbol: false, data: p99, lineStyle: { width: 1.5, color: palette.warning }, itemStyle: { color: palette.warning } },
      ],
    };
  }, [palette, points]);

  const bwOption = useMemo<EChartsCoreOption>(() => {
    const ingress: Array<[number, number]> = [];
    const egress: Array<[number, number]> = [];
    for (const p of points) {
      const ts = Date.parse(p.timestamp);
      if (!Number.isFinite(ts)) continue;
      ingress.push([ts, p.ingressBps]);
      egress.push([ts, p.egressBps]);
    }
    return {
      animation: false,
      grid: { left: 68, right: 12, top: 18, bottom: 24 },
      tooltip: {
        trigger: "axis",
        backgroundColor: palette.surface,
        borderColor: palette.border,
        textStyle: { color: palette.ink, fontSize: 12 },
      },
      legend: { top: 0, right: 8, textStyle: { color: palette.muted, fontSize: 11 }, itemWidth: 10, itemHeight: 4 },
      xAxis: {
        type: "time",
        boundaryGap: false,
        axisLine: { lineStyle: { color: palette.border } },
        axisLabel: { color: palette.muted, fontSize: 11, hideOverlap: true, formatter: (v: number) => fmtTime(v) },
      },
      yAxis: {
        type: "value",
        min: 0,
        axisLabel: { color: palette.muted, fontSize: 11, formatter: (v: number) => formatBps(v) },
        splitLine: { lineStyle: { color: palette.grid } },
      },
      series: [
        { name: t("obs.chart.ingress"), type: "line", showSymbol: false, data: ingress, lineStyle: { width: 2, color: palette.accent }, itemStyle: { color: palette.accent } },
        { name: t("obs.chart.egress"), type: "line", showSymbol: false, data: egress, lineStyle: { width: 2, color: palette.ok }, itemStyle: { color: palette.ok } },
      ],
    };
  }, [palette, points, t]);

  return (
    <div className="obs-charts-grid">
      <div className="obs-chart-card obs-chart-card--full">
        <h3>{t("obs.chart.status")}</h3>
        <EChartsView option={statusOption} resetKey={resetKey} height={210} label={t("obs.chart.status")} />
      </div>
      <div className="obs-chart-card">
        <h3>{t("obs.chart.latency")}</h3>
        <EChartsView option={latencyOption} resetKey={resetKey} height={190} label={t("obs.chart.latency")} />
      </div>
      <div className="obs-chart-card">
        <h3>{t("obs.chart.bandwidth")}</h3>
        <EChartsView option={bwOption} resetKey={resetKey} height={190} label={t("obs.chart.bandwidth")} />
      </div>
    </div>
  );
}
