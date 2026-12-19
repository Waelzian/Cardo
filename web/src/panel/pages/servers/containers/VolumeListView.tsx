import { useMutation, useQuery } from "@tanstack/react-query";
import { Plus, RefreshCw, Trash2 } from "lucide-react";
import { useState } from "react";
import { errorMessage, serversContainersApi } from "@/panel/api";
import type { Server, ServerVolumeSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";

export function VolumeListView({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const canOperate = hasPermission(user, "servers.operate")
    && server.status === "active"
    && !server.readOnly;
  const [createOpen, setCreateOpen] = useState(false);
  const [name, setName] = useState("");
  const [driver, setDriver] = useState("local");
  const [remove, setRemove] = useState<ServerVolumeSummary | null>(null);

  const list = useQuery({
    queryKey: ["container-volumes", server.id],
    queryFn: () => serversContainersApi.volumes.list(server.id),
    refetchInterval: 20_000,
  });

  const create = useMutation({
    mutationFn: () => serversContainersApi.volumes.create(server.id, { name: name.trim(), driver }),
    onSuccess: () => { notify("success", t("containers.volumes.created")); setCreateOpen(false); setName(""); void list.refetch(); },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const prune = useMutation({
    mutationFn: () => serversContainersApi.volumes.prune(server.id),
    onSuccess: (result) => { notify("success", result.message); void list.refetch(); },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const destroy = useMutation({
    mutationFn: () => serversContainersApi.volumes.remove(server.id, remove!.name),
    onSuccess: () => { notify("success", t("containers.volumes.removed")); setRemove(null); void list.refetch(); },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (list.isLoading) return <TableSkeleton label={t("common.loading")} rows={5} />;

  const items = list.data ?? [];

  return (
    <div className="f-stack">
      <div className="containers-toolbar">
        <span className="f-field__hint">{t("containers.volumes.count", { count: items.length })}</span>
        <span className="containers-toolbar__actions">
          <Button size="small" variant="quiet" onClick={() => { void list.refetch(); }}>
            <RefreshCw size={14} aria-hidden="true" />{t("common.refresh")}
          </Button>
          <Button size="small" variant="secondary" disabled={!canOperate} onClick={() => setCreateOpen(true)}>
            <Plus size={14} aria-hidden="true" />{t("common.create")}
          </Button>
          <Button size="small" variant="quiet" disabled={!canOperate} busy={prune.isPending}
            onClick={() => prune.mutate()}>{t("containers.prune")}</Button>
        </span>
      </div>

      {items.length === 0 ? (
        <EmptyState title={t("containers.volumes.empty")} />
      ) : (
        <div className="containers-table" role="table">
          <div className="containers-row containers-row--5 containers-row--head" role="row">
            <span role="columnheader">{t("containers.volumes.name")}</span>
            <span role="columnheader">{t("containers.volumes.driver")}</span>
            <span role="columnheader">{t("containers.volumes.usedBy")}</span>
            <span role="columnheader">{t("containers.volumes.mountpoint")}</span>
            <span role="columnheader" className="containers-row__actions">{t("servers.actions")}</span>
          </div>
          {items.map((volume) => (
            <div key={volume.name} className="containers-row containers-row--5" role="row">
              <span role="cell" className="mono containers-image" title={volume.name}>{volume.name}</span>
              <span role="cell" className="mono">{volume.driver}</span>
              <span role="cell" className="mono">{volume.refCount > 0 ? volume.usedBy.join(", ") : "—"}</span>
              <span role="cell" className="mono containers-image" title={volume.mountpoint}>{volume.mountpoint}</span>
              <span role="cell" className="containers-row__actions">
                <button type="button" className="node-app__action" title={t("containers.action.remove")}
                  aria-label={t("containers.action.remove")} disabled={!canOperate || volume.refCount > 0}
                  onClick={() => setRemove(volume)}>
                  <Trash2 size={15} aria-hidden="true" />
                </button>
              </span>
            </div>
          ))}
        </div>
      )}

      {createOpen ? (
        <Modal title={t("containers.volumes.createTitle")} onClose={() => setCreateOpen(false)}
          footer={(
            <>
              <Button variant="quiet" onClick={() => setCreateOpen(false)}>{t("common.cancel")}</Button>
              <Button variant="primary" busy={create.isPending} disabled={!name.trim()}
                onClick={() => create.mutate()}>{t("common.create")}</Button>
            </>
          )}>
          <div className="f-stack">
            <FormField id="volume-name" label={t("containers.volumes.name")} required>
              <Input value={name} placeholder="app-data" onChange={(event) => setName(event.target.value)} />
            </FormField>
            <FormField id="volume-driver" label={t("containers.volumes.driver")}>
              <Input value={driver} onChange={(event) => setDriver(event.target.value)} />
            </FormField>
          </div>
        </Modal>
      ) : null}

      {remove ? (
        <ConfirmDialog
          title={t("containers.volumes.removeTitle")}
          message={t("containers.volumes.removeConfirm", { name: remove.name })}
          confirmLabel={t("common.delete")}
          busy={destroy.isPending}
          onConfirm={() => destroy.mutate()}
          onClose={() => setRemove(null)}
        />
      ) : null}
    </div>
  );
}
