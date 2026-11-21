import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, fieldError, groupsApi } from "@/api";
import type { Group } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

type Props = {
  group: Group | null;
  onClose: () => void;
  onSaved: (group: Group) => void;
};

export function GroupFormDialog({ group, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(group?.name ?? "");
  const [description, setDescription] = useState(group?.description ?? "");
  const [error, setError] = useState<unknown>(null);

  const mutation = useMutation({
    mutationFn: () =>
      group
        ? groupsApi.update(group.id, name.trim(), description.trim() || null)
        : groupsApi.create(name.trim(), description.trim() || null),
    onSuccess: (saved) => {
      notify("success", group ? t("groups.updated") : t("groups.created"));
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={group ? t("groups.editTitle") : t("groups.createTitle")}
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => mutation.mutate()}
            disabled={mutation.isPending || !name.trim()}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid form-grid--single">
        <Field label={t("groups.name")} htmlFor="group-name" error={fieldError(error, "name")}>
          <div className="field">
            <input
              id="group-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              autoFocus
            />
          </div>
        </Field>
        <Field label={t("common.description")} htmlFor="group-description">
          <div className="field field-area">
            <textarea
              id="group-description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>
        </Field>
      </div>
    </Modal>
  );
}
