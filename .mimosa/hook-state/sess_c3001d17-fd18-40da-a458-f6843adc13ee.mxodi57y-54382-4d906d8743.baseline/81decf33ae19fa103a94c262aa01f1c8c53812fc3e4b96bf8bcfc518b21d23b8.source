import { useState } from "react";
import type { Server, ServerContainerInfo } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { ActionMenu, type ActionMenuItem } from "@/shared/components/ui/ActionMenu";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { LogStreamPanel } from "../logs/LogStreamPanel";
import { useServerCommand } from "../useServerCommand";

const CONTAINER_ACTIONS = ["container.start", "container.stop", "container.restart"] as const;

/** 容器列表：生命周期动作 + 跟随型日志流。 */
export function ContainersSection({ server, containers, canOperate }: {
  server: Server;
  containers: ServerContainerInfo[];
  canOperate: boolean;
}) {
  const { t } = useI18n();
  const command = useServerCommand(server.id);
  const [logContainer, setLogContainer] = useState<ServerContainerInfo | null>(null);

  const columns: ResourceColumn<ServerContainerInfo>[] = [
    {
      key: "name",
      label: t("servers.inventory.container"),
      rowHeader: true,
      cell: (row) => (
        <div className="workspace-record">
          <span>{row.name}</span>
          <small className="servers-mono">{row.image}</small>
        </div>
      ),
    },
    {
      key: "state",
      label: t("servers.inventory.serviceStatus"),
      cell: (row) => (
        <StatusBadge tone={row.state === "running" ? "success" : "neutral"}>{row.state}</StatusBadge>
      ),
    },
    { key: "status", label: t("common.status"), cell: (row) => <span className="servers-mono">{row.status}</span> },
    {
      key: "actions",
      label: t("servers.actions"),
      cell: (row) => {
        const items: ActionMenuItem[] = [{
          key: "logs",
          label: t("servers.inventory.logs"),
          onSelect: () => setLogContainer(row),
        }];

        if (canOperate) {
          for (const action of CONTAINER_ACTIONS) {
            items.push({
              key: action,
              label: t(action === "container.start" ? "servers.action.container.start"
                : action === "container.stop" ? "servers.action.container.stop"
                  : "servers.action.container.restart"),
              onSelect: () => command.mutate({ action, target: row.id }),
            });
          }
        }

        return <ActionMenu label={t("servers.actions")} items={items} />;
      },
    },
  ];

  if (logContainer) {
    return (
      <LogStreamPanel
        serverId={server.id}
        source="container"
        target={logContainer.id}
        title={`${t("servers.logs.containerTitle")} · ${logContainer.name}`}
        onClose={() => setLogContainer(null)}
      />
    );
  }

  return containers.length === 0 ? (
    <EmptyState title={t("servers.inventory.noContainers")} />
  ) : (
    <ResourceTable
      caption={t("servers.inventory.containers")}
      rows={containers}
      columns={columns}
      rowKey={(row) => row.id}
    />
  );
}
