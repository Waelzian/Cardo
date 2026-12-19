import { useState } from "react";
import { errorMessage, fieldError, workspacesApi, type ProjectSummary } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

type Props = {
  project: ProjectSummary | null;
  onClose: () => void;
  onSaved: () => void;
};

export function ProjectFormDialog({ project, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [slug, setSlug] = useState(project?.slug ?? "");
  const [name, setName] = useState(project?.name ?? "");
  const [description, setDescription] = useState(project?.description ?? "");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  async function submit() {
    const trimmedName = name.trim();
    const trimmedSlug = slug.trim().toLowerCase();
    if (!trimmedName || (!project && !trimmedSlug)) {
      setError(new Error(t("workspaces.invalidForm")));
      return;
    }

    setBusy(true);
    setError(null);
    try {
      const desc = description.trim() || null;
      if (project) {
        await workspacesApi.updateProject(project.id, { name: trimmedName, description: desc });
      } else {
        await workspacesApi.createProject({ slug: trimmedSlug, name: trimmedName, description: desc });
      }

      notify("success", t(project ? "workspaces.projectSaved" : "workspaces.projectCreated"));
      onSaved();
    } catch (err) {
      setError(err);
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      title={t(project ? "workspaces.editProject" : "workspaces.newProject")}
      onClose={busy ? () => undefined : onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={busy} onClick={() => void submit()}>{t("common.save")}</Button>
        </>
      }
    >
      <div className="f-form-grid">
        {!project ? (
          <FormField
            id="project-slug"
            label={t("workspaces.slug")}
            hint={t("workspaces.slugHint")}
            error={fieldError(error, "slug")}
          >
            <Input value={slug} onChange={(event) => setSlug(event.target.value)} maxLength={48} />
          </FormField>
        ) : null}

        <FormField id="project-name" label={t("workspaces.name")} error={fieldError(error, "name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} maxLength={100} />
        </FormField>

        <FormField id="project-desc" label={t("workspaces.description")}>
          <Input value={description} onChange={(event) => setDescription(event.target.value)} maxLength={500} />
        </FormField>

        {error && !fieldError(error, "slug") && !fieldError(error, "name") ? (
          <p className="f-form-error f-span-2" role="alert">{errorMessage(error)}</p>
        ) : null}
      </div>
    </Modal>
  );
}
