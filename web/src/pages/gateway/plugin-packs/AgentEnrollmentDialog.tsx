import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, gatewayAgentsApi } from "@/api";
import type { AgentEnrollmentToken } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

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
      footer={
        <button type="button" className="btn" onClick={onClose}>
          {t("common.close")}
        </button>
      }
    >
      <p className="hint">{t("gateway.pluginPacks.enrollAgentHint")}</p>

      {error ? <div className="notice notice--error">{error}</div> : null}

      <div className="form-grid form-grid--single">
        <Field label={t("gateway.pluginPacks.agentName")} htmlFor="agent-enroll-name">
          <div className="field">
            <input
              id="agent-enroll-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              disabled={Boolean(token)}
            />
          </div>
        </Field>
      </div>

      {!token ? (
        <button
          type="button"
          className="btn btn-primary"
          disabled={create.isPending || name.trim().length === 0}
          onClick={() => create.mutate()}
        >
          {create.isPending ? t("common.saving") : t("gateway.pluginPacks.createEnrollmentToken")}
        </button>
      ) : (
        <>
          <p className="hint">{t("gateway.pluginPacks.enrollmentCommandHint")}</p>
          <pre className="code-block" style={{ whiteSpace: "pre-wrap", wordBreak: "break-all" }}>
            {command}
          </pre>
          <p className="hint tnum">
            {t("gateway.pluginPacks.enrollmentExpires")}: {token.expiresAt}
          </p>
        </>
      )}
    </Modal>
  );
}
