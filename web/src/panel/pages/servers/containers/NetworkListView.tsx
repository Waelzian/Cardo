import { useMutation, useQuery } from "@tanstack/react-query";
import { Plus, RefreshCw, Trash2 } from "lucide-react";
import { useState } from "react";
import { errorMessage, serversContainersApi } from "@/panel/api";
import type { Server, ServerNetworkSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import "../../apps/ExposeToGatewayDialog.css";

export function NetworkListView({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const canOperate = hasPermission(user, "servers.operate")
    && server.status === "active"
    && !server.readOnly;
  const [createOpen, setCreateOpen] = useState(false);
  const [name, setName] = useState("");
  const [driver, setDriver] = useState("bridge");
  const [subnet, setSubnet] = useState("");
  const [gateway, setGateway] = useState("");
  const [remove, setRemove] = useState<ServerNetworkSummary | null>(null);

  const list = useQuery({
    queryKey: ["container-networks", server.id],
    queryFn: () => serversContainersApi.networks.list(server.id),
    refetchInterval: 20_000,
  });

  const create = useMutation({
    mutationFn: () => serversContainersApi.networks.create(server.id, {
      name: name.trim(),
      driver,
      subnet: subnet.trim() || null,
      gateway: gateway.trim() || null,
    }),
    onSuccess: () => {
      notify("success", t("containers.networks.created"));
      setCreateOpen(false); setName(""); setSubnet(""); setGateway("");
      void list.refetch();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const prune = useMutation({
    mutationFn: () => serversContainersApi.networks.prune(server.id),
    onSuccess: (result) => { notify("success", result.message); void list.refetch(); },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const destroy = useMutation({
    mutationFn: () => serversContainersApi.networks.remove(server.id, remove!.name),
    onSuccess: () => { notify("success", t("containers.networks.removed")); setRemove(null); void list.refetch(); },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (list.isLoading) return <TableSkeleton label={t("common.loading")} rows={5} />;

  const items = list.data ?? [];

  return (
    <div className="f-stack">
      <div className="containers-toolbar">
        <span className="f-field__hint">{t("containers.networks.count", { count: items.length })}</span>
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
        <EmptyState title={t("containers.networks.empty")} />
      ) : (
        <div className="containers-table" role="table">
          <div className="containers-row containers-row--5 containers-row--head" role="row">
            <span role="columnheader">{t("containers.networks.name")}</span>
            <span role="columnheader">{t("containers.networks.driver")}</span>
            <span role="columnheader">{t("containers.networks.subnet")}</span>
            <span role="columnheader">{t("containers.networks.containers")}</span>
            <span role="columnheader" className="containers-row__actions">{t("servers.actions")}</span>
          </div>
          {items.map((network) => (
            <div key={network.id} className="containers-row containers-row--5" role="row">
              <span role="cell" className="mono containers-image" title={network.name}>{network.name}{network.internal ? " (internal)" : ""}</span>
              <span role="cell" className="mono">{network.driver}</span>
              <span role="cell" className="mono">{network.subnet || "—"}{network.gateway ? ` · ${network.gateway}` : ""}</span>
              <span role="cell" className="mono containers-image" title={network.containers.map((c) => c.name).join(", ")}>
                {network.containers.length === 0 ? "—" : network.containers.map((c) => c.name).join(", ")}
              </span>
              <span role="cell" className="containers-row__actions">
                <button type="button" className="node-app__action" title={t("containers.action.remove")}
                  aria-label={t("containers.action.remove")} disabled={!canOperate || network.containers.length > 0}
                  onClick={() => setRemove(network)}>
                  <Trash2 size={15} aria-hidden="true" />
                </button>
              </span>
            </div>
          ))}
        </div>
      )}

      {createOpen ? (
        <Modal title={t("containers.networks.createTitle")} onClose={() => setCreateOpen(false)}
          footer={(
            <>
              <Button variant="quiet" onClick={() => setCreateOpen(false)}>{t("common.cancel")}</Button>
              <Button variant="primary" busy={create.isPending} disabled={!name.trim()}
                onClick={() => create.mutate()}>{t("common.create")}</Button>
            </>
          )}>
          <div className="f-stack">
            <FormField id="network-name" label={t("containers.networks.name")} required>
              <Input value={name} placeholder="app-net" onChange={(event) => setName(event.target.value)} />
            </FormField>
            <FormField id="network-driver" label={t("containers.networks.driver")}>
              <Input value={driver} onChange={(event) => setDriver(event.target.value)} />
            </FormField>
            <div className="expose-pair">
              <FormField id="network-subnet" label={t("containers.networks.subnet")} hint={t("containers.networks.subnetHint")}>
                <Input value={subnet} placeholder="172.30.0.0/24" onChange={(event) => setSubnet(event.target.value)} />
              </FormField>
              <FormField id="network-gateway" label={t("containers.networks.gateway")}>
                <Input value={gateway} placeholder="172.30.0.1" onChange={(event) => setGateway(event.target.value)} />
              </FormField>
            </div>
          </div>
        </Modal>
      ) : null}

      {remove ? (
        <ConfirmDialog
          title={t("containers.networks.removeTitle")}
          message={t("containers.networks.removeConfirm", { name: remove.name })}
          confirmLabel={t("common.delete")}
          busy={destroy.isPending}
          onConfirm={() => destroy.mutate()}
          onClose={() => setRemove(null)}
        />
      ) : null}
    </div>
  );
}
