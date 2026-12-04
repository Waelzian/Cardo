import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, fieldError, groupsApi } from "@/panel/api";
import type { Group } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!name.trim()}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField id="group-name" label={t("groups.name")} required error={fieldError(error, "name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} autoFocus />
        </FormField>
        <FormField id="group-description" label={t("common.description")}>
          <Textarea value={description} onChange={(event) => setDescription(event.target.value)} />
        </FormField>
      </div>
      {error && !fieldError(error, "name") ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </Modal>
  );
}
