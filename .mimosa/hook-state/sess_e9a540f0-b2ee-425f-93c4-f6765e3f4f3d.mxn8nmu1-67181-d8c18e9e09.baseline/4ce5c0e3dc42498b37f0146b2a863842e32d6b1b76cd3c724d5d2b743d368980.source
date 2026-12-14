import type { MessageKey } from "@/shared/i18n/messages";

const HEALTH_KEYS: Record<string, MessageKey> = {
  unknown: "gateway.environments.health.unknown",
  healthy: "gateway.environments.health.healthy",
  unreachable: "gateway.environments.health.unreachable",
  unauthorized: "gateway.environments.health.unauthorized",
};

export function healthKey(status: string): MessageKey {
  return HEALTH_KEYS[status] ?? HEALTH_KEYS.unknown;
}

export function healthTone(status: string): "neutral" | "success" | "danger" {
  if (status === "healthy") return "success";
  if (status === "unreachable" || status === "unauthorized") return "danger";
  return "neutral";
}

export function severityTone(severity: string): "neutral" | "warning" | "danger" | "info" {
  if (severity === "critical") return "danger";
  if (severity === "warning") return "warning";
  if (severity === "info") return "info";
  return "neutral";
}

const SEVERITY_KEYS: Record<string, MessageKey> = {
  info: "obs.alerts.severity.info",
  warning: "obs.alerts.severity.warning",
  critical: "obs.alerts.severity.critical",
};

const STATE_KEYS: Record<string, MessageKey> = {
  firing: "obs.alerts.state.firing",
  resolved: "obs.alerts.state.resolved",
};

export function severityLabel(
  t: (key: MessageKey) => string,
  severity: string,
): string {
  const key = SEVERITY_KEYS[severity];
  return key ? t(key) : severity;
}

export function alertStateLabel(
  t: (key: MessageKey) => string,
  state: string,
): string {
  const key = STATE_KEYS[state];
  return key ? t(key) : state;
}

export function formatPercent(value: number): string {
  return `${(value * 100).toFixed(1)}%`;
}

export function formatRate(value: number): string {
  return Number.isInteger(value) ? String(value) : value.toFixed(2);
}

export function alertAuditQuery(detail: Record<string, unknown> | null): string {
  const query = detail?.query;
  return typeof query === "string" && query.length > 0
    ? query
    : "source=operations&action=platform.alert";
}
