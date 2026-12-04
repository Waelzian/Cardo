import { Link } from "react-router-dom";
import type { CertificateIssuer } from "@/shared/api/types";
import { Checkbox, FormField, Select, Textarea } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./CertificateForm.css";

export function CertificateAcmeFields({
  issuers,
  loading,
  canManageIssuers,
  issuerId,
  domains,
  domainsLocked,
  autoRenew,
  issuerInvalid,
  domainsInvalid,
  onIssuer,
  onDomains,
  onAutoRenew,
}: {
  issuers: CertificateIssuer[];
  loading: boolean;
  canManageIssuers: boolean;
  issuerId: string;
  domains: string;
  domainsLocked: boolean;
  autoRenew: boolean;
  issuerInvalid: boolean;
  domainsInvalid: boolean;
  onIssuer: (value: string) => void;
  onDomains: (value: string) => void;
  onAutoRenew: (value: boolean) => void;
}) {
  const { t } = useI18n();
  const enabled = issuers.filter((issuer) => issuer.enabled);

  return (
    <>
      <FormField
        id="gateway-cert-issuer"
        label={t("gateway.certificates.form.acmeIssuer")}
        hint={loading ? t("common.loading") : undefined}
        error={
          !loading && issuerInvalid
            ? enabled.length === 0
              ? t("gateway.certificates.form.acmeNoIssuer")
              : t("gateway.certificates.form.acmeIssuerRequired")
            : undefined
        }
      >
        <Select value={issuerId} onChange={(event) => onIssuer(event.target.value)}>
          <option value="">{t("common.select")}</option>
          {enabled.map((issuer) => (
            <option key={issuer.id} value={issuer.id}>
              {issuer.name}
            </option>
          ))}
        </Select>
      </FormField>

      <FormField
        className="f-span-2"
        id="gateway-cert-domains"
        label={t("gateway.certificates.form.acmeDomains")}
        hint={
          domainsLocked
            ? t("gateway.certificates.form.acmeDomainsLocked")
            : t("gateway.certificates.form.acmeDomainsHint")
        }
        error={domainsInvalid ? t("gateway.certificates.form.acmeDomainsRequired") : undefined}
      >
        <Textarea
          className="f-control--code"
          rows={3}
          value={domains}
          disabled={domainsLocked}
          spellCheck={false}
          placeholder="example.com, *.example.com"
          onChange={(event) => onDomains(event.target.value)}
        />
      </FormField>

      <div className="f-span-2">
        <label className="f-check-option">
          <Checkbox
            checked={autoRenew}
            onChange={(event) => onAutoRenew(event.target.checked)}
          />
          <span>{t("gateway.certificates.form.autoRenew")}</span>
        </label>
        <p className="f-field__hint">{t("gateway.certificates.form.autoRenewHint")}</p>
        {enabled.length === 0 && canManageIssuers ? (
          <p className="f-field__hint">
            {t("gateway.certificates.form.acmeManageHint")}{" "}
            <Link to="/identity/certificate-issuers">
              {t("settings.certificateIssuers.title")}
            </Link>
          </p>
        ) : null}
      </div>
    </>
  );
}
