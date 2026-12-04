import type { MarkStatus } from "@/shared/components/ui/StatusMark";
import type { MessageKey } from "@/shared/i18n/messages";

const statusMap: Record<string, { status: MarkStatus; key: MessageKey }> = {
  pending: { status: "pending", key: "gateway.certificates.status.pending" },
  issuing: { status: "pending", key: "gateway.certificates.status.issuing" },
  sync_pending: { status: "pending", key: "gateway.certificates.status.syncPending" },
  issued: { status: "active", key: "gateway.certificates.status.issued" },
  failed: { status: "disabled", key: "gateway.certificates.status.failed" },
  expiring: { status: "pending", key: "gateway.certificates.status.expiring" },
  expired: { status: "disabled", key: "gateway.certificates.status.expired" },
  sync_failed: { status: "disabled", key: "gateway.certificates.status.syncFailed" },
};

export function certificateStatus(value: string): { status: MarkStatus; key: MessageKey } {
  return statusMap[value] ?? statusMap.failed;
}

const stageMap: Record<string, MessageKey> = {
  order_created: "gateway.certificates.stage.orderCreated",
  dns_created: "gateway.certificates.stage.dnsCreated",
  dns_ready: "gateway.certificates.stage.dnsReady",
  challenge_valid: "gateway.certificates.stage.challengeValid",
  ready_to_finalize: "gateway.certificates.stage.readyToFinalize",
  finalized: "gateway.certificates.stage.finalized",
  downloading: "gateway.certificates.stage.downloading",
  completed: "gateway.certificates.stage.completed",
  failed: "gateway.certificates.stage.failed",
};

export function certificateStage(value: string | null): MessageKey | null {
  return value ? (stageMap[value] ?? null) : null;
}

export function certificateDaysLeft(expiresAt: string | null): number | null {
  if (!expiresAt) {
    return null;
  }

  const time = Date.parse(expiresAt);

  if (Number.isNaN(time)) {
    return null;
  }

  const diff = time - Date.now();
  return diff >= 0
    ? Math.ceil(diff / 86_400_000)
    : Math.floor(diff / 86_400_000);
}

export function certificateHosts(snis: string[], acmeDomains: string[]): string {
  const values = snis.length > 0 ? snis : acmeDomains;
  return values.length > 0 ? values.join(", ") : "—";
}
