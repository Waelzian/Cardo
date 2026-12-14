import type { MessageKey } from "@/shared/i18n/messages";

export const MAP_COLORS = {
  normal: "#00E5FF",
  attack: "#FF3B30",
  land: "#182230",
  landHover: "#223044",
  border: "#4A5C70",
  coast: "rgba(56, 189, 248, 0.36)",
  label: "#AFC1D2",
  ground: "#131923",
  ink: "#E8F2FA",
  muted: "#AFC1D2",
  gateway: "#34D399",
  gatewayBusy: "#F59E0B",
} as const;

/** 状态码分桶配色；与 HUD 图例保持同一来源。 */
export const STATUS_COLORS = [
  { key: "status2xx", color: "#10B981" },
  { key: "status3xx", color: "#38BDF8" },
  { key: "status4xx", color: "#F59E0B" },
  { key: "status5xx", color: "#F43F5E" },
] as const;

/** 线宽随 count 对数增长；1 条也给可见的 1px。 */
export function arcWidth(count: number): number {
  return Math.min(5, Math.max(1, Math.log2(Math.max(1, count) + 1)));
}

/** 地图上的点半径；拦截点比正常点更醒目。 */
export function arcPointSize(count: number, attack: boolean): number {
  const base = Math.min(16, Math.max(4, Math.sqrt(Math.max(1, count))));
  return attack ? base + 3 : base;
}

export function formatRate(value: number): string {
  if (!Number.isFinite(value)) {
    return "0";
  }

  if (value >= 1_000_000) {
    return `${(value / 1_000_000).toFixed(2)}M`;
  }

  if (value >= 10_000) {
    return `${(value / 1_000).toFixed(1)}k`;
  }

  return Math.round(value).toLocaleString("zh-CN");
}

export function formatPercent(value: number): string {
  if (!Number.isFinite(value) || value <= 0) {
    return "0%";
  }

  return `${(value * 100).toFixed(value >= 0.1 ? 0 : 1)}%`;
}

const REASON_KEYS = new Set([
  "missing_token",
  "invalid_token",
  "insufficient_scope",
  "revoked",
  "redis_unavailable",
  "idp_unavailable",
  "http_401",
  "http_403",
  "http_429",
  "ok",
]);

export function reasonKey(reason: string | null): MessageKey {
  if (reason && REASON_KEYS.has(reason)) {
    return `realtime.reason.${reason}` as MessageKey;
  }

  return "realtime.reason.unknown";
}

export function formatClock(unixSeconds: number, lang: "zh" | "en"): string {
  if (!Number.isFinite(unixSeconds) || unixSeconds <= 0) {
    return "";
  }

  return new Date(unixSeconds * 1000).toLocaleTimeString(
    lang === "zh" ? "zh-CN" : "en-US",
    { hour12: false, hour: "2-digit", minute: "2-digit", second: "2-digit" },
  );
}

export function escapeHtml(value: string): string {
  return value
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;")
    .replaceAll("'", "&#39;");
}
