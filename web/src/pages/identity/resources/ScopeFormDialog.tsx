import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, fieldError, resourcesApi, scopesApi } from "@/api";
import type { ScopeInfo } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

type Props = {
  resourceId?: string;
  scope?: ScopeInfo;
  onClose: () => void;
  onSaved: (scope: ScopeInfo) => void;
};

export function ScopeFormDialog({ resourceId, scope, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState(scope?.name ?? "");
  const [displayName, setDisplayName] = useState(scope?.displayName ?? "");
  const [description, setDescription] = useState(scope?.description ?? "");
  const [error, setError] = useState<unknown>(null);

  const mutation = useMutation({
    mutationFn: () => {
      if (scope) {
        return scopesApi.update(scope.id, displayName.trim(), description.trim() || null);
      }

      if (!resourceId) {
        throw new Error("missing resource");
      }

      return resourcesApi.createScope(
        resourceId,
        name.trim(),
        displayName.trim(),
        description.trim() || null,
      );
    },
    onSuccess: (saved) => {
      notify("success", scope ? t("resources.scopeUpdated") : t("resources.scopeCreated"));
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={scope ? t("resources.editScope") : t("resources.createScope")}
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
            disabled={mutation.isPending || !displayName.trim() || (!scope && !name.trim())}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid form-grid--single">
        <Field
          label={t("resources.scopeName")}
          htmlFor="scope-name"
          error={fieldError(error, "name")}
          hint={scope ? t("clients.readOnlyId") : undefined}
        >
          <div className="field">
            <input
              id="scope-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              disabled={Boolean(scope)}
              autoComplete="off"
            />
          </div>
        </Field>

        <Field label={t("resources.scopeDisplayName")} htmlFor="scope-display-name">
          <div className="field">
            <input
              id="scope-display-name"
              value={displayName}
              onChange={(event) => setDisplayName(event.target.value)}
            />
          </div>
        </Field>

        <Field label={t("common.description")} htmlFor="scope-description">
          <div className="field field-area">
            <textarea
              id="scope-description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>
        </Field>
      </div>

      {error && !fieldError(error, "name") ? (
        <div className="notice notice--error" role="alert" style={{ marginTop: 14 }}>
          {errorMessage(error)}
        </div>
      ) : null}
    </Modal>
  );
}
