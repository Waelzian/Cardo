import { useState } from "react";
import type { ServerCommandSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { CommandStatusBadge } from "../ServerBits";
import { actionKey } from "../serverFormat";

type Props = {
  items: ServerCommandSummary[];
  canApprove: boolean;
  busy: boolean;
  onApprove: (id: string) => void;
  onReject: (id: string, reason: string | null) => void;
};

export function PendingCommandList({ items, canApprove, busy, onApprove, onReject }: Props) {
  const { t, lang } = useI18n();
  const [rejectingId, setRejectingId] = useState<string | null>(null);
  const [rejectReason, setRejectReason] = useState("");

  return (
    <ul className="servers-pending-list">
      {items.map((row) => (
        <li key={row.id}>
          <div className="servers-pending-head">
            <strong>{t(actionKey(row.action))} · <span className="servers-mono">{row.target}</span></strong>
            <CommandStatusBadge status={row.status} />
          </div>
          <div className="servers-pending-meta">
            {t("servers.ops.requestedBy")}: {row.requestedByName ?? "—"} ·{" "}
            {formatDateTime(row.requestedAt, lang)}
            {row.reason ? ` · ${row.reason}` : ""}
          </div>
          {canApprove ? (
            rejectingId === row.id ? (
              <div className="workspace-inline-actions">
                <Input
                  value={rejectReason}
                  aria-label={t("servers.ops.rejectReason")}
                  placeholder={t("servers.ops.rejectReason")}
                  onChange={(event) => setRejectReason(event.target.value)}
                />
                <Button
                  size="small"
                  variant="danger"
                  busy={busy}
                  onClick={() => {
                    onReject(row.id, rejectReason.trim() || null);
                    setRejectingId(null);
                    setRejectReason("");
                  }}
                >
                  {t("servers.ops.reject")}
                </Button>
                <Button size="small" variant="quiet" onClick={() => setRejectingId(null)}>
                  {t("common.cancel")}
                </Button>
              </div>
            ) : (
              <div className="workspace-inline-actions">
                <Button size="small" variant="primary" busy={busy}
                  onClick={() => onApprove(row.id)}>
                  {t("servers.ops.approve")}
                </Button>
                <Button size="small" variant="danger" busy={busy}
                  onClick={() => {
                    setRejectingId(row.id);
                    setRejectReason("");
                  }}>
                  {t("servers.ops.reject")}
                </Button>
              </div>
            )
          ) : null}
        </li>
      ))}
    </ul>
  );
}
