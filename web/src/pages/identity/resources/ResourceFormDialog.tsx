import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, fieldError, resourcesApi } from "@/api";
import type { ResourceDetail } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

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
  const [lifetime, setLifetime] = useState(
    resource?.accessTokenLifetimeSeconds?.toString() ?? "",
  );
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
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => mutation.mutate()}
            disabled={mutation.isPending || !displayName.trim() || (!resource && !identifier.trim())}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field
          label={t("resources.identifier")}
          htmlFor="resource-identifier"
          error={fieldError(error, "identifier")}
          hint={resource ? undefined : t("resources.identifierHint")}
        >
          <div className="field">
            <input
              id="resource-identifier"
              value={identifier}
              onChange={(event) => setIdentifier(event.target.value)}
              disabled={Boolean(resource)}
              autoComplete="off"
            />
          </div>
        </Field>

        <Field
          label={t("common.displayName")}
          htmlFor="resource-name"
          error={fieldError(error, "displayName")}
        >
          <div className="field">
            <input
              id="resource-name"
              value={displayName}
              onChange={(event) => setDisplayName(event.target.value)}
            />
          </div>
        </Field>

        <Field label={t("common.description")} htmlFor="resource-description" className="span-2">
          <div className="field field-area">
            <textarea
              id="resource-description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>
        </Field>

        <Field label={t("resources.accessTokenLifetime")} htmlFor="resource-lifetime">
          <div className="field">
            <input
              id="resource-lifetime"
              type="number"
              min={1}
              value={lifetime}
              onChange={(event) => setLifetime(event.target.value)}
            />
          </div>
        </Field>

        <div className="field-group">
          <label className="check">
            <input
              type="checkbox"
              checked={enabled}
              onChange={(event) => setEnabled(event.target.checked)}
            />
            <span>{t("common.enabled")}</span>
          </label>
          <label className="check">
            <input
              type="checkbox"
              checked={includeEmail}
              onChange={(event) => setIncludeEmail(event.target.checked)}
            />
            <span>{t("resources.includeEmail")}</span>
          </label>
          <label className="check">
            <input
              type="checkbox"
              checked={includeGroups}
              onChange={(event) => setIncludeGroups(event.target.checked)}
            />
            <span>{t("resources.includeGroups")}</span>
          </label>
        </div>
      </div>

      {error && !fieldError(error, "identifier") && !fieldError(error, "displayName") ? (
        <div className="notice notice--error" role="alert" style={{ marginTop: 14 }}>
          {errorMessage(error)}
        </div>
      ) : null}
    </Modal>
  );
}
