import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, fieldError, resourcesApi, scopesApi } from "@/panel/api";
import type { ScopeInfo } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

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

      return resourcesApi.createScope(resourceId, name.trim(), displayName.trim(), description.trim() || null);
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
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!displayName.trim() || (!scope && !name.trim())}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField
          id="scope-name"
          label={t("resources.scopeName")}
          required={!scope}
          error={fieldError(error, "name")}
          hint={scope ? t("clients.readOnlyId") : undefined}
        >
          <Input value={name} onChange={(event) => setName(event.target.value)}
            disabled={Boolean(scope)} autoComplete="off" autoFocus={!scope} />
        </FormField>

        <FormField id="scope-display-name" label={t("resources.scopeDisplayName")} required>
          <Input value={displayName} onChange={(event) => setDisplayName(event.target.value)} />
        </FormField>

        <FormField id="scope-description" label={t("common.description")}>
          <Textarea value={description} onChange={(event) => setDescription(event.target.value)} />
        </FormField>
      </div>

      {error && !fieldError(error, "name") ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </Modal>
  );
}
