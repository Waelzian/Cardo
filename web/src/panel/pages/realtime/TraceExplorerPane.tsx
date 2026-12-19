import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { ChevronDown, ChevronRight, RefreshCw } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { errorMessage, observerLiveApi, type JaegerSpan, type JaegerTrace } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { TraceSpanDrawer } from "./TraceSpanDrawer";

const HEX_TRACE_RE = /^[0-9a-fA-F]{16,32}$/;

export function TraceExplorerPane({ initialTraceId = "" }: { initialTraceId?: string }) {
  const { t } = useI18n();
  const [service, setService] = useState("");
  const [lookback, setLookback] = useState("1h");
  const [operation, setOperation] = useState("");
  const [minDuration, setMinDuration] = useState("");
  const [errorOnly, setErrorOnly] = useState(false);
  const [traceFilter, setTraceFilter] = useState(initialTraceId);
  const [expandedId, setExpandedId] = useState<string | null>(initialTraceId || null);
  const [selectedSpan, setSelectedSpan] = useState<{ span: JaegerSpan; serviceName?: string } | null>(null);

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
    if (!service && services.length > 0) setService(services[0]);
  }, [service, services]);

  const trimmedFilter = traceFilter.trim();
  const directTraceId = HEX_TRACE_RE.test(trimmedFilter) ? trimmedFilter : "";

  const directQuery = useQuery({
    queryKey: ["observer-trace-direct", directTraceId],
    queryFn: () => observerLiveApi.getTrace(directTraceId),
    enabled: Boolean(directTraceId),
  });

  const tracesQuery = useQuery({
    queryKey: ["observer-traces", service, lookback, operation, minDuration, errorOnly],
    queryFn: () =>
      observerLiveApi.listTraces({
        service: service || undefined,
        operation: operation.trim() || undefined,
        minDurationMs: Number(minDuration) > 0 ? Number(minDuration) : undefined,
        errorOnly: errorOnly || undefined,
        limit: 25,
        lookback,
      }),
    enabled: !directTraceId && (Boolean(service) || services.length === 0),
    placeholderData: keepPreviousData,
    refetchInterval: 15_000,
    refetchIntervalInBackground: false,
  });

  const activeError = directTraceId ? directQuery.error : (servicesQuery.error ?? tracesQuery.error);
  const rawTraces = directTraceId ? (directQuery.data?.data ?? []) : (tracesQuery.data?.data ?? []);
  const filterNorm = trimmedFilter.toLowerCase();
  const traces = directTraceId || !filterNorm
    ? rawTraces
    : rawTraces.filter((item) => item.traceID.toLowerCase().includes(filterNorm));

  return (
    <div>
      <div className="live-obs-toolbar">
        <label className="live-obs-field">
          {t("liveObserve.traces.service")}
          <Select className="live-obs-select" value={service} onChange={(e) => setService(e.target.value)}>
            {services.length === 0 ? <option value="">—</option> : null}
            {services.map((s) => <option key={s} value={s}>{s}</option>)}
          </Select>
        </label>
        <label className="live-obs-field">
          {t("liveObserve.traces.lookback")}
          <Select className="live-obs-select" value={lookback} onChange={(e) => setLookback(e.target.value)}>
            <option value="15m">15m</option>
            <option value="1h">1h</option>
            <option value="6h">6h</option>
            <option value="24h">24h</option>
          </Select>
        </label>
        <Input className="live-obs-input" style={{ maxWidth: 160, minWidth: 120 }} value={operation} onChange={(e) => setOperation(e.target.value)} placeholder={t("liveObserve.traces.operationPlaceholder")} />
        <Input className="live-obs-input" style={{ maxWidth: 120, minWidth: 96 }} type="number" min={0} value={minDuration} onChange={(e) => setMinDuration(e.target.value)} placeholder={t("liveObserve.traces.minDuration")} />
        <button type="button" className="live-obs-pill" aria-pressed={errorOnly} onClick={() => setErrorOnly((v) => !v)}>
          {t("liveObserve.traces.errorOnly")}
        </button>
        <Input className="live-obs-input" value={traceFilter} onChange={(e) => setTraceFilter(e.target.value)} placeholder={t("liveObserve.traces.filterPlaceholder")} />
        <Button size="small" onClick={() => { void (directTraceId ? directQuery.refetch() : tracesQuery.refetch()); }}>
          <RefreshCw size={14} aria-hidden="true" />
          {t("liveObserve.traces.refresh")}
        </Button>
      </div>

      {activeError ? (
        <p className="live-obs-error" role="alert">{t("common.loadFailed")} · {errorMessage(activeError as Error)}</p>
      ) : null}

      <div className="trace-list">
        {traces.length === 0 ? (
          <div className="trace-card">
            <div className="trace-card-head">{activeError ? t("common.loadFailed") : t("liveObserve.traces.empty")}</div>
          </div>
        ) : (
          traces.map((trace) => {
            const open = expandedId === trace.traceID;
            const summary = summarizeTrace(trace);
            return (
              <div className="trace-card" key={trace.traceID}>
                <button type="button" className="trace-card-head" onClick={() => setExpandedId(open ? null : trace.traceID)}>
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
                {open ? (
                  <Waterfall
                    spans={trace.spans}
                    processes={trace.processes}
                    durationMs={summary.durationMs}
                    onSelectSpan={(span, serviceName) => setSelectedSpan({ span, serviceName })}
                  />
                ) : null}
              </div>
            );
          })
        )}
      </div>

      {selectedSpan ? (
        <TraceSpanDrawer span={selectedSpan.span} serviceName={selectedSpan.serviceName} onClose={() => setSelectedSpan(null)} />
      ) : null}
    </div>
  );
}

