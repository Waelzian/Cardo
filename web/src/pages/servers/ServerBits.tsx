import type { ReactNode } from "react";
import type { Server } from "@/api/types";
import { Button } from "@/components/ui/Button";
import { StatusBadge } from "@/components/ui/Feedback";
import { useI18n } from "@/i18n/I18nProvider";
import { commandStatusKey, commandStatusTone, isOnline } from "./serverFormat";

export function AgentStatusBadge({ server }: { server: Server }) {
  const { t } = useI18n();

  if (!server.agent) {
    return <StatusBadge tone="neutral">{t("servers.status.unknown")}</StatusBadge>;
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

export function UsageMeter({ percent, label, detail }: {
  percent: number;
  label: string;
  detail?: string;
}) {
  const value = Math.max(0, Math.min(100, Number.isFinite(percent) ? percent : 0));
  const tone = value >= 90
    ? " servers-meter__fill--danger"
    : value >= 75
      ? " servers-meter__fill--warn"
      : "";

  return (
    <div
      className="servers-meter"
      role="meter"
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={Math.round(value)}
      aria-label={label}
    >
      <div className="servers-meter__track">
        <span className={`servers-meter__fill${tone}`} style={{ inlineSize: `${value}%` }} />
      </div>
      <div className="servers-meter__label">
        <span>{label}</span>
        <span>{detail ?? `${Math.round(value)}%`}</span>
      </div>
    </div>
  );
}
