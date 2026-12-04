import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { environmentsApi, errorMessage, fieldError } from "@/panel/api";
import type { GatewayEnvironment } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function EnvironmentFormDialog({ environment, onClose, onSaved }: {
  environment: GatewayEnvironment | null;
  onClose: () => void;
  onSaved: (environment: GatewayEnvironment) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(environment?.name ?? "");
  const [description, setDescription] = useState(environment?.description ?? "");
  const [sortOrder, setSortOrder] = useState(environment?.sortOrder ?? 0);
  const [error, setError] = useState<unknown>(null);

  const mutation = useMutation({
    mutationFn: () => environment
      ? environmentsApi.update(environment.id, {
          name: name.trim(),
          description: description.trim() || null,
          sortOrder,
          version: environment.version ?? "",
        })
      : environmentsApi.create({
          name: name.trim(),
          description: description.trim() || null,
          sortOrder,
        }),
    onSuccess: (saved) => {
      notify("success", t(environment ? "gateway.environments.updated" : "gateway.environments.created"));
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(environment ? "gateway.environments.editEnvTitle" : "gateway.environments.createEnvTitle")}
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
        <FormField id="gateway-env-name" label={t("gateway.environments.name")} required error={fieldError(error, "name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} autoFocus />
        </FormField>
        <FormField id="gateway-env-description" label={t("gateway.environments.description")}>
          <Textarea value={description} onChange={(event) => setDescription(event.target.value)} />
        </FormField>
        <FormField id="gateway-env-sort" label={t("gateway.environments.sortOrder")}>
          <Input type="number" value={sortOrder}
            onChange={(event) => setSortOrder(Number(event.target.value) || 0)} />
        </FormField>
      </div>
      {error && !fieldError(error, "name") ? <p className="f-form-error" role="alert">{errorMessage(error)}</p> : null}
    </Modal>
  );
}
