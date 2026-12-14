import { useMemo } from "react";
import type { EChartsCoreOption } from "echarts/core";
import { EChartsView } from "@/shared/components/ui/EChartsView";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatClock, formatRate } from "./mapTheme";
import type { RealtimeHistoryPoint } from "./useRealtimeMapStream";

type TooltipItem = { axisValue?: string; seriesName?: string; value?: number };

const TOTAL_COLOR = "#00E5FF";
const BLOCKED_COLOR = "#FF3B30";

function areaGradient(rgb: string, alpha: number) {
  return {
    type: "linear",
    x: 0,
    y: 0,
    x2: 0,
    y2: 1,
    colorStops: [
      { offset: 0, color: `rgba(${rgb}, ${alpha})` },
      { offset: 1, color: `rgba(${rgb}, 0)` },
    ],
  };
}

/** 60 秒 QPS / 拦截双曲线；坐标轴隐藏，只保留趋势本身。 */
export function HudSparkline({ history, height = 62 }: { history: RealtimeHistoryPoint[]; height?: number }) {
  const { t, lang } = useI18n();

  const option = useMemo<EChartsCoreOption>(() => {
    const labels = history.map((point) => formatClock(point.timestamp, lang));
    const totalName = t("realtime.summary.totalQps");
    const blockedName = t("realtime.summary.blockedQps");

    return {
      animationDurationUpdate: 300,
      grid: { left: 0, right: 0, top: 6, bottom: 0 },
      tooltip: {
        trigger: "axis",
        backgroundColor: "rgba(5, 10, 20, 0.92)",
        borderColor: "rgba(56, 189, 248, 0.32)",
        borderWidth: 1,
        padding: [6, 9],
        textStyle: { color: "#E8F2FA", fontSize: 11 },
        axisPointer: { type: "line", lineStyle: { color: "rgba(56, 189, 248, 0.4)" } },
        formatter: (params: unknown) => {
          const items = (Array.isArray(params) ? params : [params]) as TooltipItem[];
          const head = items[0]?.axisValue ?? "";
          const rows = items.map((item) => {
            const color = item.seriesName === blockedName ? BLOCKED_COLOR : TOTAL_COLOR;
            const value = formatRate(Number(item.value ?? 0));
            return `<span style="color:${color}">●</span> ${item.seriesName}: <strong>${value}</strong>`;
          });
          return [head, ...rows].join("<br/>");
        },
      },
      xAxis: {
        type: "category",
        boundaryGap: false,
        show: false,
        data: labels,
      },
      yAxis: { type: "value", show: false, min: 0 },
      series: [
        {
          name: totalName,
          type: "line",
          smooth: 0.3,
          symbol: "none",
          silent: false,
          lineStyle: { width: 1.6, color: TOTAL_COLOR },
          areaStyle: { color: areaGradient("0, 229, 255", 0.3) },
          data: history.map((point) => point.totalQps),
        },
        {
          name: blockedName,
          type: "line",
          smooth: 0.3,
          symbol: "none",
          lineStyle: { width: 1.2, color: BLOCKED_COLOR },
          areaStyle: { color: areaGradient("255, 59, 48", 0.22) },
          data: history.map((point) => point.blockedQps),
        },
      ],
    };
  }, [history, lang, t]);

  return (
    <EChartsView
      option={option}
      height={height}
      label={t("realtime.hud.trendAria")}
      className="rtm-spark"
    />
  );
}
