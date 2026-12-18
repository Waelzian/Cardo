import { useQuery } from "@tanstack/react-query";
import { ChevronDown, ChevronRight, RefreshCw } from "lucide-react";
import { useEffect, useState } from "react";
import { errorMessage, observerLiveApi, type JaegerSpan, type JaegerTrace } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function TraceExplorerPane({ initialTraceId = "" }: { initialTraceId?: string }) {
  const { t } = useI18n();
  const [service, setService] = useState("");
  const [lookback, setLookback] = useState("1h");
  const [traceFilter, setTraceFilter] = useState(initialTraceId);
  const [expandedId, setExpandedId] = useState<string | null>(initialTraceId || null);

  useEffect(() => {
    if (!initialTraceId) return;
    setTraceFilter(initialTraceId);
    setExpandedId(initialTraceId);
  }, [initialTraceId]);

  const servicesQuery = useQuery({
    queryKey: ["observer-trace-services"],
    queryFn: observerLiveApi.traceServices,
    staleTime: 30_000,
  });

  const services = servicesQuery.data?.data ?? [];

  useEffect(() => {
    if (!service && services.length > 0) {
      setService(services[0]);
    }
  }, [service, services]);

  const tracesQuery = useQuery({
    queryKey: ["observer-traces", service, lookback],
    queryFn: () => observerLiveApi.listTraces({ service: service || undefined, limit: 25, lookback }),
    enabled: Boolean(service) || services.length === 0,
    refetchInterval: 15_000,
  });

  const rawTraces = tracesQuery.data?.data ?? [];
  const filterNorm = traceFilter.trim().toLowerCase();
  const traces = filterNorm
    ? rawTraces.filter((item) => item.traceID.toLowerCase().includes(filterNorm))
    : rawTraces;

  return (
    <div>
      <div className="live-obs-toolbar">
        <label>
          {t("liveObserve.traces.service")}{" "}
          <select className="live-obs-select" value={service} onChange={(e) => setService(e.target.value)}>
            {services.length === 0 ? <option value="">—</option> : null}
            {services.map((s) => (
              <option key={s} value={s}>{s}</option>
            ))}
          </select>
        </label>

        <label>
          {t("liveObserve.traces.lookback")}{" "}
          <select className="live-obs-select" value={lookback} onChange={(e) => setLookback(e.target.value)}>
            <option value="15m">15m</option>
            <option value="1h">1h</option>
            <option value="6h">6h</option>
            <option value="24h">24h</option>
          </select>
        </label>

        <input
          className="live-obs-input"
          value={traceFilter}
          onChange={(e) => setTraceFilter(e.target.value)}
          placeholder={t("liveObserve.traces.filterPlaceholder")}
        />

        <Button size="small" onClick={() => { void tracesQuery.refetch(); }}>
          <RefreshCw size={14} aria-hidden="true" />
          {t("liveObserve.traces.refresh")}
        </Button>
      </div>

      {servicesQuery.isError || tracesQuery.isError ? (
        <p className="live-obs-error" role="alert">
          {t("common.loadFailed")} · {errorMessage(
            (servicesQuery.error ?? tracesQuery.error) as Error,
          )}
        </p>
      ) : null}

      <div className="trace-list">
        {traces.length === 0 ? (
          <div className="trace-card">
            <div className="trace-card-head">
              {servicesQuery.isError || tracesQuery.isError
                ? t("common.loadFailed")
                : t("liveObserve.traces.empty")}
            </div>
          </div>
        ) : (
          traces.map((trace) => {
            const open = expandedId === trace.traceID;
            const summary = summarizeTrace(trace);
            return (
              <div className="trace-card" key={trace.traceID}>
                <button
                  type="button"
                  className="trace-card-head"
                  onClick={() => setExpandedId(open ? null : trace.traceID)}
                >
                  <span className="trace-card-head__main">
                    {open ? <ChevronDown size={14} /> : <ChevronRight size={14} />}
                    <strong>{summary.rootName}</strong>
                    <span className="live-log-time">({trace.traceID.slice(0, 12)})</span>
                  </span>
                  <span className="trace-card-head__meta">
                    {summary.hasError ? <span className="live-log-badge live-log-badge--err">{t("liveObserve.traces.errorTag")}</span> : null}
                    <span className="live-log-badge">{t("liveObserve.traces.spans", { count: trace.spans.length })}</span>
                    <span className="live-log-time">{summary.durationMs} ms</span>
                  </span>
                </button>

                {open ? <Waterfall spans={trace.spans} processes={trace.processes} durationMs={summary.durationMs} /> : null}
              </div>
            );
          })
        )}
      </div>
    </div>
  );
}

