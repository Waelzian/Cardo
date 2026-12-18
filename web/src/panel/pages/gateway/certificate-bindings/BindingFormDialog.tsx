import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import {
  certificateBindingsApi,
  errorMessage,
  listAllCertificates,
} from "@/panel/api";
import type { GatewayCertificateBinding } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, CheckboxGroup, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { parseClientDepth, splitListInput } from "@/shared/lib/listInput";
import { BindingUsagePreview } from "./BindingUsagePreview";

const PROTOCOLS = ["TLSv1.1", "TLSv1.2", "TLSv1.3"];

export function BindingFormDialog({
  deploymentId,
  certificatePushEnabled,
  binding,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  certificatePushEnabled: boolean;
  binding?: GatewayCertificateBinding | null;
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const editing = Boolean(binding);
  const [certificateId, setCertificateId] = useState(binding?.certificateId ?? "");
  const [name, setName] = useState(binding?.name ?? "");
  const [nameTouched, setNameTouched] = useState(Boolean(binding?.name));
  const [usage, setUsage] = useState(binding?.usage ?? "server");
  const [snis, setSnis] = useState(binding?.snis.join("\n") ?? "");
  const [protocols, setProtocols] = useState<string[]>(
    binding?.sslProtocols.length ? binding.sslProtocols : ["TLSv1.2", "TLSv1.3"],
  );
  const [clientCa, setClientCa] = useState("");
  const [clearClientCa, setClearClientCa] = useState(false);
  const [clientDepth, setClientDepth] = useState(String(binding?.clientDepth ?? 1));
  const [error, setError] = useState<string | null>(null);

  const certificates = useQuery({
    queryKey: ["certificates", "binding-options", "all"],
    queryFn: () => listAllCertificates(),
  });

  const certificateOptions = certificates.data ?? [];
  const selected = certificateOptions.find((item) => item.id === certificateId);
  const pushDisabled = selected?.source === "acme" && !certificatePushEnabled;

  const save = useMutation({
    mutationFn: async () => {
      if (!certificateId) throw new Error(t("certificates.form.requiredCertificate"));
      const parsedSnis = usage === "server" ? splitListInput(snis) : [];
      if (usage === "server" && parsedSnis.length === 0) {
        throw new Error(t("certificates.form.requiredSnis"));
      }
      const payload = {
        certificateId,
        name: name.trim() || selected?.name || null,
        usage,
        snis: parsedSnis,
        sslProtocols: protocols,
        clientCa: clientCa.trim() || null,
        clientDepth: parseClientDepth(clientDepth),
        clearClientCa,
      };
      return binding
        ? certificateBindingsApi.update(binding.id, { binding: payload, version: binding.version ?? "" })
        : certificateBindingsApi.create(deploymentId, payload);
    },
    onSuccess: () => {
      notify("success", t(editing ? "certificates.saved" : "certificates.attachSaved"));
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
      title={t(editing ? "certificates.form.editBindingTitle" : "certificates.attachTitle")}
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
        <FormField id="binding-certificate" label={t("certificates.table.name")}
          error={certificates.isError ? errorMessage(certificates.error) : undefined}>
          <Select
            id="binding-certificate"
            value={certificateId}
            onChange={(event) => {
              const id = event.target.value;
              setCertificateId(id);
              const certificate = certificateOptions.find((item) => item.id === id);
              if (certificate && !nameTouched) setName(certificate.name);
              if (certificate) setSnis(certificate.acmeDomains.join("\n"));
            }}
          >
            <option value="">—</option>
            {certificateOptions.map((certificate) => (
              <option key={certificate.id} value={certificate.id}>
                {certificate.name} · {certificate.source}
              </option>
            ))}
          </Select>
        </FormField>

        {certificates.isLoading ? <p className="f-muted">{t("common.loading")}</p> : null}
        {pushDisabled ? <p className="f-notice" role="status">{t("certificates.binding.pushDisabled")}</p> : null}
        {editing && binding ? <BindingUsagePreview bindingId={binding.id} /> : null}

        <FormField id="binding-name" label={t("certificates.form.bindingName")}>
          <Input
            id="binding-name"
            value={name}
            onChange={(event) => { setName(event.target.value); setNameTouched(true); }}
          />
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
                placeholder={binding?.hasClientCa ? t("certificates.form.clientCaKeepHint") : ""}
              />
            </FormField>

            {binding?.hasClientCa ? (
              <label className="f-check-option">
                <Checkbox
                  checked={clearClientCa}
                  onChange={(event) => setClearClientCa(event.target.checked)}
                />
                {t("certificates.form.clearClientCa")}
              </label>
            ) : null}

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
