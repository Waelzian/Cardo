import { ChevronRight } from "lucide-react";
import type { Server } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, Tag } from "@/shared/components/ui/Feedback";
import { Checkbox } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatRelative } from "@/shared/lib/format";
import { AgentStatusBadge, ReadOnlyBadge } from "./ServerBits";

export function ServersTable({ rows, canWrite, canBatch, selected, onToggle, onOpen, onEdit, onEnroll }: {
  rows: Server[];
  canWrite: boolean;
  canBatch: boolean;
  selected: Set<string>;
  onToggle: (id: string) => void;
  onOpen: (id: string) => void;
  onEdit: (server: Server) => void;
  onEnroll: (server: Server) => void;
}) {
  const { t, lang } = useI18n();

  if (rows.length === 0) {
    return <EmptyState title={t("servers.empty")} description={t("servers.emptyHint")} illustration="nodes" />;
  }

  const columns: ResourceColumn<Server>[] = [
    ...(canBatch ? [{
      key: "select",
      label: t("servers.batch.selectColumn"),
      cell: (server: Server) => (
        <Checkbox
          checked={selected.has(server.id)}
          onChange={() => onToggle(server.id)}
          aria-label={t("servers.batch.selectAria", { name: server.name })}
        />
      ),
    } satisfies ResourceColumn<Server>] : []),
    {
      key: "name",
      label: t("servers.table.name"),
      rowHeader: true,
      cell: (server) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => onOpen(server.id)}>
            {server.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
          {server.hostname ? <small className="servers-mono">{server.hostname}</small> : null}
        </div>
      ),
    },
    {
      key: "status",
      label: t("servers.table.status"),
      cell: (server) => (
        <div className="workspace-tags">
          <AgentStatusBadge server={server} />
          <ReadOnlyBadge readOnly={server.readOnly} />
          {server.status === "disabled"
            ? <span className="servers-mono">{t("servers.status.disabled")}</span>
            : null}
        </div>
      ),
    },
    {
      key: "address",
      label: t("servers.table.address"),
      cell: (server) => (
        <span className="servers-mono">
          {server.displayAddress ?? server.hostname ?? t("servers.notConfigured")}
        </span>
      ),
    },
    {
      key: "heartbeat",
      label: t("servers.table.heartbeat"),
      cell: (server) => (server.agent?.lastHeartbeatAt
        ? formatRelative(server.agent.lastHeartbeatAt, lang)
        : t("servers.never")),
    },
    {
      key: "tags",
      label: t("servers.table.tags"),
      cell: (server) => {
        if (server.tags.length === 0) {
          return <span className="servers-empty-hint">—</span>;
        }
        const visible = server.tags.slice(0, 3);
        const extra = server.tags.length - visible.length;
        return (
          <div className="workspace-tags">
            {visible.map((tag) => <Tag key={tag}>{tag}</Tag>)}
            {extra > 0 ? <Tag title={server.tags.join(", ")}>+{extra}</Tag> : null}
          </div>
        );
      },
    },
    {
      key: "actions",
      label: t("servers.actions"),
      cell: (server) => (
        <div className="workspace-inline-actions">
          {canWrite ? (
            <>
              <Button size="small" variant="quiet" onClick={() => onEdit(server)}>
                {t("common.edit")}
              </Button>
              <Button size="small" variant="quiet" onClick={() => onEnroll(server)}>
                {t("servers.enroll.create")}
              </Button>
            </>
          ) : (
            <Button size="small" variant="quiet" onClick={() => onOpen(server.id)}>
              {t("servers.open")}
            </Button>
          )}
        </div>
      ),
    },
  ];

  return (
    <ResourceTable
      caption={t("servers.title")}
      rows={rows}
      columns={columns}
      rowKey={(server) => server.id}
    />
  );
}
