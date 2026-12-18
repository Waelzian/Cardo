import { Pause, Play, RefreshCw, Trash2 } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { errorMessage, observerLiveApi, type LiveLogEntry, type LiveLogSource } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { LiveLogDetailModal } from "./LiveLogDetailModal";

const MAX_LOG_BUFFER = 500;
type LogFacet = "all" | "5xx" | "4xx" | "deny";

const SOURCES: readonly { key: LiveLogSource; labelKey: "liveObserve.logs.all" | "liveObserve.logs.gateway" | "liveObserve.logs.stream" | "liveObserve.logs.container" }[] = [
  { key: "all", labelKey: "liveObserve.logs.all" },
  { key: "gateway_log", labelKey: "liveObserve.logs.gateway" },
  { key: "gateway_stream", labelKey: "liveObserve.logs.stream" },
  { key: "container", labelKey: "liveObserve.logs.container" },
];

const FACETS: readonly { key: LogFacet; labelKey: "liveObserve.logs.facet.all" | "liveObserve.logs.facet.5xx" | "liveObserve.logs.facet.4xx" | "liveObserve.logs.facet.deny" }[] = [
  { key: "all", labelKey: "liveObserve.logs.facet.all" },
  { key: "5xx", labelKey: "liveObserve.logs.facet.5xx" },
  { key: "4xx", labelKey: "liveObserve.logs.facet.4xx" },
  { key: "deny", labelKey: "liveObserve.logs.facet.deny" },
];

