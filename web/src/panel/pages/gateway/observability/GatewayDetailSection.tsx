import { useMemo } from "react";
import type {
  GatewayDetailedMetricsResponse,
  GatewayDetailedPoint,
  GatewayLiveFrame,
} from "@/shared/api/types";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { TimeSeriesChart } from "@/shared/components/ui/TimeSeriesChart";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatBps, formatMs, formatPct } from "../../realtime/trafficFormat";
import { GatewayDetailCharts } from "./GatewayDetailCharts";
import { GatewayTopRoutesPanel } from "./GatewayTopRoutesPanel";
import { formatRate } from "./observabilityFormat";
import type { GatewayLiveStatus } from "./useGatewayLiveStream";

export type ObsWindow = "live" | "15m" | "1h" | "6h" | "24h" | "7d";
const WINDOWS: readonly ObsWindow[] = ["live", "15m", "1h", "6h", "24h", "7d"];

type Props = {
  selectedId: string;
  windowKey: ObsWindow;
  onWindowChange: (value: ObsWindow) => void;
  instanceId: string;
  onInstanceChange: (value: string) => void;
  routeDraft: string;
  onRouteDraftChange: (value: string) => void;
  routeFilter: string;
  onApplyRoute: () => void;
  metricsData: GatewayDetailedMetricsResponse | undefined;
  detailedLoading: boolean;
  liveFrames: GatewayLiveFrame[];
  liveLatest: GatewayLiveFrame | null;
  liveStatus: GatewayLiveStatus;
};

