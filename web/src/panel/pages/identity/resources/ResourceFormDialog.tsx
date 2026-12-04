import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, fieldError, resourcesApi } from "@/panel/api";
import type { ResourceDetail } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

type Props = {
  resource: ResourceDetail | null;
  onClose: () => void;
  onSaved: (resource: ResourceDetail) => void;
};

export function ResourceFormDialog({ resource, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const summary = resource?.summary;

  const [identifier, setIdentifier] = useState(summary?.identifier ?? "");
  const [displayName, setDisplayName] = useState(summary?.displayName ?? "");
  const [description, setDescription] = useState(resource?.description ?? "");
  const [enabled, setEnabled] = useState(summary?.enabled ?? true);
  const [lifetime, setLifetime] = useState(resource?.accessTokenLifetimeSeconds?.toString() ?? "");
  const [includeEmail, setIncludeEmail] = useState(resource?.includeEmailClaim ?? false);
  const [includeGroups, setIncludeGroups] = useState(resource?.includeGroupsClaim ?? false);
  const [error, setError] = useState<unknown>(null);

  const mutation = useMutation({
    mutationFn: () => {
      const payload = {
        displayName: displayName.trim(),
        description: description.trim() || null,
        enabled,
        accessTokenLifetimeSeconds: lifetime.trim() ? Number(lifetime) : null,
        includeEmailClaim: includeEmail,
        includeGroupsClaim: includeGroups,
      };

      return resource
        ? resourcesApi.update(resource.summary.id, payload)
        : resourcesApi.create({ ...payload, identifier: identifier.trim() });
    },
    onSuccess: (saved) => {
      notify("success", resource ? t("resources.updated") : t("resources.created"));
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={resource ? t("resources.editTitle") : t("resources.createTitle")}
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!displayName.trim() || (!resource && !identifier.trim())}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField
          id="resource-identifier"
          label={t("resources.identifier")}
          required={!resource}
          error={fieldError(error, "identifier")}
          hint={resource ? undefined : t("resources.identifierHint")}
        >
          <Input value={identifier} onChange={(event) => setIdentifier(event.target.value)}
            disabled={Boolean(resource)} autoComplete="off" autoFocus={!resource} />
        </FormField>

        <FormField id="resource-name" label={t("common.displayName")} required error={fieldError(error, "displayName")}>
          <Input value={displayName} onChange={(event) => setDisplayName(event.target.value)} />
        </FormField>

        <FormField id="resource-description" label={t("common.description")} className="f-span-2">
          <Textarea value={description} onChange={(event) => setDescription(event.target.value)} />
        </FormField>

        <FormField id="resource-lifetime" label={t("resources.accessTokenLifetime")}>
          <Input type="number" min={1} value={lifetime} onChange={(event) => setLifetime(event.target.value)} />
        </FormField>

        <FormField id="resource-enabled" label={t("common.enabled")}>
          <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
        </FormField>

        <FormField id="resource-email" label={t("resources.includeEmail")}>
          <Checkbox checked={includeEmail} onChange={(event) => setIncludeEmail(event.target.checked)} />
        </FormField>

        <FormField id="resource-groups" label={t("resources.includeGroups")}>
          <Checkbox checked={includeGroups} onChange={(event) => setIncludeGroups(event.target.checked)} />
        </FormField>
      </div>

      {error && !fieldError(error, "identifier") && !fieldError(error, "displayName") ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </Modal>
  );
}
