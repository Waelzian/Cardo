import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/panel/api";
import type { CredentialSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function CredentialsDialog({ deploymentId, onClose, onSaved }: {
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
    mutationFn: () => deploymentsApi.credentials(deploymentId, {
      adminKey: adminKey.trim(),
      viewerKey: viewerKey.trim(),
      verify,
    }),
    onSuccess: (rotation) => {
      notify("success", rotation.pendingActivation
        ? t("gateway.environments.credentialsPending")
        : t("gateway.environments.credentialsVerified"));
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
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={() => mutation.mutate()} busy={mutation.isPending}
            disabled={!adminKey.trim() || !viewerKey.trim()}>
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField id="gateway-admin-key" label={t("gateway.environments.adminKey")} required>
          <Input type="password" value={adminKey} onChange={(event) => setAdminKey(event.target.value)}
            autoComplete="new-password" autoFocus />
        </FormField>
        <FormField id="gateway-viewer-key" label={t("gateway.environments.viewerKey")} required>
          <Input type="password" value={viewerKey} onChange={(event) => setViewerKey(event.target.value)}
            autoComplete="new-password" />
        </FormField>
        <FormField id="gateway-credentials-verify" label={t("gateway.environments.credentialsVerify")}>
          <Checkbox checked={verify} onChange={(event) => setVerify(event.target.checked)} />
        </FormField>
      </div>
    </Modal>
  );
}
