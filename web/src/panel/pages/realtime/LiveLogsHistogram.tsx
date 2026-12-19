import { useMemo } from "react";
import type { EChartsCoreOption } from "echarts/core";
import type { LogHistogramBucket } from "@/shared/api/types";
import { EChartsView } from "@/shared/components/ui/EChartsView";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useChartPalette } from "@/shared/lib/chartPalette";

export function LiveLogsHistogram({
  buckets,
  resetKey,
}: {
  buckets: LogHistogramBucket[];
  resetKey: string;
}) {
  const { t } = useI18n();
  const palette = useChartPalette();

  const option = useMemo<EChartsCoreOption>(() => {
    const data = buckets.map((b) => [Date.parse(b.timestamp), b.count]);
    return {
      animation: false,
      grid: { left: 42, right: 10, top: 8, bottom: 20 },
      tooltip: {
        trigger: "axis",
        backgroundColor: palette.surface,
        borderColor: palette.border,
        textStyle: { color: palette.ink, fontSize: 12 },
      },
      xAxis: {
        type: "time",
        axisLine: { lineStyle: { color: palette.border } },
        axisLabel: {
          color: palette.muted,
          fontSize: 10,
          hideOverlap: true,
          formatter: (v: number) => new Date(v).toLocaleTimeString([], { hour12: false, hour: "2-digit", minute: "2-digit" }),
        },
      },
      yAxis: {
        type: "value",
        min: 0,
        minInterval: 1,
        splitNumber: 2,
        axisLabel: { color: palette.muted, fontSize: 10 },
        splitLine: { lineStyle: { color: palette.grid } },
      },
      series: [
        {
          name: t("liveObserve.logs.histogramTitle"),
          type: "bar",
          barMaxWidth: 14,
          itemStyle: { color: palette.accent, borderRadius: [2, 2, 0, 0] },
          data,
        },
      ],
    };
  }, [buckets, palette, t]);

  if (buckets.length === 0) return null;

  return (
    <div style={{ marginBlockEnd: "12px" }}>
      <EChartsView option={option} resetKey={resetKey} height={84} label={t("liveObserve.logs.histogramTitle")} />
    </div>
  );
}
