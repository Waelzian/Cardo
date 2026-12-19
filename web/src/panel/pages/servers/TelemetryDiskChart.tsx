import { useMemo } from "react";
import type { EChartsCoreOption } from "echarts/core";
import type { ServerDiskUsage } from "@/shared/api/types";
import { EChartsView } from "@/shared/components/ui/EChartsView";
import { useChartPalette } from "@/shared/lib/chartPalette";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { diskPercent, formatBytes, formatPercent } from "./serverFormat";
import { escapeHtml, usageTone } from "./telemetryChartFormat";

export function TelemetryDiskChart({ disks }: { disks: readonly ServerDiskUsage[] }) {
  const { t } = useI18n();
  const palette = useChartPalette();

  const option = useMemo<EChartsCoreOption>(() => ({
    animation: false,
    grid: { left: 8, right: 132, top: 8, bottom: 8, containLabel: true },
    tooltip: {
      trigger: "item",
      backgroundColor: palette.surface,
      borderColor: palette.border,
      borderWidth: 1,
      padding: [8, 10],
      textStyle: { color: palette.ink, fontSize: 12 },
      formatter: (params: unknown) => {
        const item = params as { dataIndex?: number };
        const disk = item.dataIndex == null ? undefined : disks[item.dataIndex];
        if (!disk) {
          return "";
        }

        const device = disk.device ? `<br/><span style="color:${palette.muted}">${escapeHtml(disk.device)}</span>` : "";
        return `${escapeHtml(disk.mount)}${device}<br/>${formatBytes(disk.usedBytes)} / ${formatBytes(disk.totalBytes)}`
          + ` · ${formatPercent(diskPercent(disk))}`;
      },
    },
    xAxis: { type: "value", min: 0, max: 100, show: false },
    yAxis: {
      type: "category",
      data: disks.map((disk) => disk.mount),
      inverse: true,
      axisLine: { show: false },
      axisTick: { show: false },
      axisLabel: {
        color: palette.muted,
        fontSize: 11,
        width: 168,
        overflow: "truncate",
      },
    },
    series: [{
      type: "bar",
      barWidth: 8,
      showBackground: true,
      backgroundStyle: { color: palette.grid },
      data: disks.map((disk) => {
        const percent = diskPercent(disk);
        const tone = usageTone(percent);
        return {
          value: Math.round(percent),
          itemStyle: {
            color: tone === "danger" ? palette.danger : tone === "warning" ? palette.warning : palette.accent,
          },
        };
      }),
      label: {
        show: true,
        position: "right",
        color: palette.ink,
        fontSize: 11,
        formatter: (params: unknown) => {
          const item = params as { dataIndex?: number; value?: number };
          const disk = item.dataIndex == null ? undefined : disks[item.dataIndex];
          if (!disk) {
            return `${item.value ?? 0}%`;
          }
          return `${item.value ?? 0}% · ${formatBytes(disk.usedBytes)} / ${formatBytes(disk.totalBytes)}`;
        },
      },
    }],
  }), [disks, palette]);

  const height = Math.max(96, disks.length * 38);

  return (
    <div className="telemetry-disks">
      <h3>{t("servers.telemetry.chart.disks")}</h3>
      <div className="telemetry-disks__scroll">
        <EChartsView
          option={option}
          height={height}
          label={t("servers.telemetry.chart.disks")}
          className="telemetry-disks__chart"
          resetKey={`disks-${disks.length}`}
        />
      </div>
      <table className="sr-only">
        <caption>{t("servers.telemetry.chart.disks")}</caption>
        <thead>
          <tr>
            <th scope="col">{t("servers.telemetry.disks")}</th>
            <th scope="col">{t("servers.telemetry.diskUsed")}</th>
            <th scope="col">{t("servers.telemetry.usedPercent")}</th>
          </tr>
        </thead>
        <tbody>
          {disks.map((disk) => (
            <tr key={`${disk.device}:${disk.mount}`}>
              <th scope="row">{disk.mount}</th>
              <td>{formatBytes(disk.usedBytes)} / {formatBytes(disk.totalBytes)}</td>
              <td>{formatPercent(diskPercent(disk))}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
