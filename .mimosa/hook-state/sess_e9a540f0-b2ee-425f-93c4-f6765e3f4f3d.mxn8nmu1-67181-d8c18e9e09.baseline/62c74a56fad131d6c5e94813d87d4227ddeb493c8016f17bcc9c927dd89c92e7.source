import { useState } from "react";
import type { Server, ServerServiceInfo } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { ActionMenu, type ActionMenuItem } from "@/shared/components/ui/ActionMenu";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useSession } from "@/panel/hooks/panelSession";
import { hasPermission } from "@/shared/lib/permissions";
import { ServiceDetailDialog } from "./ServiceDetailDialog";
import { LogStreamPanel } from "../logs/LogStreamPanel";
import { useServerCommand } from "../useServerCommand";

/** Systemd 服务管家：生命周期、开机自启、详情与实时日志直达。 */
export function ServicesSection({ server, services, canOperate }: {
  server: Server;
  services: ServerServiceInfo[];
  canOperate: boolean;
}) {
  const { t } = useI18n();
  const { user } = useSession();
  const command = useServerCommand(server.id);
  const [detailUnit, setDetailUnit] = useState<string | null>(null);
  const [logUnit, setLogUnit] = useState<string | null>(null);
  const canLogs = hasPermission(user, "servers.read");

  function run(action: string, unit: string) {
    command.mutate({ action, target: unit });
  }

  const columns: ResourceColumn<ServerServiceInfo>[] = [
    {
      key: "name",
      label: t("servers.inventory.service"),
      rowHeader: true,
      cell: (row) => (
        <div className="workspace-record">
          <button type="button" className="workspace-record-link" onClick={() => setDetailUnit(row.name)}>
            {row.name}
          </button>
          {row.displayName ? <small>{row.displayName}</small> : null}
        </div>
      ),
    },
    {
      key: "status",
      label: t("servers.inventory.serviceStatus"),
      cell: (row) => (
        <StatusBadge tone={row.status === "running" ? "success" : row.status === "failed" ? "danger" : "neutral"}>
          {row.status}
        </StatusBadge>
      ),
    },
    {
      key: "description",
      label: t("servers.inventory.description"),
      cell: (row) => <span className="servers-mono">{row.description || "—"}</span>,
    },
    {
      key: "actions",
      label: t("servers.actions"),
      cell: (row) => {
        const items: ActionMenuItem[] = [];

        if (canOperate) {
          items.push(
            { key: "start", label: t("servers.action.service.start"), onSelect: () => run("service.start", row.name) },
            { key: "stop", label: t("servers.action.service.stop"), onSelect: () => run("service.stop", row.name) },
            { key: "restart", label: t("servers.action.service.restart"), onSelect: () => run("service.restart", row.name) },
            { key: "reload", label: t("servers.action.service.reload"), onSelect: () => run("service.reload", row.name) },
            { key: "enable", label: t("servers.action.service.enable"), onSelect: () => run("service.enable", row.name) },
            { key: "disable", label: t("servers.action.service.disable"), onSelect: () => run("service.disable", row.name) },
          );
        }

        if (canLogs) {
          items.push({
            key: "logs",
            label: t("servers.inventory.logs"),
            onSelect: () => setLogUnit(row.name),
          });
        }

        return items.length > 0
          ? <ActionMenu label={t("servers.actions")} items={items} />
          : <span className="servers-empty-hint">—</span>;
      },
    },
  ];

  if (logUnit) {
    return (
      <LogStreamPanel
        serverId={server.id}
        source="systemd"
        target={logUnit}
        title={`${t("servers.logs.systemdTitle")} · ${logUnit}`}
        onClose={() => setLogUnit(null)}
      />
    );
  }

  return (
    <>
      {services.length === 0 ? (
        <EmptyState title={t("servers.inventory.noServices")} />
      ) : (
        <ResourceTable
          caption={t("servers.inventory.services")}
          rows={services}
          columns={columns}
          rowKey={(row) => row.name}
        />
      )}

      {detailUnit ? (
        <ServiceDetailDialog
          serverId={server.id}
          unit={detailUnit}
          onClose={() => setDetailUnit(null)}
        />
      ) : null}
    </>
  );
}
