import type { MessageKey } from "@/shared/i18n/messages";

const statusKeys: Record<string, MessageKey> = {
  pending: "certificates.status.pending",
  issuing: "certificates.status.issuing",
  issued: "certificates.status.issued",
  failed: "certificates.status.failed",
  expiring: "certificates.status.expiring",
  expired: "certificates.status.expired",
};

const sourceKeys: Record<string, MessageKey> = {
  manual: "certificates.source.manual",
  acme: "certificates.source.acme",
};

const bindingStatusKeys: Record<string, MessageKey> = {
  pending: "certificates.binding.pending",
  syncing: "certificates.binding.syncing",
  applied: "certificates.binding.applied",
  failed: "certificates.binding.failed",
  blocked: "certificates.binding.blocked",
};

export function certificateStatusLabel(
  status: string,
  t: (key: MessageKey) => string,
): string {
  const key = statusKeys[status];
  return key ? t(key) : status;
}

export function certificateSourceLabel(
  source: string,
  t: (key: MessageKey) => string,
): string {
  const key = sourceKeys[source];
  return key ? t(key) : source;
}

export function bindingStatusLabel(
  status: string,
  t: (key: MessageKey) => string,
): string {
  const key = bindingStatusKeys[status];
  return key ? t(key) : status;
}

export type BadgeStatus = "success" | "warning" | "danger" | "neutral";

export function certificateBadgeStatus(status: string): BadgeStatus {
  return status === "issued"
    ? "success"
    : status === "expired"
      ? "danger"
      : status === "failed"
        ? "danger"
        : "warning";
}

export function bindingBadgeStatus(status: string): BadgeStatus {
  return status === "applied"
    ? "success"
    : status === "failed"
      ? "danger"
      : status === "blocked"
        ? "neutral"
        : "warning";
}

export function daysUntil(value: string | null): number | null {
  if (!value) return null;
  return Math.ceil((new Date(value).getTime() - Date.now()) / 86_400_000);
}

export function formatDate(value: string | null, locale: string): string {
  if (!value) return "—";
  return new Intl.DateTimeFormat(locale, {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(new Date(value));
}
