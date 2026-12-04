import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { certificatesApi, errorMessage, fieldError } from "@/panel/api";
import type { CertificateIssuer, GatewayCertificate } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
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
import "./CertificateForm.css";

export function CertificateFormDialog({
  deploymentId,
  certificate,
  issuers,
  issuersLoading,
  canReadIssuers,
  certificatePushEnabled,
  onClose,
  onSaved,
}: {
  deploymentId: string;
  certificate: GatewayCertificate | null;
  issuers: CertificateIssuer[];
  issuersLoading: boolean;
  canReadIssuers: boolean;
  certificatePushEnabled: boolean;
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
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            onClick={() => mutation.mutate()}
            busy={mutation.isPending}
            disabled={
              !name.trim()
              || issuerInvalid
              || domainsInvalid
              || materialInvalid
              || serverSniInvalid
              || clientCaInvalid
              || existingCaPending
            }
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        {systemManaged ? (
          <>
            <FormField id="gateway-cert-name" label={t("common.name")} error={fieldError(error, "name")}>
              <Input
                value={name}
                onChange={(event) => setName(event.target.value)}
                autoFocus
                maxLength={128}
              />
            </FormField>
            {acmeFields}
            <CertificateAcmeSummary certificate={certificate!} />
          </>
        ) : (
          <>
            <CertificateMetaFields
              name={name}
              source={source}
              allowAcme={(canReadIssuers && certificatePushEnabled) || certificate?.source === "acme"}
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
