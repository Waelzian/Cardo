import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { certificatesApi, errorMessage, fieldError } from "@/api";
import type { CertificateIssuer, GatewayCertificate } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { CertificateAcmeFields } from "./CertificateAcmeFields";
import { CertificateAcmeSummary } from "./CertificateAcmeSummary";
import { CertificateClientCaFields } from "./CertificateClientCaFields";
import { CertificateMetaFields } from "./CertificateMetaFields";
import { buildCertificatePayload, splitValues } from "./certificateFormModel";
import {
  CertificateMaterialFields,
  emptyPair,
  pairsComplete,
  type PendingPair,
} from "./CertificateMaterialFields";

export function CertificateFormDialog({
  deploymentId,
  certificate,
  issuers,
  issuersLoading,
  canReadIssuers,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  certificate: GatewayCertificate | null;
  issuers: CertificateIssuer[];
  issuersLoading: boolean;
  canReadIssuers: boolean;
  onClose: () => void;
  onSaved: (certificate: GatewayCertificate) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const systemManaged = Boolean(certificate?.systemManaged);
  const [source, setSource] = useState(certificate?.source === "acme" ? "acme" : "manual");
  const [name, setName] = useState(certificate?.name ?? "");
  const [usage, setUsage] = useState(certificate?.usage ?? "server");
  const [snis, setSnis] = useState(certificate?.snis.join(", ") ?? "");
  const [protocols, setProtocols] = useState<string[]>(
    certificate?.sslProtocols.length ? certificate.sslProtocols : ["TLSv1.2", "TLSv1.3"],
  );
  const [clientCa, setClientCa] = useState("");
  const [clearClientCa, setClearClientCa] = useState(false);
  const [clientDepth, setClientDepth] = useState(certificate?.clientDepth ?? 1);
  const [pairs, setPairs] = useState<PendingPair[]>(certificate ? [] : [emptyPair()]);
  const [acmeIssuerId, setAcmeIssuerId] = useState(certificate?.acmeIssuerId ?? "");
  const [acmeDomains, setAcmeDomains] = useState(certificate?.acmeDomains.join(", ") ?? "");
  const [autoRenew, setAutoRenew] = useState(certificate?.autoRenew ?? false);
  const [error, setError] = useState<unknown>(null);

  const acme = source === "acme";
  const sniList = splitValues(snis);
  const domainList = splitValues(acmeDomains).map((domain) => domain.toLowerCase());
  const filledPairs = pairs.filter(
    (pair) => pair.cert.trim().length > 0 || pair.key.trim().length > 0,
  );
  const selectedIssuer = issuers.find((issuer) => issuer.id === acmeIssuerId);
  const issuerInvalid = acme && (!selectedIssuer || !selectedIssuer.enabled);
  const domainsInvalid = acme && !systemManaged && domainList.length === 0;
  const materialInvalid =
    !acme
    && (!pairsComplete(pairs)
      || (!certificate && filledPairs.length === 0)
      || new Set(filledPairs.map((pair) => pair.cert)).size !== filledPairs.length);
  const serverSniInvalid = !acme && usage === "server" && sniList.length === 0;
  const clientCaInvalid =
    !acme && clientCa.trim().length > 0 && !clientCa.includes("BEGIN CERTIFICATE");
  const existingCaPending =
    !acme
    && usage === "server"
    && Boolean(certificate?.hasClientCa)
    && !clearClientCa
    && clientCa.trim().length === 0;

  const mutation = useMutation({
    mutationFn: () => {
      const payload = buildCertificatePayload({
        certificate,
        systemManaged,
        source,
        name,
        usage,
        sniList,
        protocols,
        clientCa,
        clearClientCa,
        clientDepth,
        pairs: filledPairs,
        acmeIssuerId,
        domains: domainList,
        autoRenew,
      });

      return certificate
        ? certificatesApi.update(certificate.id, {
            ...payload,
            version: certificate.version ?? "",
          })
        : certificatesApi.create(deploymentId, payload);
    },
    onSuccess: (saved) => {
      notify(
        "success",
        t(certificate ? "gateway.certificates.updated" : "gateway.certificates.created"),
      );
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  const acmeFields = (
    <CertificateAcmeFields
      issuers={issuers}
      loading={issuersLoading}
      canManageIssuers={canReadIssuers}
      issuerId={acmeIssuerId}
      domains={acmeDomains}
      domainsLocked={systemManaged}
      autoRenew={autoRenew}
      issuerInvalid={issuerInvalid}
      domainsInvalid={domainsInvalid}
      onIssuer={setAcmeIssuerId}
      onDomains={setAcmeDomains}
      onAutoRenew={setAutoRenew}
    />
  );

  return (
    <Modal
      title={t(certificate ? "gateway.certificates.form.edit" : "gateway.certificates.form.create")}
      wide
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
            disabled={
              mutation.isPending
              || !name.trim()
              || issuerInvalid
              || domainsInvalid
              || materialInvalid
              || serverSniInvalid
              || clientCaInvalid
              || existingCaPending
            }
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        {systemManaged ? (
          <>
            <Field
              label={t("common.name")}
              htmlFor="gateway-cert-name"
              error={fieldError(error, "name")}
            >
              <div className="field">
                <input
                  id="gateway-cert-name"
                  value={name}
                  onChange={(event) => setName(event.target.value)}
                  autoFocus
                />
              </div>
            </Field>
            {acmeFields}
            <CertificateAcmeSummary certificate={certificate!} />
          </>
        ) : (
          <>
            <CertificateMetaFields
              name={name}
              source={source}
              allowAcme={canReadIssuers || certificate?.source === "acme"}
              sourceLocked={Boolean(certificate)}
              usage={usage}
              usageLocked={false}
              snis={snis}
              protocols={protocols}
              nameError={fieldError(error, "name")}
              sniInvalid={serverSniInvalid}
              onName={setName}
              onSource={(value) => {
                setSource(value);
                if (value === "acme") {
                  setUsage("server");
                }
              }}
              onUsage={setUsage}
              onSnis={setSnis}
              onProtocols={setProtocols}
            />

            {acme ? acmeFields : (
              <>
                {usage === "server" ? (
                  <CertificateClientCaFields
                    hasExistingCa={Boolean(certificate?.hasClientCa)}
                    clientCa={clientCa}
                    clearClientCa={clearClientCa}
                    clientDepth={clientDepth}
                    clientCaInvalid={clientCaInvalid}
                    existingCaPending={existingCaPending}
                    onClientCa={setClientCa}
                    onClear={(value) => {
                      setClearClientCa(value);
                      if (value) {
                        setClientCa("");
                      }
                    }}
                    onDepth={setClientDepth}
                  />
                ) : null}

                <CertificateMaterialFields
                  pairs={pairs}
                  onChange={setPairs}
                  existing={certificate?.materials ?? []}
                />
              </>
            )}
          </>
        )}
      </div>
    </Modal>
  );
}
