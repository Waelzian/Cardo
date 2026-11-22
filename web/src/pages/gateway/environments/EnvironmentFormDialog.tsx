import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { environmentsApi, errorMessage, fieldError } from "@/api";
import type { GatewayEnvironment } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

export function EnvironmentFormDialog({
  environment,
  onClose,
  onSaved,
}: {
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
    mutationFn: () =>
      environment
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
      notify(
        "success",
        t(environment ? "gateway.environments.updated" : "gateway.environments.created"),
      );
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(
        environment ? "gateway.environments.editEnvTitle" : "gateway.environments.createEnvTitle",
      )}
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
        <Field
          label={t("gateway.environments.name")}
          htmlFor="gateway-env-name"
          error={fieldError(error, "name")}
        >
          <div className="field">
            <input
              id="gateway-env-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              autoFocus
            />
          </div>
        </Field>

        <Field label={t("gateway.environments.description")} htmlFor="gateway-env-description">
          <div className="field field-area">
            <textarea
              id="gateway-env-description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>
        </Field>

        <Field label={t("gateway.environments.sortOrder")} htmlFor="gateway-env-sort">
          <div className="field">
            <input
              id="gateway-env-sort"
              type="number"
              value={sortOrder}
              onChange={(event) => setSortOrder(Number(event.target.value) || 0)}
            />
          </div>
        </Field>
      </div>
    </Modal>
  );
}
