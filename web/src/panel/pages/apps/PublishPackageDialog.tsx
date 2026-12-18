import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { ApiError, appsApi, errorMessage, fieldError } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function PublishPackageDialog({ onClose, onSaved }: {
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [manifest, setManifest] = useState("");
  const [releaseNotes, setReleaseNotes] = useState("");
  const [error, setError] = useState<unknown>(null);
  const fieldErrors = error instanceof ApiError && error.fieldErrors
    ? Object.entries(error.fieldErrors).flatMap(([field, messages]) =>
        messages.map((message) => `${field}: ${message}`))
    : [];

  const mutation = useMutation({
    mutationFn: () => appsApi.packages.publish(manifest, releaseNotes || null),
    onSuccess: (detail) => {
      notify("success", `${t("apps.publish.title")} · ${detail.summary.name} ${detail.summary.currentVersion}`);
      onSaved();
      onClose();
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t("apps.publish.title")}
      onClose={onClose}
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={mutation.isPending}
            disabled={!manifest.trim()}
            onClick={() => mutation.mutate()}
          >
            {mutation.isPending ? t("common.saving") : t("apps.publish.submit")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("apps.publish.hint")}</p>
        <FormField
          id="app-manifest"
          label={t("apps.publish.manifest")}
          error={fieldError(error, "manifest") ?? fieldError(error, "apiVersion")}
        >
          <Textarea
            id="app-manifest"
            rows={18}
            className="mono"
            value={manifest}
            onChange={(event) => setManifest(event.target.value)}
            placeholder={"apiVersion: cardo.dev/v1\nkind: Application\nmetadata:\n  slug: ..."}
          />
        </FormField>
        <FormField id="app-release-notes" label={t("apps.publish.releaseNotes")}>
          <Input
            id="app-release-notes"
            value={releaseNotes}
            onChange={(event) => setReleaseNotes(event.target.value)}
          />
        </FormField>
        {fieldErrors.length > 0 && (
          <div className="apps-notice apps-notice--error" role="alert">
            <ul>
              {fieldErrors.map((item) => <li key={item}>{item}</li>)}
            </ul>
          </div>
        )}
      </div>
    </Modal>
  );
}
