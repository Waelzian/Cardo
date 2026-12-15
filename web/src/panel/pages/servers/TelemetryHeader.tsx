import type { ServerMetricSample } from "@/shared/api/types";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatClock, formatRelative } from "@/shared/lib/format";
import { TelemetryWindowTabs } from "./TelemetryWindowTabs";
import type { TelemetryWindowKey } from "./telemetryWindow";

export function TelemetryHeader({
  windowKey,
  onWindowChange,
  windowLabel,
  reportInterval,
  latest,
  stale,
}: {
  windowKey: TelemetryWindowKey;
  onWindowChange: (key: TelemetryWindowKey) => void;
  windowLabel: string;
  reportInterval: number;
  latest: ServerMetricSample | null;
  stale: boolean;
}) {
  const { t, lang } = useI18n();

  return (
    <div className="telemetry-head">
      <div>
        <p className="telemetry-window">
          {t("servers.telemetry.window.range", { window: windowLabel })}
        </p>
        <p className="telemetry-sub">
          {t("servers.telemetry.cadence", { seconds: reportInterval })}
        </p>
      </div>
      <div className="telemetry-head__side">
        <TelemetryWindowTabs value={windowKey} onChange={onWindowChange} />
        <div className="telemetry-head__meta">
          <span className="telemetry-updated">
            {latest
              ? t("servers.telemetry.lastSample", {
                time: formatClock(latest.sampledAt, lang),
                relative: formatRelative(latest.sampledAt, lang),
              })
              : t("servers.telemetry.noSamples")}
          </span>
          {stale ? <StatusBadge tone="warning">{t("servers.telemetry.stale")}</StatusBadge> : null}
          <span className="telemetry-hint">{t("servers.telemetry.chart.hint")}</span>
        </div>
      </div>
    </div>
  );
}
