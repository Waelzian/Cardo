import { Link } from "react-router-dom";
import type { CertificateIssuer } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";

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
      <Field
        label={t("gateway.certificates.form.acmeIssuer")}
        htmlFor="gateway-cert-issuer"
        hint={loading ? t("common.loading") : undefined}
        error={
          !loading && issuerInvalid
            ? enabled.length === 0
              ? t("gateway.certificates.form.acmeNoIssuer")
              : t("gateway.certificates.form.acmeIssuerRequired")
            : null
        }
      >
        <div className="field">
          <select
            id="gateway-cert-issuer"
            value={issuerId}
            onChange={(event) => onIssuer(event.target.value)}
          >
            <option value="">{t("common.select")}</option>
            {enabled.map((issuer) => (
              <option key={issuer.id} value={issuer.id}>
                {issuer.name}
              </option>
            ))}
          </select>
        </div>
      </Field>

      <Field
        className="span-2"
        label={t("gateway.certificates.form.acmeDomains")}
        htmlFor="gateway-cert-domains"
        hint={
          domainsLocked
            ? t("gateway.certificates.form.acmeDomainsLocked")
            : t("gateway.certificates.form.acmeDomainsHint")
        }
        error={domainsInvalid ? t("gateway.certificates.form.acmeDomainsRequired") : null}
      >
        <div className="field field-area">
          <textarea
            id="gateway-cert-domains"
            rows={3}
            value={domains}
            disabled={domainsLocked}
            spellCheck={false}
            placeholder="example.com, *.example.com"
            onChange={(event) => onDomains(event.target.value)}
          />
        </div>
      </Field>

      <div className="field-group span-2">
        <label className="check">
          <input
            type="checkbox"
            checked={autoRenew}
            onChange={(event) => onAutoRenew(event.target.checked)}
          />
          <span>{t("gateway.certificates.form.autoRenew")}</span>
        </label>
        <span className="hint">{t("gateway.certificates.form.autoRenewHint")}</span>
        {enabled.length === 0 && canManageIssuers ? (
          <span className="hint">
            {t("gateway.certificates.form.acmeManageHint")}{" "}
            <Link to="/identity/certificate-issuers">
              {t("settings.certificateIssuers.title")}
            </Link>
          </span>
        ) : null}
      </div>
    </>
  );
}
