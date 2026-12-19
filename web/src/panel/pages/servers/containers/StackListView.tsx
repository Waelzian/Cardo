import { useMutation, useQuery } from "@tanstack/react-query";
import { FileCode, Play, RefreshCw, Square, Trash2 } from "lucide-react";
import { useState } from "react";
import { errorMessage, serversContainersApi } from "@/panel/api";
import type { Server, ServerStackSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { containerStateLabel, containerStateTone } from "./containerFormat";

const SAMPLE = `services:
  web:
    image: nginx:1.27-alpine
    ports:
      - "8080:80"
    volumes:
      - web-data:/usr/share/nginx/html
volumes:
  web-data: {}
`;

export function StackListView({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const canOperate = hasPermission(user, "servers.operate")
    && server.status === "active"
    && !server.readOnly;
  const [editor, setEditor] = useState<{ name: string; yaml: string; isEdit?: boolean } | null>(null);
  const [warnings, setWarnings] = useState<string[]>([]);
  const [remove, setRemove] = useState<ServerStackSummary | null>(null);

  const list = useQuery({
    queryKey: ["container-stacks", server.id],
    queryFn: () => serversContainersApi.stacks.list(server.id),
    refetchInterval: 20_000,
  });

  const deploy = useMutation({
    mutationFn: () => serversContainersApi.stacks.deploy(server.id, editor!.name.trim(), {
      yaml: editor!.yaml,
      purgeVolumes: false,
    }),
    onSuccess: (stack) => {
      notify("success", t("containers.stacks.deployed", { name: stack.name }));
      setEditor(null);
      setWarnings([]);
      void list.refetch();
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const validate = useMutation({
    mutationFn: () => serversContainersApi.stacks.validate(server.id, editor!.yaml),
    onSuccess: (result) => {
      setWarnings(result.warnings);
      notify(result.warnings.length === 0 ? "success" : "info",
        result.warnings.length === 0 ? t("containers.stacks.valid") : result.warnings[0]);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const act = useMutation({
    mutationFn: (input: { name: string; action: "start" | "stop" }) =>
      serversContainersApi.stacks.action(server.id, input.name, input.action),
    onSuccess: (result) => { notify("success", result.message); void list.refetch(); },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const destroy = useMutation({
    mutationFn: () => serversContainersApi.stacks.action(server.id, remove!.name, "remove", true),
    onSuccess: () => { notify("success", t("containers.stacks.removed")); setRemove(null); void list.refetch(); },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (list.isLoading) return <TableSkeleton label={t("common.loading")} rows={3} />;

  const items = list.data ?? [];

  return (
    <div className="f-stack">
      <div className="containers-toolbar">
        <span className="f-field__hint">{t("containers.stacks.count", { count: items.length })}</span>
        <span className="containers-toolbar__actions">
          <Button size="small" variant="quiet" onClick={() => { void list.refetch(); }}>
            <RefreshCw size={14} aria-hidden="true" />{t("common.refresh")}
          </Button>
          <Button size="small" variant="secondary" disabled={!canOperate}
            onClick={() => setEditor({ name: "", yaml: SAMPLE })}>
            <FileCode size={14} aria-hidden="true" />{t("containers.stacks.new")}
          </Button>
        </span>
      </div>

      {items.length === 0 ? (
        <EmptyState title={t("containers.stacks.empty")} description={t("containers.stacks.emptyHint")} />
      ) : (
        <ul className="stack-list">
          {items.map((stack) => (
            <li key={stack.name} className="stack-card">
              <div className="stack-card__head">
                <div>
                  <h3>{stack.name}</h3>
                  <p className="f-field__hint">
                    {t("containers.stacks.running", { running: stack.running, total: stack.total })}
                  </p>
                </div>
                <div className="stack-card__actions">
                  <Button size="small" variant="quiet" disabled={!canOperate}
                    onClick={() => act.mutate({ name: stack.name, action: "stop" })}>
                    <Square size={13} aria-hidden="true" />{t("apps.operation.stop")}
                  </Button>
                  <Button size="small" variant="quiet" disabled={!canOperate}
                    onClick={() => act.mutate({ name: stack.name, action: "start" })}>
                    <Play size={13} aria-hidden="true" />{t("apps.operation.start")}
                  </Button>
                  <Button size="small" variant="quiet" disabled={!canOperate}
                    onClick={() => setEditor({ name: stack.name, yaml: "", isEdit: true })}>
                    {t("common.edit")}
                  </Button>
                  <Button size="small" variant="danger" disabled={!canOperate}
                    onClick={() => setRemove(stack)}>
                    <Trash2 size={14} aria-hidden="true" />{t("common.delete")}
                  </Button>
                </div>
              </div>
              <ul className="stack-card__services">
                {stack.services.map((service) => (
                  <li key={service.name}>
                    <span className="mono">{service.name}</span>
                    <span className="mono f-field__hint">{service.image}</span>
                    {service.containers.map((container) => (
                      <StatusBadge key={container.id}
                        tone={containerStateTone(container.state)}>
                        {container.name}: {containerStateLabel(container.state, lang)}
                      </StatusBadge>
                    ))}
                  </li>
                ))}
              </ul>
            </li>
          ))}
        </ul>
      )}

      {editor ? (
        <Modal title={t("containers.stacks.editor")} wide onClose={() => { setEditor(null); setWarnings([]); }}
          footer={(
            <>
              <Button variant="quiet" onClick={() => { setEditor(null); setWarnings([]); }}>{t("common.cancel")}</Button>
              <Button variant="secondary" busy={validate.isPending} onClick={() => validate.mutate()}>
                {t("containers.stacks.validate")}
              </Button>
              <Button variant="primary" busy={deploy.isPending}
                disabled={!editor.name.trim() || !editor.yaml.trim()}
                onClick={() => deploy.mutate()}>
                {t("containers.stacks.deploy")}
              </Button>
            </>
          )}>
          <div className="f-stack">
            <FormField id="stack-name" label={t("containers.stacks.name")} required
              hint={t("containers.stacks.nameHint")}>
              <Input value={editor.name} placeholder="shop"
                onChange={(event) => setEditor({ ...editor, name: event.target.value })} />
            </FormField>
            {editor.isEdit ? (
              <p className="f-notice" role="status">{t("containers.stacks.editHint")}</p>
            ) : null}
            <FormField id="stack-yaml" label={t("containers.stacks.yamlLabel")} required>
              <textarea className="mono containers-yaml" rows={16} spellCheck={false}
                value={editor.yaml}
                onChange={(event) => setEditor({ ...editor, yaml: event.target.value })} />
            </FormField>
            {warnings.length > 0 ? (
              <ul className="f-field__hint">{warnings.map((warning) => <li key={warning}>{warning}</li>)}</ul>
            ) : null}
          </div>
        </Modal>
      ) : null}

      {remove ? (
        <ConfirmDialog
          title={t("containers.stacks.removeTitle")}
          message={t("containers.stacks.removeConfirm", { name: remove.name })}
          confirmLabel={t("common.delete")}
          busy={destroy.isPending}
          onConfirm={() => destroy.mutate()}
          onClose={() => setRemove(null)}
        />
      ) : null}
    </div>
  );
}
