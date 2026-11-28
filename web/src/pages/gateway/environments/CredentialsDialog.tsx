import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/api";
import type { CredentialSummary } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

export function CredentialsDialog({
  deploymentId,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  onClose: () => void;
  onSaved: (summary: CredentialSummary) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [adminKey, setAdminKey] = useState("");
  const [viewerKey, setViewerKey] = useState("");
  const [verify, setVerify] = useState(true);

  const mutation = useMutation({
    mutationFn: () =>
      deploymentsApi.credentials(deploymentId, {
        adminKey: adminKey.trim(),
        viewerKey: viewerKey.trim(),
        verify,
      }),
    onSuccess: (rotation) => {
      notify(
        "success",
        rotation.pendingActivation
          ? t("gateway.environments.credentialsPending")
          : t("gateway.environments.credentialsVerified"),
      );
      onSaved(rotation.credential);
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  return (
    <Modal
      title={t("gateway.environments.credentialsTitle")}
      description={t("gateway.environments.credentialsHint")}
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
            disabled={mutation.isPending || !adminKey.trim() || !viewerKey.trim()}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid form-grid--single">
        <Field label={t("gateway.environments.adminKey")} htmlFor="gateway-admin-key">
          <div className="field">
            <input
              id="gateway-admin-key"
              type="password"
              value={adminKey}
              onChange={(event) => setAdminKey(event.target.value)}
              autoComplete="new-password"
              autoFocus
            />
          </div>
        </Field>

        <Field label={t("gateway.environments.viewerKey")} htmlFor="gateway-viewer-key">
          <div className="field">
            <input
              id="gateway-viewer-key"
              type="password"
              value={viewerKey}
              onChange={(event) => setViewerKey(event.target.value)}
              autoComplete="new-password"
            />
          </div>
        </Field>

        <label className="checkbox-row">
          <input
            type="checkbox"
            checked={verify}
            onChange={(event) => setVerify(event.target.checked)}
          />
          <span>{t("gateway.environments.credentialsVerify")}</span>
        </label>
      </div>
    </Modal>
  );
}
