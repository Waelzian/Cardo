import { useMutation, useQuery } from "@tanstack/react-query";
import { Download, RefreshCw, Trash2 } from "lucide-react";
import { useState } from "react";
import { errorMessage, serversContainersApi } from "@/panel/api";
import type { Server, ServerImageSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { formatBytes } from "../serverFormat";
import { hasPermission } from "@/shared/lib/permissions";
import "../../apps/ExposeToGatewayDialog.css";

export function ImageListView({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const canOperate = hasPermission(user, "servers.operate")
    && server.status === "active"
    && !server.readOnly;
  const [pullOpen, setPullOpen] = useState(false);
  const [reference, setReference] = useState("");
  const [registry, setRegistry] = useState("");
  const [username, setUsername] = useState("");
  const [password, setPassword] = useState("");
  const [remove, setRemove] = useState<ServerImageSummary | null>(null);

  const list = useQuery({
    queryKey: ["container-images", server.id],
    queryFn: () => serversContainersApi.images.list(server.id),
    refetchInterval: 20_000,
  });

  const refresh = useMutation({
    mutationFn: () => serversContainersApi.images.pull(server.id, {
      reference: reference.trim(),
      registryServer: registry.trim() || null,
      username: username.trim() || null,
      password: password || null,
    }),
    onSuccess: (result) => {
      notify("success", result.message || t("containers.images.pulled"));
      setPullOpen(false);
      setReference("");
      setPassword("");
      void list.refetch();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const prune = useMutation({
    mutationFn: () => serversContainersApi.images.prune(server.id),
    onSuccess: (result) => { notify("success", result.message); void list.refetch(); },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const destroy = useMutation({
    mutationFn: () => serversContainersApi.images.remove(server.id, remove!.tags[0] ?? remove!.id),
    onSuccess: () => { notify("success", t("containers.images.removed")); setRemove(null); void list.refetch(); },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (list.isLoading) return <TableSkeleton label={t("common.loading")} rows={5} />;

  const items = list.data ?? [];

  return (
    <div className="f-stack">
      <div className="containers-toolbar">
        <span className="f-field__hint">{t("containers.images.count", { count: items.length })}</span>
        <span className="containers-toolbar__actions">
          <Button size="small" variant="quiet" onClick={() => { void list.refetch(); }}>
            <RefreshCw size={14} aria-hidden="true" />{t("common.refresh")}
          </Button>
          <Button size="small" variant="secondary" disabled={!canOperate} onClick={() => setPullOpen(true)}>
            <Download size={14} aria-hidden="true" />{t("containers.images.pull")}
          </Button>
          <Button size="small" variant="quiet" disabled={!canOperate} busy={prune.isPending}
            onClick={() => prune.mutate()}>{t("containers.prune")}</Button>
        </span>
      </div>

      {items.length === 0 ? (
        <EmptyState title={t("containers.images.empty")} />
      ) : (
        <div className="containers-table" role="table">
          <div className="containers-row containers-row--5 containers-row--head" role="row">
            <span role="columnheader">{t("containers.images.tag")}</span>
            <span role="columnheader">{t("containers.images.size")}</span>
            <span role="columnheader">{t("containers.images.created")}</span>
            <span role="columnheader">{t("containers.images.used")}</span>
            <span role="columnheader" className="containers-row__actions">{t("servers.actions")}</span>
          </div>
          {items.map((image) => (
            <div key={image.id} className="containers-row containers-row--5" role="row">
              <span role="cell" className="mono containers-image" title={image.id}>
                {image.tags.length === 0 ? "<none>" : image.tags.join(", ")}
              </span>
              <span role="cell" className="mono">{formatBytes(image.size)}</span>
              <span role="cell" className="mono">{formatDateTime(new Date(image.createdAt * 1000).toISOString(), lang)}</span>
              <span role="cell" className="mono">{image.containers}</span>
              <span role="cell" className="containers-row__actions">
                <button type="button" className="node-app__action" title={t("containers.action.remove")}
                  aria-label={t("containers.action.remove")} disabled={!canOperate}
                  onClick={() => setRemove(image)}>
                  <Trash2 size={15} aria-hidden="true" />
                </button>
              </span>
            </div>
          ))}
        </div>
      )}

      {pullOpen ? (
        <Modal title={t("containers.images.pull")} onClose={() => setPullOpen(false)}
          footer={(
            <>
              <Button variant="quiet" onClick={() => setPullOpen(false)}>{t("common.cancel")}</Button>
              <Button variant="primary" busy={refresh.isPending} disabled={!reference.trim()}
                onClick={() => refresh.mutate()}>{t("containers.images.pull")}</Button>
            </>
          )}>
          <div className="f-stack">
            <FormField id="image-ref" label={t("containers.images.tag")} required>
              <Input value={reference} placeholder="nginx:1.27-alpine"
                onChange={(event) => setReference(event.target.value)} />
            </FormField>
            <FormField id="image-registry" label={t("containers.images.registry")} hint={t("containers.images.registryHint")}>
              <Input value={registry} placeholder="registry.example.com"
                onChange={(event) => setRegistry(event.target.value)} />
            </FormField>
            <div className="expose-pair">
              <FormField id="image-username" label={t("containers.images.username")}>
                <Input value={username} onChange={(event) => setUsername(event.target.value)} />
              </FormField>
              <FormField id="image-password" label={t("containers.images.password")}>
                <Input type="password" autoComplete="new-password" value={password} onChange={(event) => setPassword(event.target.value)} />
              </FormField>
            </div>
          </div>
        </Modal>
      ) : null}

      {remove ? (
        <ConfirmDialog
          title={t("containers.images.removeTitle")}
          message={t("containers.images.removeConfirm", { name: remove.tags[0] ?? remove.id.slice(0, 12) })}
          confirmLabel={t("common.delete")}
          busy={destroy.isPending}
          onConfirm={() => destroy.mutate()}
          onClose={() => setRemove(null)}
        />
      ) : null}
    </div>
  );
}
