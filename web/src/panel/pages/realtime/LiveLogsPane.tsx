import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useEffect, useMemo, useRef, useState } from "react";
import { errorMessage, observerLiveApi, type LiveLogEntry, type LiveLogSource } from "@/panel/api";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { LiveLogDetailModal } from "./LiveLogDetailModal";
import {
  MAX_LOG_BUFFER,
  formatTs,
  resolveSeverity,
  type LogFacet,
  type SeqLogEntry,
} from "./liveLogsHelpers";
import { LiveLogsHistogram } from "./LiveLogsHistogram";
import { LiveLogsToolbar } from "./LiveLogsToolbar";

export function LiveLogsPane({
  initialQuery = "",
  onOpenTrace,
}: {
  initialQuery?: string;
  onOpenTrace?: (traceId: string) => void;
}) {
  const { t } = useI18n();
  const seqRef = useRef(1);
  const [source, setSource] = useState<LiveLogSource>("all");
  const [facet, setFacet] = useState<LogFacet>("all");
  const [minutes, setMinutes] = useState(60);
  const [draft, setDraft] = useState(initialQuery);
  const [query, setQuery] = useState(initialQuery);
  const [gatewayDraft, setGatewayDraft] = useState("");
  const [clientIpDraft, setClientIpDraft] = useState("");
  const [traceIdDraft, setTraceIdDraft] = useState("");
  const [applied, setApplied] = useState({ gatewayId: "", clientIp: "", traceId: "" });
  const [live, setLive] = useState(true);
  const [loading, setLoading] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [rows, setRows] = useState<SeqLogEntry[]>([]);
  const [selected, setSelected] = useState<LiveLogEntry | null>(null);
  const [hidden, setHidden] = useState(() => document.hidden);

  useEffect(() => {
    if (!initialQuery) return;
    setDraft(initialQuery);
    setQuery(initialQuery);
  }, [initialQuery]);

  useEffect(() => {
    const onVisibility = () => setHidden(document.hidden);
    document.addEventListener("visibilitychange", onVisibility);
    return () => document.removeEventListener("visibilitychange", onVisibility);
  }, []);

  const statusClass = facet === "2xx" || facet === "4xx" || facet === "5xx" ? facet : undefined;
  const filterParams = useMemo(
    () => ({
      source,
      q: query || undefined,
      gatewayId: applied.gatewayId || undefined,
      clientIp: applied.clientIp || undefined,
      traceId: applied.traceId || undefined,
      statusClass,
    }),
    [applied.clientIp, applied.gatewayId, applied.traceId, query, source, statusClass],
  );

  const histogram = useQuery({
    queryKey: ["observer-logs-histogram", filterParams, minutes],
    queryFn: () => observerLiveApi.logsHistogram({ ...filterParams, minutes }),
    placeholderData: keepPreviousData,
    refetchInterval: live && !hidden ? 15_000 : false,
    refetchIntervalInBackground: false,
  });

  const applyFilters = () => {
    setQuery(draft.trim());
    setApplied({
      gatewayId: gatewayDraft.trim(),
      clientIp: clientIpDraft.trim(),
      traceId: traceIdDraft.trim(),
    });
  };

  async function loadRecent() {
    setLoading(true);
    setLoadError(null);
    try {
      const res = await observerLiveApi.queryLogs({ ...filterParams, minutes, limit: 150 });
      const stamped = (res.items ?? []).slice(0, MAX_LOG_BUFFER).map((item) => ({
        ...item,
        _seq: seqRef.current++,
      }));
      setRows(stamped);
      if (res.error) setLoadError(res.error);
    } catch (err) {
      setLoadError(errorMessage(err));
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void loadRecent();
  }, [filterParams, minutes]);

  useEffect(() => {
    if (!live || hidden) return;
    const es = new EventSource(observerLiveApi.tailLogsUrl(filterParams), { withCredentials: true });
    es.addEventListener("log", (evt) => {
      try {
        const entry = JSON.parse((evt as MessageEvent<string>).data) as LiveLogEntry;
        const stamped: SeqLogEntry = { ...entry, _seq: seqRef.current++ };
        setRows((prev) => [stamped, ...prev].slice(0, MAX_LOG_BUFFER));
        setLoadError(null);
      } catch {
        // 忽略非 JSON 行。
      }
    });
    es.addEventListener("error", (evt) => {
      const raw = (evt as MessageEvent<string>).data;
      if (!raw) return;
      try {
        const parsed = JSON.parse(raw) as { code?: string; status?: number; message?: string };
        setLoadError(parsed.message ?? parsed.code ?? `upstream_${parsed.status ?? "error"}`);
      } catch {
        setLoadError(String(raw));
      }
    });
    return () => es.close();
  }, [filterParams, live, hidden]);

  const filteredRows = useMemo(
    () => (facet === "deny" ? rows.filter((r) => String(r.result ?? "").toLowerCase() === "deny" || Number(r.status) === 401 || Number(r.status) === 403) : rows),
    [rows, facet],
  );

  const sourceLabel = (raw: string) => {
    if (raw === "gateway_log") return t("liveObserve.logs.gateway");
    if (raw === "gateway_stream") return t("liveObserve.logs.stream");
    if (raw === "container") return t("liveObserve.logs.container");
    return raw;
  };

  return (
    <div>
      <LiveLogsToolbar
        source={source}
        onSourceChange={setSource}
        minutes={minutes}
        onMinutesChange={setMinutes}
        draft={draft}
        onDraftChange={setDraft}
        gatewayDraft={gatewayDraft}
        onGatewayDraftChange={setGatewayDraft}
        clientIpDraft={clientIpDraft}
        onClientIpDraftChange={setClientIpDraft}
        traceIdDraft={traceIdDraft}
        onTraceIdDraftChange={setTraceIdDraft}
        facet={facet}
        onFacetChange={setFacet}
        loading={loading}
        live={live}
        hidden={hidden}
        count={filteredRows.length}
        onApply={applyFilters}
        onToggleLive={() => setLive((v) => !v)}
        onClear={() => setRows([])}
      />

      <LiveLogsHistogram
        buckets={histogram.data?.buckets ?? []}
        resetKey={`${source}-${minutes}-${statusClass ?? "all"}-${query}-${applied.gatewayId}-${applied.clientIp}-${applied.traceId}`}
      />

      {loadError ? <p className="live-obs-error" role="alert">{t("common.loadFailed")} · {loadError}</p> : null}

      <div className="live-logs-box">
        <div className="live-logs-head" aria-hidden="true">
          <span>{t("liveObserve.logs.col.time")}</span>
          <span>{t("liveObserve.logs.col.source")}</span>
          <span>{t("liveObserve.logs.col.status")}</span>
          <span>{t("liveObserve.logs.col.target")}</span>
          <span>{t("liveObserve.logs.col.message")}</span>
        </div>
        {filteredRows.length === 0 ? (
          <div className="live-log-empty">{loadError ? t("common.loadFailed") : t("liveObserve.logs.empty")}</div>
        ) : (
          filteredRows.map((row) => {
            const ts = formatTs(row._time ?? (row.occurred_at as string | undefined));
            const src = String(row.source ?? "unknown");
            const sev = resolveSeverity(row);
            const target = String(row.container_name ?? row.gateway_id ?? row.server_id ?? "—");
            const msg = String(row.message ?? row._msg ?? row.path ?? row.request_path ?? "");
            const rowTone = sev.cls === "live-log-badge--err" ? "live-log-row--err" : sev.cls === "live-log-badge--warn" ? "live-log-row--warn" : "";
            return (
              <div key={row._seq} className={`live-log-row live-log-row--clickable ${rowTone}`}
                role="button" tabIndex={0} onClick={() => setSelected(row)}
                onKeyDown={(e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); setSelected(row); } }}>
                <span className="live-log-time">{ts}</span>
                <span className="live-log-badge">{sourceLabel(src)}</span>
                <span className={`live-log-badge ${sev.cls}`}>{sev.text}</span>
                <span className="live-log-target" title={target}>{target}</span>
                <span className="live-log-msg">{msg}</span>
              </div>
            );
          })
        )}
      </div>

      {selected ? (
        <LiveLogDetailModal
          entry={selected}
          onClose={() => setSelected(null)}
          onFilterIp={(ip) => {
            setClientIpDraft(ip);
            setApplied((cur) => ({ ...cur, clientIp: ip }));
          }}
          onOpenTrace={onOpenTrace}
        />
      ) : null}
    </div>
  );
}
