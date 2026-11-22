import type { MarkStatus } from "@/components/ui/StatusMark";
import type { MessageKey } from "@/i18n/messages";

const statusMap: Record<string, { status: MarkStatus; key: MessageKey }> = {
  pending: { status: "pending", key: "gateway.certificates.status.pending" },
  issuing: { status: "pending", key: "gateway.certificates.status.issuing" },
  issued: { status: "active", key: "gateway.certificates.status.issued" },
  failed: { status: "disabled", key: "gateway.certificates.status.failed" },
  expiring: { status: "pending", key: "gateway.certificates.status.expiring" },
  expired: { status: "disabled", key: "gateway.certificates.status.expired" },
  sync_failed: { status: "disabled", key: "gateway.certificates.status.syncFailed" },
};

export function certificateStatus(value: string): { status: MarkStatus; key: MessageKey } {
  return statusMap[value] ?? statusMap.failed;
}

export function certificateHosts(snis: string[], acmeDomains: string[]): string {
  const values = snis.length > 0 ? snis : acmeDomains;
  return values.length > 0 ? values.join(", ") : "—";
}