export function GatewayDetailSection(props: Props) {
  const { t, lang } = useI18n();
  const isLive = props.windowKey === "live";
  const metricsData = props.metricsData;

  const livePoints = useMemo<GatewayDetailedPoint[]>(
    () =>
      props.liveFrames.map((f) => ({
        timestamp: f.timestamp,
        qps: f.qps,
        status2xx: f.status2xx,
        status3xx: f.status3xx,
        status4xx: f.status4xx,
        status5xx: f.status5xx,
        p50Ms: 0,
        p95Ms: f.p95Ms,
        p99Ms: 0,
        ingressBps: f.ingressBps,
        egressBps: f.egressBps,
        authRequests: 0,
        authDenied: f.authDenied,
      })),
    [props.liveFrames],
  );

  const activePoints = isLive ? livePoints : (metricsData?.points ?? []);
  const showVmCharts = isLive || Boolean(metricsData?.vmAvailable);
  const kpiQps = isLive ? (props.liveLatest?.qps ?? 0) : (metricsData?.qps ?? 0);
  const kpiP95 = isLive ? (props.liveLatest?.p95Ms ?? 0) : (metricsData?.p95Ms ?? 0);
  const kpiIn = isLive ? (props.liveLatest?.ingressBps ?? 0) : (metricsData?.ingressBps ?? 0);
  const kpiOut = isLive ? (props.liveLatest?.egressBps ?? 0) : (metricsData?.egressBps ?? 0);
  const kpiConns = isLive ? (props.liveLatest?.activeConnections ?? 0) : (metricsData?.activeConnections ?? 0);
  const kpiErr = isLive
    ? props.liveLatest && props.liveLatest.qps > 0
      ? (props.liveLatest.status4xx + props.liveLatest.status5xx) / props.liveLatest.qps
      : 0
    : (metricsData?.errorRate ?? 0);

  const fallbackTimes = activePoints.map((p) => Date.parse(p.timestamp));
  const fallbackSeries = [
    { id: "requests", label: t("obs.series.requests"), values: activePoints.map((p) => p.authRequests), tone: "ink" as const, format: (v: number) => formatRate(v) },
    { id: "denied", label: t("obs.series.denied"), values: activePoints.map((p) => p.authDenied), tone: "accent" as const, format: (v: number) => formatRate(v) },
  ];
  const liveRoutes = isLive && props.liveLatest
    ? props.liveLatest.topRoutes.map((r) => ({ route: r.route, service: "", qps: r.qps, errorRate: r.errorRate, p95Ms: 0 }))
    : (metricsData?.topRoutes ?? []);

  return (
    <div className="f-stack">
      <div className="live-obs-toolbar">
        <div className="live-obs-pills" role="group">
          {WINDOWS.map((w) => (
            <button
              key={w}
              type="button"
              className="live-obs-pill"
              aria-pressed={props.windowKey === w}
              onClick={() => props.onWindowChange(w)}
            >
              {w === "live" ? t("obs.window.live") : w}
            </button>
          ))}
        </div>
        {!isLive ? (
          <>
            <Select
              className="live-obs-select"
              aria-label={t("obs.filter.instance")}
              value={props.instanceId}
              onChange={(e) => props.onInstanceChange(e.target.value)}
            >
              <option value="">{t("obs.filter.allInstances")}</option>
              {(metricsData?.instances ?? []).map((inst) => (
                <option key={inst.id} value={inst.id}>{inst.name}</option>
              ))}
            </Select>
            <Input
              className="live-obs-input obs-route-input"
              value={props.routeDraft}
              onChange={(e) => props.onRouteDraftChange(e.target.value)}
              onKeyDown={(e) => { if (e.key === "Enter") props.onApplyRoute(); }}
              placeholder={t("obs.filter.routePlaceholder")}
            />
          </>
        ) : (
          <span className="live-obs-meta">
            <i className={`live-obs-live-dot${props.liveStatus === "connected" ? " live-obs-live-dot--on" : ""}`} aria-hidden="true" />
            {t(
              props.liveStatus === "connected"
                ? "obs.live.connected"
                : props.liveStatus === "paused"
                  ? "obs.live.paused"
                  : props.liveStatus === "error"
                    ? "obs.live.degraded"
                    : "obs.live.connecting",
            )}
          </span>
        )}
      </div>

      {showVmCharts ? (
        <>
          <div className="obs-kpi-strip">
            <div><span>{t("obs.kpi.qps")}</span><strong>{kpiQps.toFixed(2)}</strong></div>
            <div><span>{t("obs.kpi.errorRate")}</span><strong>{formatPct(kpiErr)}</strong></div>
            <div><span>{t("obs.kpi.p95")}</span><strong>{formatMs(kpiP95)}</strong></div>
            <div><span>{t("obs.kpi.bandwidth")}</span><strong>{formatBps(kpiIn)} / {formatBps(kpiOut)}</strong></div>
            <div><span>{t("obs.kpi.connections")}</span><strong>{Math.round(kpiConns)}</strong></div>
          </div>
          {activePoints.length < 2 ? (
            <p className="obs-muted">{t("obs.series.empty")}</p>
          ) : (
            <GatewayDetailCharts
              points={activePoints}
              resetKey={`${props.selectedId}-${props.windowKey}-${props.instanceId}-${props.routeFilter}`}
            />
          )}
        </>
      ) : !metricsData && props.detailedLoading ? (
        <TableSkeleton label={t("common.loading")} columns={2} rows={2} />
      ) : (
        <div className="obs-chart">
          <p className="f-notice" role="status">{t("obs.chart.vmFallback")}</p>
          {activePoints.length === 0 ? (
            <p className="obs-muted">{t("obs.series.empty")}</p>
          ) : (
            <TimeSeriesChart
              times={fallbackTimes}
              series={fallbackSeries}
              maxGapMs={5 * 60_000}
              ariaLabel={t("obs.series.title")}
              axisLabels={[t("obs.series.axisStart"), t("obs.series.axisMid"), t("obs.series.axisNow")]}
              formatTime={(time) => new Date(time).toLocaleTimeString(lang === "zh" ? "zh-CN" : "en-GB", { hour: "2-digit", minute: "2-digit" })}
              formatTick={(value) => formatRate(value)}
            />
          )}
        </div>
      )}

      <GatewayTopRoutesPanel routes={liveRoutes} reasons={metricsData?.authReasons ?? []} />
    </div>
  );
}
