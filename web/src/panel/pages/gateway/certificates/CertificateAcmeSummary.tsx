import type { GatewayCertificate } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useGatewayLabels } from "../shared/gatewayFormat";
import "./CertificateForm.css";

export function CertificateAcmeSummary({ certificate }: { certificate: GatewayCertificate }) {
  const { t } = useI18n();
  const labels = useGatewayLabels();

  return (
    <div className="f-span-2">
      <span className="f-field__label">{t("gateway.certificates.form.acmeReadOnlySection")}</span>
      <dl className="f-meta">
        <div>
          <dt>{t("gateway.certificates.form.source")}</dt>
          <dd>
            {labels.certificateSource(certificate.source)} · {t("gateway.certificates.systemManaged")}
          </dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.form.usage")}</dt>
          <dd>{labels.certificateUsage(certificate.usage)}</dd>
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
          <dd>{certificate.sslProtocols.join(", ") || "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.materials")}</dt>
          <dd>{certificate.materials.length}</dd>
        </div>
      </dl>
      <p className="f-field__hint">{t("gateway.certificates.form.acmeReadOnlyHint")}</p>
    </div>
  );
}
