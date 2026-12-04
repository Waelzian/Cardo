import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { applicationsApi, errorMessage, fieldError, gatewayResourcesApi } from "@/panel/api";
import type { GatewayApplication } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ApplicationFormDialog({ deploymentId, application, onClose, onSaved }: {
  deploymentId: string;
  application: GatewayApplication | null;
  onClose: () => void;
  onSaved: (application: GatewayApplication) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(application?.name ?? "");
  const [description, setDescription] = useState(application?.description ?? "");
  const [resourceIdentifier, setResourceIdentifier] = useState(application?.resourceIdentifier ?? "");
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
        ? applicationsApi.update(application.id, { ...payload, version: application.version ?? "" })
        : applicationsApi.create(deploymentId, payload);
    },
    onSuccess: (saved) => {
      notify("success", t(application ? "gateway.applications.updated" : "gateway.applications.created"));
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
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!name.trim()}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField id="gateway-app-name" label={t("common.name")} required error={fieldError(error, "name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} autoFocus />
        </FormField>

        <FormField id="gateway-app-description" label={t("common.description")}>
          <Textarea value={description} onChange={(event) => setDescription(event.target.value)} />
        </FormField>

        <FormField
          id="gateway-app-resource"
          label={t("gateway.applications.table.resource")}
          hint={t("gateway.applications.form.resourceHint")}
          error={fieldError(error, "resourceIdentifier")}
        >
          <Select value={resourceIdentifier} onChange={(event) => setResourceIdentifier(event.target.value)}>
            <option value="">{t("gateway.applications.noResource")}</option>
            {(resources.data ?? []).filter((resource) => resource.enabled).map((resource) => (
              <option key={resource.identifier} value={resource.identifier}>{resource.displayName}</option>
            ))}
          </Select>
        </FormField>

        <FormField id="gateway-app-enabled" label={t("common.enabled")}
          hint={t("gateway.applications.form.enabledHint")}>
          <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
        </FormField>
      </div>

      {error && !fieldError(error, "name") && !fieldError(error, "resourceIdentifier") ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </Modal>
  );
}
