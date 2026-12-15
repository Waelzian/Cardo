import type { SecurityAuditEvent } from "@/shared/api/types";
import type { MessageKey } from "@/shared/i18n/messages";

export const AUDIT_RANGES = ["1h", "24h", "7d", "30d"] as const;
export type AuditRange = (typeof AUDIT_RANGES)[number];

export const RESULT_KEYS: Record<string, MessageKey> = {
  success: "audit.result.success",
  failure: "audit.result.failure",
  deny: "audit.result.deny",
  allow: "audit.result.allow",
  error: "audit.result.error",
};

export const COVERAGE_KEYS: Record<string, MessageKey> = {
  complete: "audit.coverage.complete",
  sampled: "audit.coverage.sampled",
  aggregate: "audit.coverage.aggregate",
};

export const SOURCE_KEYS: Record<string, MessageKey> = {
  operations: "audit.source.operations",
  identity: "audit.source.identity",
  gateway: "audit.source.gateway",
};

export const CATEGORY_KEYS: Record<string, MessageKey> = {
  change: "audit.category.change",
  login: "audit.category.login",
  auth: "audit.category.auth",
};

export function eventLabel(
  t: (key: MessageKey) => string,
  map: Record<string, MessageKey>,
  value: string,
): string {
  const key = map[value];
  return key ? t(key) : value;
}

export function rangeMs(range: AuditRange): number {
  switch (range) {
    case "1h": return 60 * 60 * 1000;
    case "7d": return 7 * 24 * 60 * 60 * 1000;
    case "30d": return 30 * 24 * 60 * 60 * 1000;
    default: return 24 * 60 * 60 * 1000;
  }
}

export interface AuditFilters {
  action: string;
  actor: string;
  result: string;
  category: string;
  request: string;
  gateway: string;
  route: string;
  reason: string;
}

export const EMPTY_AUDIT_FILTERS: AuditFilters = {
  action: "",
  actor: "",
  result: "",
  category: "",
  request: "",
  gateway: "",
  route: "",
  reason: "",
};

export function resultTone(result: string): "neutral" | "success" | "warning" | "danger" | "info" {
  switch (result) {
    case "success":
    case "allow":
      return "success";
    case "failure":
    case "deny":
      return "warning";
    case "error":
      return "danger";
    default:
      return "neutral";
  }
}

export function coverageTone(coverage: string): "neutral" | "info" | "warning" {
  return coverage === "sampled" ? "info" : coverage === "aggregate" ? "warning" : "neutral";
}

export function actorLabel(event: SecurityAuditEvent): string {
  return event.actor.name ?? event.actor.id ?? event.actor.type;
}

/** 隐藏与显示名重复或全零的占位 UUID，避免审计表出现无意义的长串。 */
export function actorDetail(event: SecurityAuditEvent): string {
  const id = event.actor.id;

  if (!id || id === actorLabel(event)) {
    return "";
  }

  return /^0{8}-0{4}-0{4}-0{4}-0{12}$/.test(id) ? "" : id;
}

export function targetLabel(event: SecurityAuditEvent): string {
  if (!event.target.type && !event.target.id) {
    return "—";
  }

  return [event.target.type, event.target.id].filter(Boolean).join(" · ");
}

export function compactJson(value: unknown): string {
  if (value === null || value === undefined) {
    return "—";
  }

  return JSON.stringify(value, null, 2);
}
