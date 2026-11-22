import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { applicationsApi, errorMessage, fieldError, gatewayResourcesApi } from "@/api";
import type { GatewayApplication } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

export function ApplicationFormDialog({
  deploymentId,
  application,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  application: GatewayApplication | null;
  onClose: () => void;
  onSaved: (application: GatewayApplication) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(application?.name ?? "");
  const [description, setDescription] = useState(application?.description ?? "");
  const [resourceIdentifier, setResourceIdentifier] = useState(
    application?.resourceIdentifier ?? "",
  );
  const [enabled, setEnabled] = useState(application?.enabled ?? true);
  const [error, setError] = useState<unknown>(null);

  const resources = useQuery({
    queryKey: ["gateway-resources"],
    queryFn: gatewayResourcesApi.list,
    staleTime: 60_000,
  });

  const mutation = useMutation({
    mutationFn: () => {
      const payload = {
        name: name.trim(),
        description: description.trim() || null,
        resourceIdentifier: resourceIdentifier || null,
        enabled,
      };

      return application
        ? applicationsApi.update(application.id, {
            ...payload,
            version: application.version ?? "",
          })
        : applicationsApi.create(deploymentId, payload);
    },
    onSuccess: (saved) => {
      notify(
        "success",
        t(application ? "gateway.applications.updated" : "gateway.applications.created"),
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
      title={t(application ? "gateway.applications.form.edit" : "gateway.applications.form.create")}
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
          label={t("common.name")}
          htmlFor="gateway-app-name"
          error={fieldError(error, "name")}
        >
          <div className="field">
            <input
              id="gateway-app-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              autoFocus
            />
          </div>
        </Field>

        <Field label={t("common.description")} htmlFor="gateway-app-description">
          <div className="field field-area">
            <textarea
              id="gateway-app-description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>
        </Field>

        <Field
          label={t("gateway.applications.table.resource")}
          htmlFor="gateway-app-resource"
          hint={t("gateway.applications.form.resourceHint")}
          error={fieldError(error, "resourceIdentifier")}
        >
          <div className="field">
            <select
              id="gateway-app-resource"
              value={resourceIdentifier}
              onChange={(event) => setResourceIdentifier(event.target.value)}
            >
              <option value="">{t("gateway.applications.noResource")}</option>
              {(resources.data ?? [])
                .filter((resource) => resource.enabled)
                .map((resource) => (                  <option key={resource.identifier} value={resource.identifier}>
                    {resource.displayName}
                  </option>
                ))}
            </select>
          </div>
        </Field>

        <label className="check">
          <input
            type="checkbox"
            checked={enabled}
            onChange={(event) => setEnabled(event.target.checked)}
          />
          <span>
            {t("common.enabled")}
            <br />
            <span className="hint">{t("gateway.applications.form.enabledHint")}</span>
          </span>
        </label>
      </div>
    </Modal>
  );
}