function Waterfall({
  spans,
  processes,
  durationMs,
}: {
  spans: JaegerSpan[];
  processes?: Record<string, { serviceName: string }>;
  durationMs: string;
}) {
  const ordered = [...spans].sort((a, b) => a.startTime - b.startTime);
  const minStart = ordered[0]?.startTime ?? 0;
  const maxEnd = ordered.reduce((acc, s) => Math.max(acc, s.startTime + s.duration), minStart + 1);
  const totalUs = Math.max(1, maxEnd - minStart);
  const totalMsNum = Number(durationMs) || 0;

  return (
    <div className="trace-waterfall">
      <div className="trace-ruler" aria-hidden="true">
        <span>Span</span>
        <div className="trace-ruler__ticks">
          <span>0ms</span>
          <span>{(totalMsNum * 0.25).toFixed(1)}ms</span>
          <span>{(totalMsNum * 0.5).toFixed(1)}ms</span>
          <span>{(totalMsNum * 0.75).toFixed(1)}ms</span>
          <span>{durationMs}ms</span>
        </div>
        <span style={{ textAlign: "end" }}>Duration</span>
      </div>
      {ordered.map((span) => {
        const offsetMs = ((span.startTime - minStart) / 1000).toFixed(2);
        const spanMs = (span.duration / 1000).toFixed(2);
        const leftPct = ((span.startTime - minStart) / totalUs) * 100;
        const widthPct = Math.max(0.6, (span.duration / totalUs) * 100);
        const svc = (span.processID && processes?.[span.processID]?.serviceName) || "";
        const err = hasSpanError(span);
        const tip = `${svc ? `[${svc}] ` : ""}${span.operationName} · +${offsetMs} ms · ${spanMs} ms${err ? " · ERROR" : ""}`;
        return (
          <div className="trace-span-row" key={span.spanID} title={tip}>
            <span className="trace-span-name">
              {svc ? `[${svc}] ` : ""}{span.operationName}
            </span>
            <div className="trace-span-track">
              <div
                className={`trace-span-bar ${err ? "trace-span-bar--err" : ""}`}
                style={{ left: `${leftPct}%`, width: `${Math.min(100 - leftPct, widthPct)}%` }}
              />
            </div>
            <span className="trace-span-dur">{(span.duration / 1000).toFixed(1)} ms</span>
          </div>
        );
      })}
    </div>
  );
}

function summarizeTrace(trace: JaegerTrace) {
  const ordered = [...trace.spans].sort((a, b) => a.startTime - b.startTime);
  const minStart = ordered[0]?.startTime ?? 0;
  const maxEnd = ordered.reduce((acc, s) => Math.max(acc, s.startTime + s.duration), minStart);
  return {
    rootName: ordered[0]?.operationName ?? trace.traceID,
    durationMs: ((maxEnd - minStart) / 1000).toFixed(1),
    hasError: ordered.some(hasSpanError),
  };
}

function hasSpanError(span: JaegerSpan): boolean {
  return (span.tags ?? []).some(
    (tag) => (tag.key === "error" && (tag.value === true || tag.value === "true"))
      || (tag.key === "otel.status_code" && tag.value === "ERROR"),
  );
}
