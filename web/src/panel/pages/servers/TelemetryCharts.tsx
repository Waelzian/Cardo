import { useMemo } from "react";
import type { ServerTelemetry } from "@/shared/api/types";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatClock } from "@/shared/lib/format";
import { medianCadence } from "./telemetryChartFormat";
import {
  TELEMETRY_WINDOWS,
  telemetryWindowMinutes,
  type TelemetryWindowKey,
} from "./telemetryWindow";
import { TelemetryBody } from "./TelemetryBody";
import { TelemetryHeader } from "./TelemetryHeader";
import "./TelemetryCharts.css";

export function TelemetryCharts({ data, cores, windowKey, onWindowChange }: {
  data?: ServerTelemetry;
  cores?: number;
  windowKey: TelemetryWindowKey;
  onWindowChange: (key: TelemetryWindowKey) => void;
}) {
  const { t, lang } = useI18n();
  const samples = useMemo(
    () => [...(data?.samples ?? [])]
      .filter((sample) => Number.isFinite(Date.parse(sample.sampledAt)))
      .sort((a, b) => Date.parse(a.sampledAt) - Date.parse(b.sampledAt)),
    [data?.samples],
  );
  const times = samples.map((sample) => Date.parse(sample.sampledAt));
  const latest = data?.latest ?? samples[samples.length - 1] ?? null;
  const reportInterval = Math.max(1, data?.agent?.reportIntervalSeconds ?? medianCadence(times));
  const windowMinutes = telemetryWindowMinutes(windowKey);
  const fromMs = data ? Date.parse(data.from) : Date.now() - windowMinutes * 60_000;
  const toMs = data ? Date.parse(data.to) : Date.now();
  const bucketSeconds = Math.max(1, data?.bucketSeconds ?? reportInterval);
  const windowLabel = t(
    TELEMETRY_WINDOWS.find((option) => option.key === windowKey)?.labelKey
      ?? "servers.telemetry.window.10m",
  );
  const latestAt = latest ? Date.parse(latest.sampledAt) : null;
  const referenceMs = data ? Date.parse(data.to) : Date.now();
  const ageSeconds = latestAt != null
    ? Math.max(0, Math.round((referenceMs - latestAt) / 1000))
    : null;
  const stale = ageSeconds != null && ageSeconds > Math.max(reportInterval * 3, 60);
  const formatTime = (time: number) => formatClock(time, lang);
  const gapMs = Math.max(bucketSeconds, reportInterval) * 3_000;

  const header = (
    <TelemetryHeader
      windowKey={windowKey}
      onWindowChange={onWindowChange}
      windowLabel={windowLabel}
      reportInterval={reportInterval}
      latest={latest}
      stale={stale}
    />
  );

  if (!latest || samples.length === 0) {
    return (
      <div className="telemetry-charts">
        {header}
        <EmptyState
          title={latest ? t("servers.telemetry.window.empty") : t("servers.telemetry.noSamples")}
        />
      </div>
    );
  }

  return (
    <div className="telemetry-charts">
      {header}
      <TelemetryBody
        latest={latest}
        cores={cores}
        samples={samples}
        times={times}
        fromMs={fromMs}
        toMs={toMs}
        formatTime={formatTime}
        gapMs={gapMs}
      />
    </div>
  );
}
