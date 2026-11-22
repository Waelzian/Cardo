import type { GatewayCertificate } from "@/api/types";
import { useI18n } from "@/i18n/I18nProvider";

export function CertificateAcmeSummary({ certificate }: { certificate: GatewayCertificate }) {
  const { t } = useI18n();

  return (
    <div className="field-group span-2">
      <span className="field-label">{t("gateway.certificates.form.acmeReadOnlySection")}</span>
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.certificates.form.source")}</dt>
          <dd>
            {certificate.source} · {t("gateway.certificates.systemManaged")}
          </dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.form.usage")}</dt>
          <dd>{certificate.usage}</dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.form.domains")}</dt>
          <dd>{certificate.acmeDomains.join(", ") || "—"}</dd>
        </div>
        <div>
          <dt>SNI</dt>
          <dd>{certificate.snis.join(", ") || "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.form.protocols")}</dt>
          <dd className="tnum">{certificate.sslProtocols.join(", ") || "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.materials")}</dt>
          <dd className="tnum">{certificate.materials.length}</dd>
        </div>
      </dl>
      <span className="hint">{t("gateway.certificates.form.acmeReadOnlyHint")}</span>
    </div>
  );
}