function Waterfall({
  spans,
  processes,
  durationMs,
  onSelectSpan,
}: {
  spans: JaegerSpan[];
  processes?: Record<string, { serviceName: string }>;
  durationMs: string;
  onSelectSpan: (span: JaegerSpan, serviceName?: string) => void;
}) {
  const { t } = useI18n();
  const ordered = useMemo(() => orderSpansTree(spans), [spans]);
  const minStart = ordered[0]?.span.startTime ?? 0;
  const maxEnd = ordered.reduce((acc, item) => Math.max(acc, item.span.startTime + item.span.duration), minStart + 1);
  const totalUs = Math.max(1, maxEnd - minStart);
  const totalMsNum = Number(durationMs) || 0;

  return (
    <div className="trace-waterfall">
      <div className="trace-ruler" aria-hidden="true">
        <span>{t("liveObserve.traces.colSpan")}</span>
        <div className="trace-ruler__ticks">
          <span>0ms</span>
          <span>{(totalMsNum * 0.25).toFixed(1)}ms</span>
          <span>{(totalMsNum * 0.5).toFixed(1)}ms</span>
          <span>{(totalMsNum * 0.75).toFixed(1)}ms</span>
          <span>{durationMs}ms</span>
        </div>
        <span style={{ textAlign: "end" }}>{t("liveObserve.traces.colDuration")}</span>
      </div>
      {ordered.map(({ span, depth }) => {
        const leftPct = ((span.startTime - minStart) / totalUs) * 100;
        const widthPct = Math.max(0.6, (span.duration / totalUs) * 100);
        const svc = (span.processID && processes?.[span.processID]?.serviceName) || "";
        const err = hasSpanError(span);
        return (
          <div
            className="trace-span-row live-log-row--clickable"
            key={span.spanID}
            role="button"
            tabIndex={0}
            onClick={() => onSelectSpan(span, svc || undefined)}
            onKeyDown={(e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); onSelectSpan(span, svc || undefined); } }}
          >
            <span className="trace-span-name" style={{ paddingInlineStart: `${Math.min(depth, 6) * 12}px` }}>
              {svc ? `[${svc}] ` : ""}{span.operationName}
            </span>
            <div className="trace-span-track">
              <div className={`trace-span-bar ${err ? "trace-span-bar--err" : ""}`} style={{ left: `${leftPct}%`, width: `${Math.min(100 - leftPct, widthPct)}%` }} />
            </div>
            <span className="trace-span-dur">{(span.duration / 1000).toFixed(1)} ms</span>
          </div>
        );
      })}
    </div>
  );
}

function orderSpansTree(spans: JaegerSpan[]): Array<{ span: JaegerSpan; depth: number }> {
  const byId = new Map(spans.map((s) => [s.spanID, s]));
  const children = new Map<string, JaegerSpan[]>();
  const roots: JaegerSpan[] = [];
  for (const s of spans) {
    const parentRef = (s.references ?? []).find((r) => r.refType === "CHILD_OF" && byId.has(r.spanID));
    if (!parentRef) roots.push(s);
    else {
      const list = children.get(parentRef.spanID) ?? [];
      list.push(s);
      children.set(parentRef.spanID, list);
    }
  }
  const sortByStart = (list: JaegerSpan[]) => [...list].sort((a, b) => a.startTime - b.startTime);
  const out: Array<{ span: JaegerSpan; depth: number }> = [];
  const visit = (span: JaegerSpan, depth: number) => {
    out.push({ span, depth });
    for (const child of sortByStart(children.get(span.spanID) ?? [])) visit(child, depth + 1);
  };
  for (const root of sortByStart(roots)) visit(root, 0);
  return out;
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
