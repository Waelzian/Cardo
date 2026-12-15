import type { ReactNode } from "react";
import type { Server } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  commandStatusKey,
  commandStatusTone,
  isOnline,
  transferStatusKey,
  transferStatusTone,
} from "./serverFormat";

export function AgentStatusBadge({ server }: { server: Server }) {
  const { t } = useI18n();

  if (!server.agent) {
    return <StatusBadge tone="neutral">{t("servers.status.unknown")}</StatusBadge>;
  }

  if (server.agent.status === "degraded") {
    return <StatusBadge tone="warning">{t("servers.status.degraded")}</StatusBadge>;
  }

  return isOnline(server)
    ? <StatusBadge tone="success">{t("servers.status.online")}</StatusBadge>
    : <StatusBadge tone="warning">{t("servers.status.offline")}</StatusBadge>;
}

export function ReadOnlyBadge({ readOnly }: { readOnly: boolean }) {
  const { t } = useI18n();

  return readOnly
    ? <StatusBadge tone="warning">{t("servers.readOnly")}</StatusBadge>
    : <StatusBadge tone="neutral">{t("servers.writable")}</StatusBadge>;
}

export function CommandStatusBadge({ status }: { status: string }) {
  const { t } = useI18n();

  return (
    <StatusBadge tone={commandStatusTone(status)}>{t(commandStatusKey(status))}</StatusBadge>
  );
}

export function TransferStatusBadge({ status }: { status: string }) {
  const { t } = useI18n();

  return (
    <StatusBadge tone={transferStatusTone(status)}>{t(transferStatusKey(status))}</StatusBadge>
  );
}

export function TabToolbar({ children }: { children: ReactNode }) {
  return <div className="servers-toolbar">{children}</div>;
}

export function TabError({ onRetry }: { onRetry: () => void }) {
  const { t } = useI18n();

  return (
    <div className="f-load-error" role="alert">
      <h2>{t("common.loadFailed")}</h2>
      <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
    </div>
  );
}

export function Mono({ children }: { children: ReactNode }) {
  return <code className="servers-mono">{children}</code>;
}
