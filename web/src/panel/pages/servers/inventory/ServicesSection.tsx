import { useMemo, useState } from "react";
import type { Server, ServerServiceInfo } from "@/shared/api/types";
import { Pagination } from "@/shared/components/layout/Pagination";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { ActionMenu, type ActionMenuItem } from "@/shared/components/ui/ActionMenu";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useSession } from "@/panel/hooks/panelSession";
import { hasPermission } from "@/shared/lib/permissions";
import { ServiceDetailDialog } from "./ServiceDetailDialog";
import { LogStreamPanel } from "../logs/LogStreamPanel";
import { useServerCommand } from "../useServerCommand";

const PAGE_SIZE = 50;

function serviceStatusKey(status: string): "servers.inventory.status.running" | "servers.inventory.status.stopped" | "servers.inventory.status.failed" | "servers.inventory.status.unknown" {
  const normalized = status.toLowerCase();
  if (normalized === "running" || normalized === "active") return "servers.inventory.status.running";
  if (normalized === "failed") return "servers.inventory.status.failed";
  if (normalized === "exited" || normalized === "inactive" || normalized === "stopped" || normalized === "dead") {
    return "servers.inventory.status.stopped";
  }
  return "servers.inventory.status.unknown";
}

function serviceTone(status: string): "success" | "danger" | "neutral" {
  const key = serviceStatusKey(status);
  if (key === "servers.inventory.status.running") return "success";
  if (key === "servers.inventory.status.failed") return "danger";
  return "neutral";
}

/** Systemd 服务管家：支持搜索、状态筛选、分页、详情与弹窗实时日志。 */
export function ServicesSection({ server, services, canOperate }: {
  server: Server;
  services: ServerServiceInfo[];
  canOperate: boolean;
}) {
  const { t } = useI18n();
  const { user } = useSession();
  const command = useServerCommand(server.id);
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("all");
  const [page, setPage] = useState(1);
  const [detailUnit, setDetailUnit] = useState<string | null>(null);
  const [logUnit, setLogUnit] = useState<string | null>(null);
  const canLogs = hasPermission(user, "servers.read");

  function run(action: string, unit: string) {
    command.mutate({ action, target: unit });
  }

  const filtered = useMemo(() => {
    const keyword = search.trim().toLowerCase();
    return services.filter((row) => {
      if (statusFilter !== "all") {
        const key = serviceStatusKey(row.status);
        if (statusFilter === "running" && key !== "servers.inventory.status.running") return false;
        if (statusFilter === "stopped" && key !== "servers.inventory.status.stopped") return false;
        if (statusFilter === "failed" && key !== "servers.inventory.status.failed") return false;
      }
      if (!keyword) return true;
      return row.name.toLowerCase().includes(keyword)
        || (row.displayName ?? "").toLowerCase().includes(keyword)
        || (row.description ?? "").toLowerCase().includes(keyword);
    });
  }, [services, search, statusFilter]);

  const totalPages = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
  const safePage = Math.min(page, totalPages);
  const pageRows = filtered.slice((safePage - 1) * PAGE_SIZE, safePage * PAGE_SIZE);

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
        <StatusBadge tone={serviceTone(row.status)}>
          {t(serviceStatusKey(row.status))}
        </StatusBadge>
      ),
    },
    {
      key: "description",
      label: t("servers.inventory.description"),
      cell: (row) => (
        <span className="servers-cmd-clamp" title={row.description || undefined}>
          {row.description || "—"}
        </span>
      ),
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
          ? <ActionMenu label={t("servers.actions")} ariaLabel={`${t("servers.actions")} ${row.name}`} items={items} />
          : <span className="servers-empty-hint">—</span>;
      },
    },
  ];

  return (
    <>
      <div className="servers-toolbar">
        <Input
          type="search"
          className="servers-grow"
          value={search}
          placeholder={t("servers.inventory.searchPlaceholder")}
          aria-label={t("servers.inventory.searchPlaceholder")}
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
        />
        <Select
          value={statusFilter}
          aria-label={t("servers.inventory.serviceStatus")}
          onChange={(event) => {
            setStatusFilter(event.target.value);
            setPage(1);
          }}
        >
          <option value="all">{t("servers.inventory.filterAll")}</option>
          <option value="running">{t("servers.inventory.status.running")}</option>
          <option value="stopped">{t("servers.inventory.status.stopped")}</option>
          <option value="failed">{t("servers.inventory.status.failed")}</option>
        </Select>
        <span className="workspace-toolbar-count">{filtered.length}</span>
      </div>

      {filtered.length === 0 ? (
        <EmptyState plain title={t("servers.inventory.noServices")} />
      ) : (
        <>
          <ResourceTable
            caption={t("servers.inventory.services")}
            rows={pageRows}
            columns={columns}
            rowKey={(row) => row.name}
          />
          {filtered.length > PAGE_SIZE ? (
            <div className="workspace-list-foot">
              <Pagination page={safePage} pageSize={PAGE_SIZE} total={filtered.length} onPage={setPage} />
            </div>
          ) : null}
        </>
      )}

      {detailUnit ? (
        <ServiceDetailDialog
          serverId={server.id}
          unit={detailUnit}
          onClose={() => setDetailUnit(null)}
        />
      ) : null}

      {logUnit ? (
        <Modal
          title={`${t("servers.logs.systemdTitle")} · ${logUnit}`}
          wide
          onClose={() => setLogUnit(null)}
        >
          <LogStreamPanel
            embedded
            serverId={server.id}
            source="systemd"
            target={logUnit}
            title={`${t("servers.logs.systemdTitle")} · ${logUnit}`}
            onClose={() => setLogUnit(null)}
          />
        </Modal>
      ) : null}
    </>
  );
}
