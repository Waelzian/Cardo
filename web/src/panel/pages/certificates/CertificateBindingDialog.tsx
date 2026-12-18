import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import {
  certificateBindingsApi,
  errorMessage,
  listAllDeployments,
} from "@/panel/api";
import type { Certificate } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, CheckboxGroup, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { parseClientDepth, splitListInput } from "@/shared/lib/listInput";

const PROTOCOLS = ["TLSv1.1", "TLSv1.2", "TLSv1.3"];

export function CertificateBindingDialog({
  certificate,
  onClose,
  onSaved,
}: {
  certificate: Certificate;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [deploymentId, setDeploymentId] = useState("");
  const [name, setName] = useState(certificate.name);
  const [usage, setUsage] = useState("server");
  const [snis, setSnis] = useState(certificate.acmeDomains.join("\n"));
  const [protocols, setProtocols] = useState<string[]>(["TLSv1.2", "TLSv1.3"]);
  const [clientCa, setClientCa] = useState("");
  const [clientDepth, setClientDepth] = useState("1");
  const [error, setError] = useState<string | null>(null);

  const deployments = useQuery({
    queryKey: ["gateway-deployments", "certificate-binding", "all"],
    queryFn: listAllDeployments,
  });

  const options = deployments.data ?? [];
  const selected = options.find((item) => item.id === deploymentId);
  const pushDisabled = certificate.source === "acme" && Boolean(selected) && selected?.certificatePushEnabled === false;

  const save = useMutation({
    mutationFn: async () => {
      if (!deploymentId) throw new Error(t("certificates.form.requiredTarget"));
      const parsedSnis = usage === "server" ? splitListInput(snis) : [];
      if (usage === "server" && parsedSnis.length === 0) {
        throw new Error(t("certificates.form.requiredSnis"));
      }
      return certificateBindingsApi.create(deploymentId, {
        certificateId: certificate.id,
        name: name.trim() || null,
        usage,
        snis: parsedSnis,
        sslProtocols: protocols,
        clientCa: clientCa.trim() || null,
        clientDepth: parseClientDepth(clientDepth),
      });
    },
    onSuccess: () => {
      notify("success", t("certificates.attachSaved"));
      onSaved();
    },
    onError: (err) => {
      const message = errorMessage(err);
      setError(message);
      notify("error", message);
    },
  });

  return (
    <Modal
      title={t("certificates.attachTitle")}
      description={t("certificates.attachHint")}
      wide
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            busy={save.isPending}
            disabled={pushDisabled}
            onClick={() => save.mutate()}
          >
            {t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField
          id="binding-deployment"
          label={t("gateway.deployment")}
          error={deployments.isError ? errorMessage(deployments.error) : undefined}
        >
          <Select
            id="binding-deployment"
            value={deploymentId}
            onChange={(event) => setDeploymentId(event.target.value)}
          >
            <option value="">{t("certificates.form.targetPlaceholder")}</option>
            {options.map((deployment) => (
              <option key={deployment.id} value={deployment.id}>{deployment.name}</option>
            ))}
          </Select>
        </FormField>

        {deployments.isLoading ? <p className="f-muted">{t("common.loading")}</p> : null}
        {pushDisabled ? <p className="f-notice" role="status">{t("certificates.binding.pushDisabled")}</p> : null}

        <FormField id="binding-name" label={t("certificates.form.bindingName")}>
          <Input id="binding-name" value={name} onChange={(event) => setName(event.target.value)} />
        </FormField>

        <FormField id="binding-usage" label={t("certificates.form.bindingUsage")}>
          <Select id="binding-usage" value={usage} onChange={(event) => setUsage(event.target.value)}>
            <option value="server">server</option>
            <option value="client">client</option>
          </Select>
        </FormField>

        {usage === "server" ? (
          <>
            <FormField id="binding-snis" label={t("certificates.form.bindingSnis")}>
              <textarea
                id="binding-snis"
                className="f-control f-control--multiline f-control--code"
                rows={3}
                value={snis}
                onChange={(event) => setSnis(event.target.value)}
              />
            </FormField>

            <CheckboxGroup legend={t("certificates.form.bindingProtocols")}>
              {PROTOCOLS.map((protocol) => (
                <label key={protocol} className="f-check-option">
                  <Checkbox
                    checked={protocols.includes(protocol)}
                    onChange={(event) => setProtocols((current) =>
                      event.target.checked
                        ? [...new Set([...current, protocol])]
                        : current.filter((value) => value !== protocol))}
                  />
                  {protocol}
                </label>
              ))}
            </CheckboxGroup>

            <FormField id="binding-client-ca" label={t("certificates.form.bindingClientCa")}>
              <textarea
                id="binding-client-ca"
                className="f-control f-control--multiline f-control--code"
                rows={3}
                value={clientCa}
                onChange={(event) => setClientCa(event.target.value)}
              />
            </FormField>

            <FormField id="binding-client-depth" label={t("certificates.form.bindingClientDepth")}>
              <Input
                id="binding-client-depth"
                type="number"
                min={0}
                max={16}
                value={clientDepth}
                onChange={(event) => setClientDepth(event.target.value)}
              />
            </FormField>
          </>
        ) : null}

        {error ? <p className="f-field__error" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
