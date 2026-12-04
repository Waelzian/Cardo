import type { ServerDiskUsage } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { diskPercent, formatBytes, formatPercent } from "./serverFormat";
import { usageTone } from "./telemetryChartFormat";

export function TelemetryDiskChart({ disks }: { disks: readonly ServerDiskUsage[] }) {
  const { t } = useI18n();

  return (
    <div className="telemetry-disks">
      <h3>{t("servers.telemetry.chart.disks")}</h3>
      <div className="telemetry-disks__scale" aria-hidden="true">
        <span />
        <span className="telemetry-disks__scale-track">
          <i>0%</i>
          <i>50%</i>
          <i>100%</i>
        </span>
        <span />
        <span />
      </div>
      <ul>
        {disks.map((disk) => {
          const percent = diskPercent(disk);
          const tone = usageTone(percent);
          return (
            <li key={`${disk.device}:${disk.mount}`}>
              <span className="telemetry-disks__mount" title={disk.device}>{disk.mount}</span>
              <span className="telemetry-disks__track">
                <span
                  className={`telemetry-disks__fill telemetry-disks__fill--${tone}`}
                  style={{ inlineSize: `${Math.min(100, Math.max(0, percent))}%` }}
                />
              </span>
              <span className="telemetry-disks__value">{formatPercent(percent)}</span>
              <span className="telemetry-disks__detail">
                {formatBytes(disk.usedBytes)} / {formatBytes(disk.totalBytes)}
              </span>
            </li>
          );
        })}
      </ul>
    </div>
  );
}
