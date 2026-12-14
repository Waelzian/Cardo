import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Pencil, Plus, Trash2 } from "lucide-react";
import { useState } from "react";
import { commandTemplatesApi, errorMessage } from "@/panel/api";
import type { ServerCommandTemplate } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { FormField, Input, Select, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { SERVER_ACTIONS, actionKey } from "../serverFormat";

type Draft = {
  name: string;
  category: string;
  action: string;
  defaultTarget: string;
  description: string;
};

const EMPTY: Draft = {
  name: "",
  category: "服务",
  action: "service.restart",
  defaultTarget: "",
  description: "",
};

/** 命令模板管理：创建/编辑/删除，供单台与批量下发复用。 */
export function TemplateManager({ onClose }: { onClose: () => void }) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [editing, setEditing] = useState<ServerCommandTemplate | null>(null);
  const [draft, setDraft] = useState<Draft | null>(null);
  const [pendingDelete, setPendingDelete] = useState<ServerCommandTemplate | null>(null);

  const templates = useQuery({
    queryKey: ["command-templates"],
    queryFn: () => commandTemplatesApi.list(),
  });

  const save = useMutation({
    mutationFn: () => {
      const payload = {
        name: draft!.name.trim(),
        category: draft!.category.trim(),
        action: draft!.action,
        defaultTarget: draft!.defaultTarget.trim() || null,
        description: draft!.description.trim() || null,
      };

      return editing
        ? commandTemplatesApi.update(editing.id, payload)
        : commandTemplatesApi.create(payload);
    },
    onSuccess: () => {
      notify("success", t("servers.templates.saved"));
      setDraft(null);
      setEditing(null);
      queryClient.invalidateQueries({ queryKey: ["command-templates"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const remove = useMutation({
    mutationFn: (id: string) => commandTemplatesApi.remove(id),
    onSuccess: () => {
      notify("success", t("servers.templates.deleted"));
      setPendingDelete(null);
      queryClient.invalidateQueries({ queryKey: ["command-templates"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const rows = templates.data ?? [];
  const columns: ResourceColumn<ServerCommandTemplate>[] = [
    { key: "name", label: t("servers.templates.name"), rowHeader: true, cell: (row) => row.name },
    { key: "category", label: t("servers.templates.category"), cell: (row) => row.category },
    { key: "action", label: t("servers.ops.action"), cell: (row) => t(actionKey(row.action)) },
    {
      key: "target",
      label: t("servers.ops.target"),
      cell: (row) => <span className="servers-mono">{row.defaultTarget || "—"}</span>,
    },
    {
      key: "actions",
      label: t("servers.actions"),
      cell: (row) => (
        <div className="workspace-inline-actions">
          <Button size="small" variant="quiet" onClick={() => {
            setEditing(row);
            setDraft({
              name: row.name,
              category: row.category,
              action: row.action,
              defaultTarget: row.defaultTarget ?? "",
              description: row.description ?? "",
            });
          }}>
            <Pencil size={14} aria-hidden="true" />{t("common.edit")}
          </Button>
          <Button size="small" variant="danger" onClick={() => setPendingDelete(row)}>
            <Trash2 size={14} aria-hidden="true" />{t("common.delete")}
          </Button>
        </div>
      ),
    },
  ];

  return (
    <Modal
      title={t("servers.templates.title")}
      wide
      onClose={draft ? () => undefined : onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("common.close")}</Button>}
    >
      {draft ? (
        <TemplateForm
          draft={draft}
          busy={save.isPending}
          editing={Boolean(editing)}
          onChange={setDraft}
          onSubmit={() => save.mutate()}
          onCancel={() => { setDraft(null); setEditing(null); }}
        />
      ) : (
        <>
          <div className="servers-toolbar">
            <span className="servers-toolbar-spacer" />
            <Button size="small" variant="primary" onClick={() => setDraft({ ...EMPTY })}>
              <Plus size={15} aria-hidden="true" />{t("servers.templates.create")}
            </Button>
          </div>
          {rows.length === 0 ? (
            <EmptyState title={t("servers.templates.empty")} />
          ) : (
            <ResourceTable caption={t("servers.templates.title")} rows={rows}
              columns={columns} rowKey={(row) => row.id} />
          )}
        </>
      )}

      {pendingDelete ? (
        <ConfirmDialog
          title={t("servers.templates.deleteTitle")}
          message={`${t("servers.templates.deleteConfirm")} ${pendingDelete.name}`}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(pendingDelete.id)}
          onClose={() => setPendingDelete(null)}
        />
      ) : null}
    </Modal>
  );
}

function TemplateForm({ draft, busy, editing, onChange, onSubmit, onCancel }: {
  draft: Draft;
  busy: boolean;
  editing: boolean;
  onChange: (draft: Draft) => void;
  onSubmit: () => void;
  onCancel: () => void;
}) {
  const { t } = useI18n();
  const valid = draft.name.trim().length > 0 && draft.category.trim().length > 0;

  return (
    <div className="f-stack">
      <div className="f-form-grid">
        <FormField id="template-name" label={t("servers.templates.name")} required>
          <Input value={draft.name} onChange={(event) => onChange({ ...draft, name: event.target.value })} />
        </FormField>
        <FormField id="template-category" label={t("servers.templates.category")} required>
          <Input value={draft.category}
            onChange={(event) => onChange({ ...draft, category: event.target.value })} />
        </FormField>
        <FormField id="template-action" label={t("servers.ops.action")}>
          <Select value={draft.action}
            onChange={(event) => onChange({ ...draft, action: event.target.value })}>
            {SERVER_ACTIONS.map((item) => (
              <option key={item} value={item}>{t(actionKey(item))}</option>
            ))}
          </Select>
        </FormField>
        <FormField id="template-target" label={t("servers.templates.defaultTarget")}>
          <Input value={draft.defaultTarget}
            onChange={(event) => onChange({ ...draft, defaultTarget: event.target.value })} />
        </FormField>
        <FormField id="template-description" label={t("servers.templates.description")} className="f-span-2">
          <Textarea value={draft.description}
            onChange={(event) => onChange({ ...draft, description: event.target.value })} />
        </FormField>
      </div>
      <div className="workspace-inline-actions">
        <Button variant="quiet" onClick={onCancel} disabled={busy}>{t("common.cancel")}</Button>
        <Button variant="primary" busy={busy} disabled={!valid} onClick={onSubmit}>
          {editing ? t("common.save") : t("common.create")}
        </Button>
      </div>
    </div>
  );
}
