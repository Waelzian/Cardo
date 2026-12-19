import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { errorMessage, serversHostApi } from "@/panel/api";
import type { SaveServerCronPayload, Server, ServerCronEntry } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { ActionMenu } from "@/shared/components/ui/ActionMenu";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { supportsCapability } from "../serverCapabilities";
import { CronDialog } from "./CronDialog";

/** 托管 Cron：只管理 /etc/cron.d/cardo-*，启停通过注释切换而不删除任务。 */
export function CronPanel({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canOperate = hasPermission(user, "servers.operate")
    && server.status === "active"
    && !server.readOnly;
  const [editing, setEditing] = useState<ServerCronEntry | null>(null);
  const [creating, setCreating] = useState(false);
  const [pendingDelete, setPendingDelete] = useState<ServerCronEntry | null>(null);

  const cron = useQuery({
    queryKey: ["server-cron", server.id],
    queryFn: () => serversHostApi.cron.list(server.id),
    refetchInterval: 30_000,
  });

  const save = useMutation({
    mutationFn: (payload: SaveServerCronPayload) => serversHostApi.cron.save(server.id, payload),
    onSuccess: () => {
      notify("success", t("servers.cron.saved"));
      setEditing(null);
      setCreating(false);
      queryClient.invalidateQueries({ queryKey: ["server-cron", server.id] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const remove = useMutation({
    mutationFn: (id: string) => serversHostApi.cron.remove(server.id, id),
    onSuccess: () => {
      notify("success", t("servers.cron.deleted"));
      setPendingDelete(null);
      queryClient.invalidateQueries({ queryKey: ["server-cron", server.id] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const items = cron.data?.items ?? [];
  const columns: ResourceColumn<ServerCronEntry>[] = [
    { key: "name", label: t("servers.cron.name"), rowHeader: true, cell: (row) => row.name },
    { key: "schedule", label: t("servers.cron.schedule"),
      cell: (row) => <span className="servers-mono">{row.schedule}</span> },
    { key: "command", label: t("servers.cron.command"),
      cell: (row) => <span className="servers-mono servers-cmd-clamp" title={row.command}>{row.command}</span> },
    { key: "enabled", label: t("servers.cron.state"),
      cell: (row) => (
        <StatusBadge tone={row.enabled ? "success" : "neutral"}>
          {row.enabled ? t("servers.cron.enabled") : t("servers.cron.disabled")}
        </StatusBadge>
      ) },
    { key: "actions", label: t("servers.actions"), cell: (row) => canOperate ? (
      <div className="workspace-inline-actions">
        <Button size="small" variant="quiet" busy={save.isPending}
          onClick={() => save.mutate({
            id: row.id,
            name: row.name,
            schedule: row.schedule,
            command: row.command,
            enabled: !row.enabled,
          })}>
          {row.enabled ? t("servers.cron.disable") : t("servers.cron.enable")}
        </Button>
        <ActionMenu
          label={t("servers.actions")}
          ariaLabel={`${t("servers.actions")} ${row.name}`}
          items={[
            { key: "edit", label: t("common.edit"), onSelect: () => setEditing(row) },
            { key: "delete", label: t("common.delete"), onSelect: () => setPendingDelete(row), danger: true },
          ]}
        />
      </div>
    ) : <span className="servers-empty-hint">—</span> },
  ];

  if (!supportsCapability(server, "cron")) {
    return (
      <WorkspaceSection title={t("servers.cron.title")} description={t("servers.cron.description")}>
        <EmptyState
          title={t("gateway.capability.reason.capability_unavailable")}
          description={t("gateway.capability.remediation.capability_unavailable")}
        />
      </WorkspaceSection>
    );
  }

  return (
    <WorkspaceSection
      title={t("servers.cron.title")}
      description={t("servers.cron.description")}
      actions={canOperate ? (
        <Button size="small" variant="primary" onClick={() => setCreating(true)}>
          <Plus size={15} aria-hidden="true" />{t("servers.cron.create")}
        </Button>
      ) : null}
    >
      {cron.isError ? (
        <p className="servers-note" role="alert">{errorMessage(cron.error)}</p>
      ) : items.length === 0 ? (
        <EmptyState title={t("servers.cron.empty")} description={t("servers.cron.emptyHint")} />
      ) : (
        <ResourceTable caption={t("servers.cron.title")} rows={items}
          columns={columns} rowKey={(row) => row.id} />
      )}

      {creating ? (
        <CronDialog
          entry={null}
          busy={save.isPending}
          onSubmit={(payload) => save.mutate(payload)}
          onClose={() => setCreating(false)}
        />
      ) : null}

      {editing ? (
        <CronDialog
          entry={editing}
          busy={save.isPending}
          onSubmit={(payload) => save.mutate(payload)}
          onClose={() => setEditing(null)}
        />
      ) : null}

      {pendingDelete ? (
        <ConfirmDialog
          title={t("servers.cron.deleteTitle")}
          message={`${t("servers.cron.deleteConfirm")} ${pendingDelete.name}`}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(pendingDelete.id)}
          onClose={() => setPendingDelete(null)}
        />
      ) : null}
    </WorkspaceSection>
  );
}
