import type { ServerCommandSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { CommandStatusBadge } from "../ServerBits";
import { actionKey } from "../serverFormat";

export function CommandHistoryTable({
  items,
  canCleanup,
  canCancel,
  busy,
  onDetail,
  onDelete,
  onCancel,
}: {
  items: ServerCommandSummary[];
  canCleanup: boolean;
  canCancel: boolean;
  busy: boolean;
  onDetail: (id: string) => void;
  onDelete: (row: ServerCommandSummary) => void;
  onCancel: (row: ServerCommandSummary) => void;
}) {
  const { t, lang } = useI18n();

  const columns: ResourceColumn<ServerCommandSummary>[] = [
    { key: "time", label: t("servers.ops.requestedAt"), rowHeader: true,
      cell: (row) => formatDateTime(row.requestedAt, lang) },
    { key: "action", label: t("servers.ops.action"), cell: (row) => t(actionKey(row.action)) },
    { key: "target", label: t("servers.ops.target"), cell: (row) => <span className="servers-mono">{row.target}</span> },
    { key: "status", label: t("servers.ops.status"), cell: (row) => <CommandStatusBadge status={row.status} /> },
    { key: "requester", label: t("servers.ops.requestedBy"),
      cell: (row) => row.requestedByName ?? "—" },
    { key: "result", label: t("servers.ops.output"),
      cell: (row) => (
        <span className="servers-mono">
          {row.reason ?? (row.exitCode !== null ? `${t("servers.ops.exitCode")} ${row.exitCode}` : "—")}
        </span>
      ) },
    { key: "actions", label: t("servers.actions"),
      cell: (row) => (
        <div className="workspace-inline-actions">
          <Button size="small" variant="quiet" onClick={() => onDetail(row.id)}>
            {t("servers.ops.viewDetail")}
          </Button>
          {canCancel && !isTerminalStatus(row.status) ? (
            <Button size="small" variant="danger" busy={busy} onClick={() => onCancel(row)}>
              {t("servers.ops.cancelCommand")}
            </Button>
          ) : null}
          {canCleanup && isTerminalStatus(row.status) && !row.taskId ? (
            <Button size="small" variant="danger" onClick={() => onDelete(row)}>
              {t("common.delete")}
            </Button>
          ) : null}
        </div>
      ) },
  ];

  return (
    <ResourceTable
      caption={t("servers.ops.history")}
      rows={items}
      columns={columns}
      rowKey={(row) => row.id}
    />
  );
}

function isTerminalStatus(status: string): boolean {
  return status === "succeeded" || status === "failed" || status === "rejected";
}
