import { useMemo } from "react";
import type { ServerMetricSample, ServerTelemetry } from "@/shared/api/types";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { TimeSeriesChart } from "@/shared/components/ui/TimeSeriesChart";
import type { ChartSeries } from "@/shared/components/ui/chartTypes";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatClock, formatRelative } from "@/shared/lib/format";
import { formatBytes, formatPercent, formatRate } from "./serverFormat";
import { TelemetryDiskChart } from "./TelemetryDiskChart";
import { TelemetryMetricPanel } from "./TelemetryMetricPanel";
import { TelemetryWindowTabs } from "./TelemetryWindowTabs";
import {
  byteScale,
  byteTick,
  loadTick,
  medianCadence,
  memoryPercent,
  percentTick,
  usageTone,
  type Tone,
} from "./telemetryChartFormat";
import {
  TELEMETRY_WINDOWS,
  telemetryWindowMinutes,
  type TelemetryWindowKey,
} from "./telemetryWindow";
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
  const axisLabel = (minutes: number) => minutes >= 60 && minutes % 60 === 0
    ? t("servers.telemetry.axis.hoursAgo", { hours: minutes / 60 })
    : t("servers.telemetry.axis.ago", { minutes });
  const axisLabels = [
    axisLabel(windowMinutes),
    axisLabel(Math.max(1, Math.round(windowMinutes / 2))),
    t("servers.telemetry.axis.now"),
  ] as const;
  const windowLabel = t(
    TELEMETRY_WINDOWS.find((option) => option.key === windowKey)?.labelKey
      ?? "servers.telemetry.window.10m",
  );
  const latestAt = latest ? Date.parse(latest.sampledAt) : null;
  const ageSeconds = latestAt != null ? Math.max(0, Math.round((Date.now() - latestAt) / 1000)) : null;
  const stale = ageSeconds != null && ageSeconds > Math.max(reportInterval * 3, 60);
  const formatTime = (time: number) => formatClock(time, lang);
  const gapMs = Math.max(bucketSeconds, reportInterval) * 3_000;

  const header = (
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

  const latestMemory = memoryPercent(latest);
  const coreLabel = cores && cores > 0
    ? t(cores === 1 ? "servers.telemetry.chart.core" : "servers.telemetry.chart.cores", { count: cores })
    : undefined;
  const cpuTone = usageTone(latest.cpuUsedPercent);
  const memoryTone = usageTone(latestMemory);
  const loadTone: Tone = cores && cores > 0
    ? latest.load1 > cores
      ? "danger"
      : latest.load1 > cores * 0.75
        ? "warning"
        : "normal"
    : "normal";
  const disks = latest.diskUsedPercent;

  const cpuSeries: ChartSeries[] = [{
    id: "cpu",
    label: t("servers.telemetry.cpu"),
    values: samples.map((sample) => sample.cpuUsedPercent),
    fill: true,
    format: formatPercent,
  }];
  const memorySeries: ChartSeries[] = [{
    id: "memory",
    label: t("servers.telemetry.memoryUsed"),
    values: samples.map(memoryPercent),
    fill: true,
    format: formatPercent,
  }];
  const networkSeries: ChartSeries[] = [
    {
      id: "rx",
      label: t("servers.telemetry.chart.in"),
      values: samples.map((sample) => sample.netRxBytesSec),
      fill: true,
      format: formatRate,
    },
    {
      id: "tx",
      label: t("servers.telemetry.chart.out"),
      values: samples.map((sample) => sample.netTxBytesSec),
      tone: "muted",
      dashed: true,
      format: formatRate,
    },
  ];
  const loadSeries: ChartSeries[] = [{
    id: "load",
    label: t("servers.telemetry.load"),
    values: samples.map((sample) => sample.load1),
    fill: true,
    format: (value) => value.toFixed(2),
  }];
  const networkScale = byteScale(
    Math.max(1, ...samples.map((sample) => Math.max(sample.netRxBytesSec, sample.netTxBytesSec))),
  );
  const chartLabel = (title: string, value: string) =>
    `${title}。${t("servers.telemetry.chart.current")} ${value}。${t("servers.telemetry.chart.hint")}`;

  return (
    <div className="telemetry-charts">
      {header}

      <div className="telemetry-grid">
        <TelemetryMetricPanel
          title={t("servers.telemetry.chart.cpu")}
          value={formatPercent(latest.cpuUsedPercent)}
          tone={cpuTone}
          badge={cpuTone === "danger" ? t("servers.telemetry.chart.high") : undefined}
        >
          <TimeSeriesChart
            times={times}
            series={cpuSeries}
            domain={[0, 100]}
            timeDomain={[fromMs, toMs]}
            maxGapMs={gapMs}
            ariaLabel={chartLabel(t("servers.telemetry.chart.cpu"), formatPercent(latest.cpuUsedPercent))}
            axisLabels={axisLabels}
            formatTime={formatTime}
            formatTick={percentTick}
          />
        </TelemetryMetricPanel>

        <TelemetryMetricPanel
          title={t("servers.telemetry.chart.memory")}
          value={formatPercent(latestMemory)}
          detail={`${formatBytes(latest.memoryUsedBytes)} / ${formatBytes(latest.memoryTotalBytes)}`}
          tone={memoryTone}
          badge={memoryTone === "danger" ? t("servers.telemetry.chart.high") : undefined}
        >
          <TimeSeriesChart
            times={times}
            series={memorySeries}
            domain={[0, 100]}
            timeDomain={[fromMs, toMs]}
            maxGapMs={gapMs}
            ariaLabel={chartLabel(t("servers.telemetry.chart.memory"), formatPercent(latestMemory))}
            axisLabels={axisLabels}
            formatTime={formatTime}
            formatTick={percentTick}
          />
        </TelemetryMetricPanel>

        <TelemetryMetricPanel
          title={t("servers.telemetry.chart.network")}
          value={`↓ ${formatRate(latest.netRxBytesSec)}`}
          detail={`↑ ${formatRate(latest.netTxBytesSec)}`}
          legend={[
            { label: t("servers.telemetry.chart.in"), tone: "accent" },
            { label: t("servers.telemetry.chart.out"), tone: "muted", dashed: true },
          ]}
        >
          <TimeSeriesChart
            times={times}
            series={networkSeries}
            domain={networkScale.domain}
            ticks={networkScale.ticks}
            timeDomain={[fromMs, toMs]}
            maxGapMs={gapMs}
            ariaLabel={chartLabel(
              t("servers.telemetry.chart.network"),
              `↓ ${formatRate(latest.netRxBytesSec)} / ↑ ${formatRate(latest.netTxBytesSec)}`,
            )}
            axisLabels={axisLabels}
            formatTime={formatTime}
            formatTick={byteTick}
          />
        </TelemetryMetricPanel>

        <TelemetryMetricPanel
          title={t("servers.telemetry.chart.load")}
          value={latest.load1.toFixed(2)}
          detail={coreLabel}
          tone={loadTone}
          badge={loadTone === "danger" ? t("servers.telemetry.chart.overCore") : undefined}
        >
          <TimeSeriesChart
            times={times}
            series={loadSeries}
            timeDomain={[fromMs, toMs]}
            maxGapMs={gapMs}
            reference={coreLabel && cores
              ? { value: cores, label: coreLabel }
              : undefined}
            ariaLabel={chartLabel(t("servers.telemetry.chart.load"), latest.load1.toFixed(2))}
            axisLabels={axisLabels}
            formatTime={formatTime}
            formatTick={loadTick}
          />
        </TelemetryMetricPanel>
      </div>

      {disks.length > 0 ? <TelemetryDiskChart disks={disks} /> : null}

      <div className="sr-only">
        <table>
          <caption>
            {t("servers.telemetry.chart.caption", {
              from: formatClock(fromMs, lang),
              to: formatClock(toMs, lang),
            })}
          </caption>
          <thead>
            <tr>
              <th scope="col">{t("servers.telemetry.sampledAt")}</th>
              <th scope="col">{t("servers.telemetry.cpu")}</th>
              <th scope="col">{t("servers.telemetry.memoryUsed")}</th>
              <th scope="col">{t("servers.telemetry.load")}</th>
              <th scope="col">{t("servers.telemetry.netRx")}</th>
              <th scope="col">{t("servers.telemetry.netTx")}</th>
            </tr>
          </thead>
          <tbody>
            {samples.map((sample: ServerMetricSample) => (
              <tr key={sample.sampledAt}>
                <th scope="row">{formatClock(sample.sampledAt, lang)}</th>
                <td>{formatPercent(sample.cpuUsedPercent)}</td>
                <td>{formatPercent(memoryPercent(sample))}</td>
                <td>{sample.load1.toFixed(2)}</td>
                <td>{formatRate(sample.netRxBytesSec)}</td>
                <td>{formatRate(sample.netTxBytesSec)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