export function LiveLogsPane({
  initialQuery = "",
  onOpenTrace,
}: {
  initialQuery?: string;
  onOpenTrace?: (traceId: string) => void;
}) {
  const { t } = useI18n();
  const [source, setSource] = useState<LiveLogSource>("all");
  const [facet, setFacet] = useState<LogFacet>("all");
  const [minutes, setMinutes] = useState(60);
  const [draft, setDraft] = useState(initialQuery);
  const [query, setQuery] = useState(initialQuery);
  const [live, setLive] = useState(true);
  const [loading, setLoading] = useState(false);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [rows, setRows] = useState<LiveLogEntry[]>([]);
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

  async function loadRecent() {
    setLoading(true);
    setLoadError(null);
    try {
      const res = await observerLiveApi.queryLogs({ source, q: query || undefined, minutes, limit: 150 });
      setRows((res.items ?? []).slice(0, MAX_LOG_BUFFER));
      if (res.error) setLoadError(res.error);
    } catch (err) {
      setLoadError(errorMessage(err));
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void loadRecent();
  }, [source, query, minutes]);

  useEffect(() => {
    if (!live || hidden) return;
    const url = observerLiveApi.tailLogsUrl({ source, q: query || undefined });
    const es = new EventSource(url, { withCredentials: true });
    es.addEventListener("log", (evt) => {
      try {
        const entry = JSON.parse((evt as MessageEvent<string>).data) as LiveLogEntry;
        setRows((prev) => [entry, ...prev].slice(0, MAX_LOG_BUFFER));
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
  }, [source, query, live, hidden]);

  const filteredRows = useMemo(() => rows.filter((row) => matchesFacet(row, facet)), [rows, facet]);

  return (
    <div>
      <div className="live-obs-toolbar">
        <div className="live-obs-pills" role="group">
          {SOURCES.map((item) => (
            <button key={item.key} type="button" className="live-obs-pill"
              aria-pressed={source === item.key} onClick={() => setSource(item.key)}>
              {t(item.labelKey)}
            </button>
          ))}
        </div>

        <select className="live-obs-select" aria-label={t("liveObserve.logs.window")}
          value={minutes} onChange={(e) => setMinutes(Number(e.target.value))}>
          <option value={15}>15m</option>
          <option value={60}>1h</option>
          <option value={360}>6h</option>
          <option value={1440}>24h</option>
        </select>

        <input className="live-obs-input" value={draft} onChange={(e) => setDraft(e.target.value)}
          onKeyDown={(e) => { if (e.key === "Enter") setQuery(draft.trim()); }}
          placeholder={t("liveObserve.logs.searchPlaceholder")} />

        <Button size="small" onClick={() => setQuery(draft.trim())} disabled={loading}>
          <RefreshCw size={14} aria-hidden="true" />
          {t("liveObserve.logs.refresh")}
        </Button>
        <Button size="small" onClick={() => setLive((v) => !v)}>
          {live ? <Pause size={14} aria-hidden="true" /> : <Play size={14} aria-hidden="true" />}
          {live ? t("liveObserve.logs.togglePause") : t("liveObserve.logs.toggleLive")}
        </Button>
        <Button size="small" onClick={() => setRows([])}>
          <Trash2 size={14} aria-hidden="true" />
          {t("liveObserve.logs.clear")}
        </Button>
      </div>

      <div className="live-obs-subbar">
        <div className="live-obs-pills" role="group">
          {FACETS.map((item) => (
            <button key={item.key} type="button" className="live-obs-pill"
              aria-pressed={facet === item.key} onClick={() => setFacet(item.key)}>
              {t(item.labelKey)}
            </button>
          ))}
        </div>
        <span className="live-obs-meta">
          <i className={`live-obs-live-dot${live && !hidden ? " live-obs-live-dot--on" : ""}`} aria-hidden="true" />
          {live && !hidden ? t("liveObserve.logs.streaming") : t("liveObserve.logs.paused")} ·{" "}
          {t("liveObserve.logs.count", { count: filteredRows.length })}
        </span>
      </div>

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
          <div className="live-log-empty">
            {loadError ? t("common.loadFailed") : t("liveObserve.logs.empty")}
          </div>
        ) : (
          filteredRows.map((row, idx) => {
            const ts = formatTs(row._time ?? (row.occurred_at as string | undefined));
            const src = String(row.source ?? "unknown");
            const sev = resolveSeverity(row);
            const target = String(row.container_name ?? row.gateway_id ?? row.server_id ?? "—");
            const msg = String(row.message ?? row._msg ?? row.path ?? row.request_path ?? "");
            const rowTone = sev.cls === "live-log-badge--err"
              ? "live-log-row--err"
              : sev.cls === "live-log-badge--warn"
                ? "live-log-row--warn"
                : "";
            return (
              <div key={`${ts}-${idx}`} className={`live-log-row live-log-row--clickable ${rowTone}`}
                role="button" tabIndex={0} onClick={() => setSelected(row)}
                onKeyDown={(e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); setSelected(row); } }}>
                <span className="live-log-time">{ts}</span>
                <span className="live-log-badge">{src}</span>
                <span className={`live-log-badge ${sev.cls}`}>{sev.text}</span>
                <span className="live-log-target" title={target}>{target}</span>
                <span className="live-log-msg">{msg}</span>
              </div>
            );
          })
        )}
      </div>

      {selected ? (
        <LiveLogDetailModal entry={selected} onClose={() => setSelected(null)}
          onFilterIp={(ip) => { setDraft(ip); setQuery(ip); }}
          onOpenTrace={onOpenTrace} />
      ) : null}
    </div>
  );
}

function matchesFacet(row: LiveLogEntry, facet: LogFacet): boolean {
  if (facet === "all") return true;
  const status = Number(row.status);
  if (facet === "5xx") return Number.isFinite(status) && status >= 500 && status < 600;
  if (facet === "4xx") return Number.isFinite(status) && status >= 400 && status < 500;
  return String(row.result ?? "").toLowerCase() === "deny" || status === 401 || status === 403;
}

function formatTs(raw?: string): string {
  if (!raw) return "—";
  const d = new Date(raw);
  return Number.isNaN(d.getTime()) ? raw : d.toLocaleTimeString([], { hour12: false, fractionalSecondDigits: 2 });
}

function resolveSeverity(row: LiveLogEntry): { text: string; cls: string } {
  const statusNum = Number(row.status);
  if (Number.isFinite(statusNum) && statusNum > 0) {
    return {
      text: `${statusNum}`,
      cls: statusNum >= 500 ? "live-log-badge--err" : statusNum >= 400 ? "live-log-badge--warn" : "",
    };
  }
  const lvl = String(row.level ?? "info").toLowerCase();
  if (lvl === "error" || lvl === "fatal") return { text: lvl, cls: "live-log-badge--err" };
  if (lvl === "warn" || lvl === "warning") return { text: lvl, cls: "live-log-badge--warn" };
  return { text: lvl, cls: "" };
}
