import { useMutation } from "@tanstack/react-query";
import { Plus, Trash2 } from "lucide-react";
import { useState } from "react";
import { certificatesApi, errorMessage } from "@/panel/api";
import type { Certificate, CertificateIssuer, CertificatePayload } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { splitListInput } from "@/shared/lib/listInput";

type Pair = { cert: string; key: string };

export function CertificateFormDialog({
  certificate,
  issuers,
  onClose,
  onSaved,
}: {
  certificate: Certificate | null;
  issuers: CertificateIssuer[];
  onClose: () => void;
  onSaved: (saved: Certificate) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const editing = certificate !== null;
  const [name, setName] = useState(certificate?.name ?? "");
  const [source, setSource] = useState(certificate?.source ?? "manual");
  const [pairs, setPairs] = useState<Pair[]>([{ cert: "", key: "" }]);
  const [issuerId, setIssuerId] = useState(certificate?.acmeIssuerId ?? "");
  const [domains, setDomains] = useState(certificate?.acmeDomains.join("\n") ?? "");
  const [autoRenew, setAutoRenew] = useState(certificate?.autoRenew ?? true);
  const [error, setError] = useState<string | null>(null);

  const enabledIssuers = issuers.filter((issuer) => issuer.enabled);
  const activeOrder = ["pending", "ready", "processing", "valid"].includes(
    certificate?.issuanceOrderStatus ?? "",
  );
  const acmeLocked = editing && source === "acme"
    && (certificate?.status === "pending" || certificate?.status === "issuing" || activeOrder);

  const save = useMutation({
    mutationFn: async () => {
      const trimmedName = name.trim();
      if (!trimmedName) throw new Error(t("certificates.form.requiredName"));

      const payload: CertificatePayload = {
        name: trimmedName,
        source: editing ? certificate.source : source,
        autoRenew: source === "acme" ? autoRenew : false,
      };

      if (payload.source === "acme") {
        const parsedDomains = splitListInput(domains);
        if (!issuerId || parsedDomains.length === 0) {
          throw new Error(t("certificates.form.requiredIssuer"));
        }
        payload.acmeIssuerId = issuerId;
        payload.acmeDomains = parsedDomains;
        payload.pairs = null;
      } else {
        const filled = pairs.filter((pair) => pair.cert.trim() || pair.key.trim());
        if (!editing && filled.length === 0) {
          throw new Error(t("certificates.form.requiredMaterial"));
        }
        if (filled.length > 4) {
          throw new Error(t("certificates.form.tooManyPairs"));
        }
        if (filled.some((pair) => !pair.cert.trim() || !pair.key.trim())) {
          throw new Error(t("certificates.form.requiredMaterial"));
        }
        payload.pairs = filled.length > 0 ? filled : null;
        payload.acmeIssuerId = null;
        payload.acmeDomains = null;
      }

      return editing
        ? certificatesApi.update(certificate.id, {
            certificate: payload,
            version: certificate.version ?? "",
          })
        : certificatesApi.create(payload);
    },
    onSuccess: (saved) => {
      notify("success", editing ? t("certificates.saved") : t("certificates.created"));
      onSaved(saved);
    },
    onError: (err) => {
      const message = errorMessage(err);
      setError(message);
      notify("error", message);
    },
  });

  return (
    <Modal
      title={editing ? t("certificates.form.editTitle") : t("certificates.form.createTitle")}
      wide
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" busy={save.isPending} onClick={() => save.mutate()}>
            {t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-stack">
        <FormField id="certificate-name" label={t("certificates.form.name")}>
          <Input id="certificate-name" value={name} onChange={(event) => setName(event.target.value)} />
        </FormField>

        {!editing ? (
          <FormField id="certificate-source" label={t("certificates.form.source")}>
            <Select id="certificate-source" value={source} onChange={(event) => setSource(event.target.value)}>
              <option value="manual">{t("certificates.source.manual")}</option>
              <option value="acme">{t("certificates.source.acme")}</option>
            </Select>
          </FormField>
        ) : null}

        {source === "acme" ? (
          <>
            <FormField id="certificate-issuer" label={t("certificates.form.acmeIssuer")}>
              <Select
                id="certificate-issuer"
                value={issuerId}
                disabled={acmeLocked}
                onChange={(event) => setIssuerId(event.target.value)}
              >
                <option value="">—</option>
                {enabledIssuers.map((issuer) => (
                  <option key={issuer.id} value={issuer.id}>{issuer.name}</option>
                ))}
              </Select>
            </FormField>
            {enabledIssuers.length === 0 ? (
              <p className="f-notice" role="status">{t("certificates.form.acmeNoIssuer")}</p>
            ) : null}
            <FormField id="certificate-domains" label={t("certificates.form.domains")}>
              <textarea
                id="certificate-domains"
                className="f-control f-control--multiline f-control--code"
                rows={3}
                value={domains}
                disabled={acmeLocked}
                onChange={(event) => setDomains(event.target.value)}
              />
            </FormField>
            {acmeLocked ? <p className="f-notice" role="status">{t("certificates.form.orderLockedHint")}</p> : null}
            <FormField id="certificate-auto-renew" label={t("certificates.form.autoRenew")}>
              <Checkbox
                id="certificate-auto-renew"
                checked={autoRenew}
                onChange={(event) => setAutoRenew(event.target.checked)}
              />
            </FormField>
          </>
        ) : (
          <div className="f-stack">
            {editing ? (
              <p className="f-field__hint">
                {t("certificates.form.keepMaterialHint")}（{t("certificates.form.existingMaterials")}: {certificate?.materials.length ?? 0}）
              </p>
            ) : null}
            {pairs.map((pair, index) => (
              <div className="f-stack" key={index}>
                {pairs.length > 1 ? (
                  <div className="f-form-tools">
                    <Button
                      size="small"
                      variant="danger"
                      onClick={() => setPairs((current) => current.filter((_, i) => i !== index))}
                    >
                      <Trash2 size={16} aria-hidden="true" />
                      {t("certificates.form.removePair")}
                    </Button>
                  </div>
                ) : null}
                <FormField id={`certificate-cert-${index}`} label={t("certificates.form.cert")}>
                  <textarea
                    id={`certificate-cert-${index}`}
                    className="f-control f-control--multiline f-control--code"
                    rows={4}
                    value={pair.cert}
                    onChange={(event) => setPairs((current) =>
                      current.map((item, i) => i === index ? { ...item, cert: event.target.value } : item))}
                  />
                </FormField>
                <FormField id={`certificate-key-${index}`} label={t("certificates.form.key")}>
                  <textarea
                    id={`certificate-key-${index}`}
                    className="f-control f-control--multiline f-control--code"
                    rows={4}
                    value={pair.key}
                    onChange={(event) => setPairs((current) =>
                      current.map((item, i) => i === index ? { ...item, key: event.target.value } : item))}
                  />
                </FormField>
              </div>
            ))}
            <Button
              variant="add"
              disabled={pairs.length >= 4}
              onClick={() => setPairs((current) => current.length >= 4 ? current : [...current, { cert: "", key: "" }])}
            >
              <Plus size={16} aria-hidden="true" />
              {t("certificates.form.addPair")}
            </Button>
          </div>
        )}

        {error ? <p className="f-field__error" role="alert">{error}</p> : null}
      </div>
    </Modal>
  );
}
