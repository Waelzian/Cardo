import { useState } from "react";
import type { Certificate } from "@/shared/api/types";
import { StatusBadge, Tag } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  certificateBadgeStatus,
  certificateStatusLabel,
  daysUntil,
  formatDate,
} from "./certificateFormat";

const MAX_DOMAINS = 6;

export function CertificateDetailMeta({
  certificate,
  issuerName,
}: {
  certificate: Certificate;
  issuerName?: string;
}) {
  const { t, lang } = useI18n();
  const [expanded, setExpanded] = useState(false);
  const days = daysUntil(certificate.expiresAt);
  const renewalFailures = certificate.renewalFailures ?? 0;
  const domains = certificate.acmeDomains ?? [];
  const visibleDomains = expanded ? domains : domains.slice(0, MAX_DOMAINS);
  const hiddenCount = domains.length - visibleDomains.length;

  return (
    <div className="f-stack">
      <dl className="f-meta">
        <div>
          <dt>{t("certificates.table.status")}</dt>
          <dd>
            <StatusBadge tone={certificateBadgeStatus(certificate.status)}>
              {certificateStatusLabel(certificate.status, t)}
            </StatusBadge>
          </dd>
        </div>
        <div>
          <dt>{t("certificates.table.expires")}</dt>
          <dd>
            {formatDate(certificate.expiresAt, lang)}
            {days !== null ? <small className="f-muted"> · {days}d</small> : null}
          </dd>
        </div>
        <div>
          <dt>{t("certificates.detail.notBefore")}</dt>
          <dd>{formatDate(certificate.notBefore, lang)}</dd>
        </div>
        <div>
          <dt>{t("certificates.detail.lastIssued")}</dt>
          <dd>{formatDate(certificate.lastIssuedAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("certificates.detail.renewalDue")}</dt>
          <dd>{formatDate(certificate.renewalDueAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("certificates.detail.issuer")}</dt>
          <dd>{issuerName ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("certificates.detail.domains")}</dt>
          <dd>
            {domains.length === 0 ? "—" : (
              <span style={{ display: "inline-flex", flexWrap: "wrap", gap: "4px", alignItems: "center" }}>
                {visibleDomains.map((domain) => (
                  <Tag key={domain} tone="neutral">{domain}</Tag>
                ))}
                {hiddenCount > 0 ? (
                  <button type="button" className="f-button f-button--small f-button--quiet" onClick={() => setExpanded(true)}>
                    +{hiddenCount}
                  </button>
                ) : expanded && domains.length > MAX_DOMAINS ? (
                  <button type="button" className="f-button f-button--small f-button--quiet" onClick={() => setExpanded(false)}>
                    {t("common.close")}
                  </button>
                ) : null}
              </span>
            )}
          </dd>
        </div>
        <div>
          <dt>{t("certificates.detail.autoRenew")}</dt>
          <dd>{certificate.autoRenew ? t("common.enabled") : t("common.disabled")}</dd>
        </div>
        {certificate.issuanceStage ? (
          <div>
            <dt>{t("certificates.detail.issuanceStage")}</dt>
            <dd>{t(`gateway.certificates.stage.${certificate.issuanceStage}` as never) || certificate.issuanceStage}</dd>
          </div>
        ) : null}
        {certificate.issuanceOrderStatus ? (
          <div>
            <dt>{t("certificates.detail.orderStatus")}</dt>
            <dd className="mono">{certificate.issuanceOrderStatus}</dd>
          </div>
        ) : null}
        <div>
          <dt>{t("certificates.detail.lastAttempt")}</dt>
          <dd>{formatDate(certificate.lastAttemptAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("certificates.detail.renewalFailures")}</dt>
          <dd>{renewalFailures}</dd>
        </div>
        {certificate.renewalLeadDays !== null ? (
          <div>
            <dt>{t("certificates.detail.leadDays")}</dt>
            <dd>{certificate.renewalLeadDays}</dd>
          </div>
        ) : null}
      </dl>

      {certificate.lastError ? (
        <p className="f-notice f-notice--danger" role="alert">
          <strong>{t("certificates.detail.lastError")}：</strong>
          {certificate.lastError}
        </p>
      ) : null}
    </div>
  );
}
