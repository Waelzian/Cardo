import { Pause, Play, RefreshCw } from "lucide-react";
import { useCallback, useEffect, useState } from "react";
import { errorMessage, networkTrafficApi } from "@/panel/api";
import type {
  NetworkTrafficFlowsResponse,
  NetworkTrafficOverview,
  NetworkTrafficSeriesResponse,
  NetworkTrafficStatus,
  TrafficGroupBy,
  TrafficWindow,
} from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { NetworkTrafficChart } from "./NetworkTrafficChart";
import { NetworkTrafficFlowsTable } from "./NetworkTrafficFlowsTable";
import { formatBps, formatBytes, formatMs, formatPct } from "./trafficFormat";
import "./NetworkTrafficPane.css";

const WINDOWS: readonly TrafficWindow[] = ["15m", "1h", "6h", "24h", "7d"];

export function NetworkTrafficPane() {
  const { t } = useI18n();
  const [windowVal, setWindowVal] = useState<TrafficWindow>("15m");
  const [direction, setDirection] = useState("");
  const [protocol, setProtocol] = useState("");
  const [portDraft, setPortDraft] = useState("");
  const [port, setPort] = useState("");
  const [groupBy, setGroupBy] = useState<TrafficGroupBy>("flow");
  const [autoRefresh, setAutoRefresh] = useState(true);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [status, setStatus] = useState<NetworkTrafficStatus | null>(null);
  const [overview, setOverview] = useState<NetworkTrafficOverview | null>(null);
  const [series, setSeries] = useState<NetworkTrafficSeriesResponse | null>(null);
  const [flows, setFlows] = useState<NetworkTrafficFlowsResponse | null>(null);

  const loadAll = useCallback(async () => {
    setLoading(true);
    setError(null);
    const common = {
      window: windowVal,
      direction: direction || undefined,
      protocol: protocol || undefined,
      port: port || undefined,
    };

    try {
      const [st, ov, sr, fl] = await Promise.all([
        networkTrafficApi.status(),
        networkTrafficApi.overview(common),
        networkTrafficApi.series(common),
        networkTrafficApi.flows({ ...common, groupBy, limit: 50 }),
      ]);
      setStatus(st);
      setOverview(ov);
      setSeries(sr);
      setFlows(fl);
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setLoading(false);
    }
  }, [windowVal, direction, protocol, port, groupBy]);

  useEffect(() => {
    void loadAll();
  }, [loadAll]);

  useEffect(() => {
    if (!autoRefresh) {
      return;
    }

    const timer = window.setInterval(() => {
      if (!document.hidden) {
        void loadAll();
      }
    }, 10_000);
    return () => window.clearInterval(timer);
  }, [autoRefresh, loadAll]);

  return (
    <div className="nt-root">
      <div className="live-obs-toolbar">
        <div className="live-obs-pills" role="group" aria-label={t("networkTraffic.filter.window")}>
          {WINDOWS.map((w) => (
            <button
              key={w}
              type="button"
              className="live-obs-pill"
              aria-pressed={windowVal === w}
              onClick={() => setWindowVal(w)}
            >
              {w}
            </button>
          ))}
        </div>

        <select
          className="live-obs-select"
          value={direction}
          aria-label={t("networkTraffic.filter.direction")}
          onChange={(e) => setDirection(e.target.value)}
        >
          <option value="">{t("networkTraffic.filter.dirAll")}</option>
          <option value="inbound">{t("networkTraffic.filter.dirInbound")}</option>
          <option value="outbound">{t("networkTraffic.filter.dirOutbound")}</option>
        </select>

        <select
          className="live-obs-select"
          value={protocol}
          aria-label={t("networkTraffic.filter.protocol")}
          onChange={(e) => setProtocol(e.target.value)}
        >
          <option value="">{t("networkTraffic.filter.protoAll")}</option>
          <option value="TCP">TCP</option>
          <option value="UDP">UDP</option>
        </select>

        <input
          className="live-obs-input nt-port-input"
          value={portDraft}
          onChange={(e) => setPortDraft(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") setPort(portDraft.trim());
          }}
          placeholder={t("networkTraffic.filter.portPlaceholder")}
        />

        <Button size="small" onClick={() => { setPort(portDraft.trim()); void loadAll(); }} disabled={loading}>
          <RefreshCw size={14} aria-hidden="true" />
          {t("networkTraffic.filter.refresh")}
        </Button>

        <Button size="small" onClick={() => setAutoRefresh((v) => !v)}>
          {autoRefresh ? <Pause size={14} aria-hidden="true" /> : <Play size={14} aria-hidden="true" />}
          {autoRefresh ? t("networkTraffic.filter.autoOn") : t("networkTraffic.filter.autoOff")}
        </Button>
      </div>

      {error ? <p className="nt-banner nt-banner--error" role="alert">{error}</p> : null}

      {status && !status.available ? (
        <p className="nt-banner nt-banner--warn" role="status">
          {t("networkTraffic.banner.unavailable", { mode: status.error || status.mode })}
        </p>
      ) : null}

      <div className="nt-kpi-grid">
        <div className="nt-kpi">
          <span className="nt-kpi__label">{t("networkTraffic.kpi.bytesIn")}</span>
          <strong className="nt-kpi__val">{formatBps(overview?.bytesInPerSec ?? 0)}</strong>
          <span className="nt-kpi__sub">
            {t("networkTraffic.kpi.totalWindow", { value: formatBytes(overview?.totalBytesIn ?? 0) })}
          </span>
        </div>
        <div className="nt-kpi nt-kpi--ok">
          <span className="nt-kpi__label">{t("networkTraffic.kpi.bytesOut")}</span>
          <strong className="nt-kpi__val">{formatBps(overview?.bytesOutPerSec ?? 0)}</strong>
          <span className="nt-kpi__sub">
            {t("networkTraffic.kpi.totalWindow", { value: formatBytes(overview?.totalBytesOut ?? 0) })}
          </span>
        </div>
        <div className="nt-kpi">
          <span className="nt-kpi__label">{t("networkTraffic.kpi.activeFlows")}</span>
          <strong className="nt-kpi__val">{overview?.activeFlows ?? status?.activeFlows ?? 0}</strong>
          <span className="nt-kpi__sub">
            {t("networkTraffic.kpi.l4l7Mix", {
              l4: formatPct(overview?.l4Share ?? 0),
              l7: formatPct(overview?.l7Share ?? 0),
            })}
          </span>
        </div>
        <div
          className={`nt-kpi ${(overview?.l7ErrorRate ?? 0) >= 0.05
            ? "nt-kpi--err"
            : (overview?.l7ErrorRate ?? 0) >= 0.01
              ? "nt-kpi--warn"
              : "nt-kpi--ok"}`}
        >
          <span className="nt-kpi__label">{t("networkTraffic.kpi.l7Health")}</span>
          <strong className="nt-kpi__val">{(overview?.l7Rps ?? 0).toFixed(1)} req/s</strong>
          <span className="nt-kpi__sub">
            {t("networkTraffic.kpi.l7Sub", {
              err: formatPct(overview?.l7ErrorRate ?? 0),
              p95: formatMs(overview?.l7P95Ms ?? 0),
            })}
          </span>
        </div>
      </div>

      <NetworkTrafficChart points={series?.points ?? []} stepSeconds={series?.stepSeconds ?? 15} />

      <NetworkTrafficFlowsTable
        groupBy={groupBy}
        onGroupByChange={setGroupBy}
        items={flows?.items ?? []}
      />
    </div>
  );
}
