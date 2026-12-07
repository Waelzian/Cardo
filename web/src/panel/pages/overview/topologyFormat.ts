import type { MessageKey } from "@/shared/i18n/messages";
import type { TopologyTone } from "./topologyTypes";

export type Translate = (key: MessageKey, vars?: Record<string, string | number>) => string;

export const GATEWAY_HEALTH: Record<string, MessageKey> = {
  healthy: "gateway.environments.health.healthy",
  unreachable: "gateway.environments.health.unreachable",
  unauthorized: "gateway.environments.health.unauthorized",
  unknown: "gateway.environments.health.unknown",
};

export const SERVER_STATUS: Record<string, MessageKey> = {
  online: "servers.status.online",
  degraded: "servers.status.degraded",
  offline: "servers.status.offline",
  unknown: "servers.status.unknown",
};

export const APP_STATUS: Record<string, MessageKey> = {
  pending_approval: "apps.status.pending_approval",
  deploying: "apps.status.deploying",
  running: "apps.status.running",
  stopped: "apps.status.stopped",
  failed: "apps.status.failed",
  removing: "apps.status.removing",
  removed: "apps.status.removed",
};

export const APP_HEALTH: Record<string, MessageKey> = {
  healthy: "apps.health.healthy",
  degraded: "apps.health.degraded",
  offline: "apps.health.offline",
  unknown: "apps.health.unknown",
};

/** QPS 紧凑格式：屏幕内放在节点下方，不写千分位。 */
export function formatQps(value: number): string {
  if (!Number.isFinite(value) || value <= 0) {
    return "0";
  }
  if (value >= 100_000) {
    return `${Math.round(value / 1000)}k`;
  }
  if (value >= 10_000) {
    return `${(value / 1000).toFixed(1)}k`;
  }
  if (value >= 100) {
    return `${Math.round(value)}`;
  }
  return value >= 10 ? value.toFixed(0) : value.toFixed(1);
}

export function percent(value: number | null | undefined): string {
  if (value == null || !Number.isFinite(value)) {
    return "—";
  }
  return `${Math.round(Math.max(0, Math.min(100, value)))}%`;
}

export function bytes(value: number | null | undefined): string {
  if (value == null || !Number.isFinite(value) || value < 0) {
    return "—";
  }
  const units = ["B", "KB", "MB", "GB", "TB"];
  let size = value;
  let unit = 0;
  while (size >= 1024 && unit < units.length - 1) {
    size /= 1024;
    unit += 1;
  }
  const digits = size >= 100 || unit === 0 ? 0 : size >= 10 ? 1 : 2;
  return `${size.toFixed(digits)} ${units[unit]}`;
}

export function bytesRate(value: number | null | undefined): string {
  return value == null ? "—" : `${bytes(value)}/s`;
}

export function text(t: Translate, map: Record<string, MessageKey>, value: string, fallback: MessageKey): string {
  const key = map[value];
  return key ? t(key) : t(fallback);
}

export function healthTone(status: string): TopologyTone {
  if (status === "healthy") return "ok";
  if (status === "unreachable" || status === "unauthorized") return "danger";
  return "warn";
}

export function appTone(status: string, health: string): TopologyTone {
  if (status === "running") return health === "healthy" ? "ok" : "warn";
  if (status === "failed") return "danger";
  return "idle";
}
