import { useMemo } from "react";
import type { EChartsCoreOption } from "echarts/core";
import { EChartsView } from "@/shared/components/ui/EChartsView";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useChartPalette, type ChartPalette } from "@/shared/lib/chartPalette";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatBytes, formatPercent } from "./serverFormat";
import type { Tone } from "./telemetryChartFormat";

type Props = {
  cpuPercent: number;
  cpuTone: Tone;
  cores?: number;
  memoryPercent: number;
  memoryTone: Tone;
  memoryUsedBytes: number;
  memoryTotalBytes: number;
};

function toneColor(tone: Tone, palette: ChartPalette): string {
  return tone === "danger" ? palette.danger : tone === "warning" ? palette.warning : palette.accent;
}

function gaugeOption(value: number, color: string, palette: ChartPalette): EChartsCoreOption {
  const rounded = Math.round(Math.min(100, Math.max(0, value)));

  return {
    animation: false,
    series: [{
      type: "gauge",
      startAngle: 90,
      endAngle: -270,
      radius: "94%",
      center: ["50%", "50%"],
      pointer: { show: false },
      progress: {
        show: true,
        roundCap: false,
        width: 10,
        itemStyle: { color },
      },
      axisLine: { lineStyle: { width: 10, color: [[1, palette.grid]] } },
      axisTick: { show: false },
      splitLine: { show: false },
      axisLabel: { show: false },
      title: { show: false },
      detail: {
        offsetCenter: [0, 0],
        fontSize: 22,
        fontWeight: 600,
        color: palette.ink,
        formatter: "{value}%",
      },
      data: [{ value: rounded }],
    }],
  };
}

/** CPU / 内存的瞬时读数：环形仪表盘只表达“现在”，历史趋势在下方折线图。 */
export function TelemetryGauges({
  cpuPercent,
  cpuTone,
  cores,
  memoryPercent,
  memoryTone,
  memoryUsedBytes,
  memoryTotalBytes,
}: Props) {
  const { t } = useI18n();
  const palette = useChartPalette();
  const cpuOption = useMemo(
    () => gaugeOption(cpuPercent, toneColor(cpuTone, palette), palette),
    [cpuPercent, cpuTone, palette],
  );
  const memoryOption = useMemo(
    () => gaugeOption(memoryPercent, toneColor(memoryTone, palette), palette),
    [memoryPercent, memoryTone, palette],
  );
  const coreLabel = cores && cores > 0
    ? t(cores === 1 ? "servers.telemetry.chart.core" : "servers.telemetry.chart.cores", { count: cores })
    : "—";

  return (
    <div className="telemetry-gauges">
      <section className="telemetry-gauge">
        <header className="telemetry-gauge__head">
          <h3>{t("servers.telemetry.chart.cpu")}</h3>
          {cpuTone === "danger" ? <StatusBadge tone="danger">{t("servers.telemetry.chart.high")}</StatusBadge> : null}
        </header>
        <EChartsView
          option={cpuOption}
          height={148}
          label={`${t("servers.telemetry.chart.cpu")} ${formatPercent(cpuPercent)}`}
        />
        <p className="telemetry-gauge__detail">{coreLabel}</p>
      </section>

      <section className="telemetry-gauge">
        <header className="telemetry-gauge__head">
          <h3>{t("servers.telemetry.chart.memory")}</h3>
          {memoryTone === "danger" ? <StatusBadge tone="danger">{t("servers.telemetry.chart.high")}</StatusBadge> : null}
        </header>
        <EChartsView
          option={memoryOption}
          height={148}
          label={`${t("servers.telemetry.chart.memory")} ${formatPercent(memoryPercent)}`}
        />
        <p className="telemetry-gauge__detail">
          {formatBytes(memoryUsedBytes)} / {formatBytes(memoryTotalBytes)}
        </p>
      </section>
    </div>
  );
}
