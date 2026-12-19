import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Pause, Play, RefreshCw } from "lucide-react";
import { useMemo, useState } from "react";
import { errorMessage, networkTrafficApi } from "@/panel/api";
import type { TrafficGroupBy, TrafficWindow } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { NetworkTrafficChart } from "./NetworkTrafficChart";
import { NetworkTrafficFlowsTable } from "./NetworkTrafficFlowsTable";
import { formatBps, formatBytes, formatMs, formatPct } from "./trafficFormat";
import "./NetworkTrafficPane.css";

const WINDOWS: readonly TrafficWindow[] = ["15m", "1h", "6h", "24h", "7d"];
type SourceMode = "auto" | "ebpf" | "agent";

export function NetworkTrafficPane() {
  const { t } = useI18n();
  const [windowVal, setWindowVal] = useState<TrafficWindow>("15m");
  const [sourceMode, setSourceMode] = useState<SourceMode>("auto");
  const [serverId, setServerId] = useState("");
  const [iface, setIface] = useState("");
  const [direction, setDirection] = useState("");
  const [protocol, setProtocol] = useState("");
  const [portDraft, setPortDraft] = useState("");
  const [port, setPort] = useState("");
  const [serviceDraft, setServiceDraft] = useState("");
  const [serviceName, setServiceName] = useState("");
  const [groupBy, setGroupBy] = useState<TrafficGroupBy>("flow");
  const [autoRefresh, setAutoRefresh] = useState(true);

  const scopesQuery = useQuery({
    queryKey: ["network-traffic-scopes"],
    queryFn: networkTrafficApi.scopes,
    staleTime: 60_000,
    placeholderData: keepPreviousData,
  });

  const nodes = scopesQuery.data?.nodes ?? [];
  const selectedNode = nodes.find((n) => n.id === serverId);
  const ifaceOptions = useMemo(() => {
    if (selectedNode) return selectedNode.interfaces;
    const set = new Set<string>();
    for (const i of scopesQuery.data?.ebpfInterfaces ?? []) set.add(i);
    for (const n of nodes) for (const i of n.interfaces) set.add(i);
    return [...set].sort();
  }, [nodes, scopesQuery.data?.ebpfInterfaces, selectedNode]);

  const common = {
    window: windowVal,
    source: sourceMode,
    serverId: serverId || undefined,
    iface: iface || undefined,
    direction: direction || undefined,
    protocol: protocol || undefined,
    port: port || undefined,
    serviceName: serviceName || undefined,
  };
  const pollInterval = autoRefresh ? 10_000 : false;

  const statusQuery = useQuery({
    queryKey: ["network-traffic-status"],
    queryFn: networkTrafficApi.status,
    staleTime: 60_000,
    placeholderData: keepPreviousData,
  });

  const overviewQuery = useQuery({
    queryKey: ["network-traffic-overview", common],
    queryFn: () => networkTrafficApi.overview(common),
    placeholderData: keepPreviousData,
    refetchInterval: pollInterval,
    refetchIntervalInBackground: false,
  });

  const seriesQuery = useQuery({
    queryKey: ["network-traffic-series", common],
    queryFn: () => networkTrafficApi.series(common),
    placeholderData: keepPreviousData,
    refetchInterval: pollInterval,
    refetchIntervalInBackground: false,
  });

  const flowsQuery = useQuery({
    queryKey: ["network-traffic-flows", common, groupBy],
    queryFn: () => networkTrafficApi.flows({ ...common, groupBy, limit: 50 }),
    placeholderData: keepPreviousData,
    refetchInterval: pollInterval,
    refetchIntervalInBackground: false,
  });

  const overview = overviewQuery.data;
  const series = seriesQuery.data;
  const flows = flowsQuery.data;
  const effectiveSource = overview?.sourceMode ?? series?.sourceMode ?? (sourceMode === "agent" || serverId ? "agent" : "ebpf");
  const scopeText = selectedNode
    ? `${selectedNode.name}${iface ? ` · ${iface}` : ""}`
    : iface
      ? iface
      : effectiveSource === "agent"
        ? t("networkTraffic.scope.allAgent")
        : t("networkTraffic.scope.allEbpf");
  const sourceText = effectiveSource === "agent" ? t("networkTraffic.scope.agent") : t("networkTraffic.scope.ebpf");
  const firstError = overviewQuery.error ?? seriesQuery.error ?? flowsQuery.error ?? statusQuery.error;
  const refreshing = overviewQuery.isFetching || seriesQuery.isFetching || flowsQuery.isFetching;

  const handleRefresh = () => {
    const nextPort = portDraft.trim();
    const nextService = serviceDraft.trim();
    if (nextPort !== port || nextService !== serviceName) {
      setPort(nextPort);
      setServiceName(nextService);
      return;
    }
    void Promise.all([statusQuery.refetch(), overviewQuery.refetch(), seriesQuery.refetch(), flowsQuery.refetch()]);
  };

  return (
    <div className="nt-root">
      <div className="live-obs-toolbar">
        <div className="live-obs-pills" role="group" aria-label={t("networkTraffic.filter.window")}>
          {WINDOWS.map((w) => (
            <button key={w} type="button" className="live-obs-pill" aria-pressed={windowVal === w} onClick={() => setWindowVal(w)}>
              {w}
            </button>
          ))}
        </div>

        <Select className="live-obs-select" aria-label={t("networkTraffic.scope.source")} value={sourceMode} onChange={(e) => setSourceMode(e.target.value as SourceMode)}>
          <option value="auto">{t("networkTraffic.scope.auto")}</option>
          <option value="ebpf">{t("networkTraffic.scope.ebpf")}</option>
          <option value="agent">{t("networkTraffic.scope.agent")}</option>
        </Select>

        <Select
          className="live-obs-select"
          aria-label={t("networkTraffic.scope.node")}
          value={serverId}
          onChange={(e) => {
            setServerId(e.target.value);
            setIface("");
          }}
        >
          <option value="">{t("networkTraffic.scope.allNodes")}</option>
          {nodes.map((n) => (
            <option key={n.id} value={n.id}>{n.name}</option>
          ))}
        </Select>

        <Select className="live-obs-select" aria-label={t("networkTraffic.scope.iface")} value={iface} onChange={(e) => setIface(e.target.value)}>
          <option value="">{t("networkTraffic.scope.allIfaces")}</option>
          {ifaceOptions.map((name) => (
            <option key={name} value={name}>{name}</option>
          ))}
        </Select>

        <Select className="live-obs-select" value={direction} aria-label={t("networkTraffic.filter.direction")} onChange={(e) => setDirection(e.target.value)}>
          <option value="">{t("networkTraffic.filter.dirAll")}</option>
          <option value="inbound">{t("networkTraffic.filter.dirInbound")}</option>
          <option value="outbound">{t("networkTraffic.filter.dirOutbound")}</option>
        </Select>

        <Select className="live-obs-select" value={protocol} aria-label={t("networkTraffic.filter.protocol")} onChange={(e) => setProtocol(e.target.value)}>
          <option value="">{t("networkTraffic.filter.protoAll")}</option>
          <option value="TCP">TCP</option>
          <option value="UDP">UDP</option>
        </Select>

        <Input
          className="live-obs-input nt-port-input"
          value={portDraft}
          onChange={(e) => setPortDraft(e.target.value)}
          onKeyDown={(e) => { if (e.key === "Enter") setPort(portDraft.trim()); }}
          placeholder={t("networkTraffic.filter.portPlaceholder")}
        />
        <Input
          className="live-obs-input nt-port-input"
          value={serviceDraft}
          onChange={(e) => setServiceDraft(e.target.value)}
          onKeyDown={(e) => { if (e.key === "Enter") setServiceName(serviceDraft.trim()); }}
          placeholder={t("networkTraffic.scope.servicePlaceholder")}
        />

        <Button size="small" busy={refreshing} onClick={handleRefresh}>
          <RefreshCw size={14} aria-hidden="true" />
          {t("networkTraffic.filter.refresh")}
        </Button>
        <Button size="small" onClick={() => setAutoRefresh((v) => !v)}>
          {autoRefresh ? <Pause size={14} aria-hidden="true" /> : <Play size={14} aria-hidden="true" />}
          {autoRefresh ? t("networkTraffic.filter.autoOn") : t("networkTraffic.filter.autoOff")}
        </Button>
      </div>

      <p className="nt-scope-caption" role="status">
        {t("networkTraffic.scope.caption", { scope: scopeText, source: sourceText })}
      </p>

      {firstError ? <p className="nt-banner nt-banner--error" role="alert">{errorMessage(firstError)}</p> : null}
      {overview && !overview.available ? (
        <p className="nt-banner nt-banner--warn" role="status">
          {t("networkTraffic.banner.unavailable")}
        </p>
      ) : null}

      <div className="nt-kpi-grid">
        <div className="nt-kpi">
          <span className="nt-kpi__label">{t("networkTraffic.kpi.bytesIn")}</span>
          <strong className="nt-kpi__val">{formatBps(overview?.bytesInPerSec ?? 0)}</strong>
          <span className="nt-kpi__sub">{t("networkTraffic.kpi.totalWindow", { value: formatBytes(overview?.totalBytesIn ?? 0) })}</span>
        </div>
        <div className="nt-kpi nt-kpi--ok">
          <span className="nt-kpi__label">{t("networkTraffic.kpi.bytesOut")}</span>
          <strong className="nt-kpi__val">{formatBps(overview?.bytesOutPerSec ?? 0)}</strong>
          <span className="nt-kpi__sub">{t("networkTraffic.kpi.totalWindow", { value: formatBytes(overview?.totalBytesOut ?? 0) })}</span>
        </div>
        <div className="nt-kpi">
          <span className="nt-kpi__label">{t("networkTraffic.kpi.activeFlows")}</span>
          <strong className="nt-kpi__val">{overview?.activeFlows ?? 0}</strong>
          <span className="nt-kpi__sub">{t("networkTraffic.kpi.l4l7Mix", { l4: formatPct(overview?.l4Share ?? 0), l7: formatPct(overview?.l7Share ?? 0) })}</span>
        </div>
        <div className={`nt-kpi ${(overview?.l7ErrorRate ?? 0) >= 0.05 ? "nt-kpi--err" : (overview?.l7ErrorRate ?? 0) >= 0.01 ? "nt-kpi--warn" : "nt-kpi--ok"}`}>
          <span className="nt-kpi__label">{t("networkTraffic.kpi.l7Health")}</span>
          <strong className="nt-kpi__val">{(overview?.l7Rps ?? 0).toFixed(1)} req/s</strong>
          <span className="nt-kpi__sub">{t("networkTraffic.kpi.l7Sub", { err: formatPct(overview?.l7ErrorRate ?? 0), p95: formatMs(overview?.l7P95Ms ?? 0) })}</span>
        </div>
      </div>

      <NetworkTrafficChart
        points={series?.points ?? []}
        stepSeconds={series?.stepSeconds ?? 15}
        resetKey={`${windowVal}-${effectiveSource}-${serverId}-${iface}-${direction}-${protocol}-${port}-${serviceName}`}
      />

      <NetworkTrafficFlowsTable groupBy={groupBy} onGroupByChange={setGroupBy} items={flows?.items ?? []} />
    </div>
  );
}
