import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, gatewayAgentsApi } from "@/panel/api";
import type { AgentEnrollmentToken } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function AgentEnrollmentDialog({
  deploymentId,
  onClose,
  onCreated,
}: {
  deploymentId: string;
  onClose: () => void;
  onCreated: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [name, setName] = useState("local-podman");
  const [token, setToken] = useState<AgentEnrollmentToken | null>(null);
  const [error, setError] = useState<string | null>(null);

  const create = useMutation({
    mutationFn: () => gatewayAgentsApi.createEnrollmentToken(deploymentId),
    onSuccess: (value) => {
      setToken(value);
      setError(null);
      notify("success", t("gateway.pluginPacks.enrollmentCreated"));
      onCreated();
    },
    onError: (err) => setError(errorMessage(err)),
  });

  const command = token
    ? `cardo-agent enroll --panel ${token.panelUrl} --token ${token.token} --name ${name} --server-cert-sha256 ${token.serverCertificateSha256}`
    : "";

  return (
    <Modal
      title={t("gateway.pluginPacks.enrollAgentTitle")}
      onClose={onClose}
      footer={<Button variant="secondary" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-stack">
        <p className="f-field__hint">{t("gateway.pluginPacks.enrollAgentHint")}</p>

        {error ? <p className="f-notice f-notice--danger" role="alert">{error}</p> : null}

        <FormField id="agent-enroll-name" label={t("gateway.pluginPacks.agentName")}>
          <Input
            value={name}
            onChange={(event) => setName(event.target.value)}
            disabled={Boolean(token)}
          />
        </FormField>

        {!token ? (
          <div className="f-dialog-actions">
            <Button
              busy={create.isPending}
              disabled={name.trim().length === 0}
              onClick={() => create.mutate()}
            >
              {create.isPending ? t("common.saving") : t("gateway.pluginPacks.createEnrollmentToken")}
            </Button>
          </div>
        ) : (
          <>
            <p className="f-field__hint">{t("gateway.pluginPacks.enrollmentCommandHint")}</p>
            <pre className="f-code-block">{command}</pre>
            <p className="f-field__hint">
              {t("gateway.pluginPacks.enrollmentExpires")}: {token.expiresAt}
            </p>
          </>
        )}
      </div>
    </Modal>
  );
}
