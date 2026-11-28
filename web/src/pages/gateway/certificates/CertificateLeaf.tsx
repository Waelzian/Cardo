import type { GatewayCertificate } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { certificateDaysLeft, certificateHosts, certificateStage, certificateStatus } from "./certificateFormat";

export function CertificateLeaf({
  certificate,
  issuerName,
  canWrite,
  canManageIssuers,
  renewing,
  onEdit,
  onRenew,
  onDelete,
}: {
  certificate: GatewayCertificate;
  issuerName?: string;
  canWrite: boolean;
  canManageIssuers: boolean;
  renewing: boolean;
  onEdit: () => void;
  onRenew: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();
  const status = certificateStatus(certificate.status);
  const days = certificateDaysLeft(certificate.expiresAt);
  const stageKey = certificateStage(certificate.issuanceStage);
  const issuing =
    certificate.status === "pending"
    || certificate.status === "issuing"
    || ["pending", "ready", "processing", "valid"].includes(
      certificate.issuanceOrderStatus ?? "",
    );

  return (
    <DetailLeaf
      recordLabel={`${t("gateway.certificates.leafRecord")} · ${certificate.id.slice(0, 8)}`}
      title={certificate.name}
      subtitle={`${labels.certificateUsage(certificate.usage)} · ${labels.certificateSource(certificate.source)}`}
      status={{ status: status.status, label: t(status.key) }}
      footerLeft="gateway.certificates"
      footerRight={formatDateTime(certificate.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.certificates.table.usage")}</dt>
          <dd>{labels.certificateUsage(certificate.usage)}</dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.table.source")}</dt>
          <dd>
            {labels.certificateSource(certificate.source)}
            {certificate.systemManaged ? ` · ${t("gateway.certificates.systemManaged")}` : ""}
          </dd>
        </div>
        <div>
          <dt>SNI</dt>
          <dd>{certificateHosts(certificate.snis, certificate.acmeDomains)}</dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.form.protocols")}</dt>
          <dd className="tnum">{certificate.sslProtocols.join(", ") || "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.table.notBefore")}</dt>
          <dd className="tnum">{formatDateTime(certificate.notBefore, lang)}</dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.table.expires")}</dt>
          <dd className="tnum">{formatDateTime(certificate.expiresAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.form.clientCa")}</dt>
          <dd>
            {certificate.hasClientCa
              ? `${t("common.enabled")} · depth ${certificate.clientDepth}`
              : "—"}
          </dd>
        </div>
        <div>
          <dt>{t("gateway.certificates.form.autoRenew")}</dt>
          <dd>{certificate.autoRenew ? t("common.enabled") : t("common.disabled")}</dd>
        </div>
        {certificate.source === "acme" ? (
          <>
            <div>
              <dt>{t("gateway.certificates.form.domains")}</dt>
              <dd>{certificate.acmeDomains.join(", ") || "—"}</dd>
            </div>
            <div>
              <dt>{t("gateway.certificates.form.issuer")}</dt>
              <dd>
                {issuerName
                  ?? certificate.acmeIssuerId?.slice(0, 8)
                  ?? "—"}
              </dd>
            </div>
          </>
        ) : null}
        <div>
          <dt>{t("gateway.certificates.table.lastIssued")}</dt>
          <dd className="tnum">{formatDateTime(certificate.lastIssuedAt, lang)}</dd>
        </div>
        {certificate.source === "acme" ? (
          <>
            <div>
              <dt>{t("gateway.certificates.renewalDue")}</dt>
              <dd className="tnum">
                {formatDateTime(certificate.renewalDueAt, lang)}
                {certificate.renewalLeadDays !== null
                  ? ` · ${t("gateway.certificates.leadDays", { days: certificate.renewalLeadDays })}`
                  : ""}
              </dd>
            </div>
            <div>
              <dt>{t("gateway.certificates.lastAttempt")}</dt>
              <dd className="tnum">{formatDateTime(certificate.lastAttemptAt, lang)}</dd>
            </div>
            <div>
              <dt>{t("gateway.certificates.renewalFailures")}</dt>
              <dd className="tnum">{certificate.renewalFailures}</dd>
            </div>
            <div>
              <dt>{t("gateway.certificates.issuanceStage")}</dt>
              <dd>{stageKey ? t(stageKey) : "—"}</dd>
            </div>
          </>
        ) : null}
      </dl>

      {certificate.status === "expired" && days !== null ? (
        <div className="notice notice--error" role="status">
          {t("gateway.certificates.expiredNotice", { days: Math.max(0, -days) })}
        </div>
      ) : null}

      {certificate.status === "expiring" && days !== null ? (
        <div className="notice" role="status">
          {t("gateway.certificates.expiringNotice", { days: Math.max(0, days) })}
        </div>
      ) : null}

      {certificate.lastError ? (
        <div className="notice notice--error" role="status">
          {certificate.lastError}
        </div>
      ) : null}

      {certificate.systemManaged ? (
        <p className="hint">{t("gateway.certificates.acmeReadOnly")}</p>
      ) : null}

      {canWrite ? (
        <div className="leaf-actions">
          {!certificate.systemManaged || canManageIssuers ? (
            <button type="button" className="btn btn-small" onClick={onEdit}>
              {t("common.edit")}
            </button>
          ) : null}
          {certificate.source === "acme" ? (
            <button
              type="button"
              className="btn btn-small"
              onClick={onRenew}
              disabled={renewing || issuing}
              title={issuing ? t("gateway.certificates.issuingHint") : undefined}
            >
              {renewing
                ? t("gateway.certificates.renewing")
                : t("gateway.certificates.renew")}
            </button>
          ) : null}
          <AdvancedPatchButton
            deploymentId={certificate.deploymentId}
            kind="ssl"
            resourceId={certificate.id}
          />
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : null}

      <h3>{t("gateway.certificates.materials")}</h3>
      {certificate.materials.length === 0 ? (
        <p className="hint">{t("gateway.certificates.materialsEmpty")}</p>
      ) : (
        <ul className="leaf-refs">
          {certificate.materials.map((material, index) => (
            <li key={`${material.keyFingerprint}-${index}`} className="ref ref--medium">
              <i aria-hidden="true" />
              <span>{t("gateway.certificates.form.keyFingerprint")}</span>
              <b className="tnum">{material.keyFingerprint || "—"}</b>
            </li>
          ))}
        </ul>
      )}
    </DetailLeaf>
  );
}
