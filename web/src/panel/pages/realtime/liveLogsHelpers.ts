import type { LiveLogEntry, LiveLogSource } from "@/panel/api";

export const MAX_LOG_BUFFER = 500;
export type LogFacet = "all" | "2xx" | "4xx" | "5xx" | "deny";
export type SeqLogEntry = LiveLogEntry & { _seq: number };

export const SOURCES: readonly {
  key: LiveLogSource;
  labelKey:
    | "liveObserve.logs.all"
    | "liveObserve.logs.gateway"
    | "liveObserve.logs.stream"
    | "liveObserve.logs.container";
}[] = [
  { key: "all", labelKey: "liveObserve.logs.all" },
  { key: "gateway_log", labelKey: "liveObserve.logs.gateway" },
  { key: "gateway_stream", labelKey: "liveObserve.logs.stream" },
  { key: "container", labelKey: "liveObserve.logs.container" },
];

export const FACETS: readonly {
  key: LogFacet;
  labelKey:
    | "liveObserve.logs.facet.all"
    | "liveObserve.logs.facet.2xx"
    | "liveObserve.logs.facet.4xx"
    | "liveObserve.logs.facet.5xx"
    | "liveObserve.logs.facet.deny";
}[] = [
  { key: "all", labelKey: "liveObserve.logs.facet.all" },
  { key: "2xx", labelKey: "liveObserve.logs.facet.2xx" },
  { key: "4xx", labelKey: "liveObserve.logs.facet.4xx" },
  { key: "5xx", labelKey: "liveObserve.logs.facet.5xx" },
  { key: "deny", labelKey: "liveObserve.logs.facet.deny" },
];

export function formatTs(raw?: string): string {
  if (!raw) return "—";
  const d = new Date(raw);
  return Number.isNaN(d.getTime())
    ? raw
    : d.toLocaleTimeString([], { hour12: false, fractionalSecondDigits: 2 });
}

export function resolveSeverity(row: LiveLogEntry): { text: string; cls: string } {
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
