import { ArrowLeft } from "lucide-react";
import type { GatewayCertificate } from "@/shared/api/types";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { certificateDaysLeft, certificateHosts, certificateStage, certificateStatus } from "./certificateFormat";

export function CertificateDetailView({
  certificate,
  issuerName,
  canWrite,
  canManageIssuers,
  canRenew,
  renewing,
  onBack,
  onEdit,
  onRenew,
  onDelete,
}: {
  certificate: GatewayCertificate;
  issuerName?: string;
  canWrite: boolean;
  canManageIssuers: boolean;
  canRenew: boolean;
  renewing: boolean;
  onBack: () => void;
  onEdit: () => void;
  onRenew: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();
  const status = certificateStatus(certificate.status);
  const days = certificateDaysLeft(certificate.expiresAt);
  const stageKey = certificateStage(certificate.issuanceStage);
  const issuing = certificate.status === "pending"
    || certificate.status === "issuing"
    || ["pending", "ready", "processing", "valid"].includes(certificate.issuanceOrderStatus ?? "");

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.certificates.backToList")}
      </Button>
      <WorkspaceHeading
        title={certificate.name}
        description={`${labels.certificateUsage(certificate.usage)} · ${labels.certificateSource(certificate.source)}`}
        status={<GatewayStatusBadge status={status.status}>{t(status.key)}</GatewayStatusBadge>}
        actions={canWrite && (
          <>
            {!certificate.systemManaged || canManageIssuers ? (
              <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            ) : null}
            {certificate.source === "acme" ? (
              <Button variant="secondary" onClick={onRenew} busy={renewing} disabled={issuing || !canRenew}
                title={!canRenew
                  ? t("gateway.certificates.pushDisabled")
                  : issuing ? t("gateway.certificates.issuingHint") : undefined}>
                {renewing ? t("gateway.certificates.renewing") : t("gateway.certificates.renew")}
              </Button>
            ) : null}
            <AdvancedPatchButton deploymentId={certificate.deploymentId} kind="ssl" resourceId={certificate.id} />
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      {certificate.status === "expired" && days !== null ? (
        <p className="f-notice f-notice--danger" role="status">
          {t("gateway.certificates.expiredNotice", { days: Math.max(0, -days) })}
        </p>
      ) : null}
      {certificate.status === "expiring" && days !== null ? (
        <p className="f-notice" role="status">
          {t("gateway.certificates.expiringNotice", { days: Math.max(0, days) })}
        </p>
      ) : null}
      {certificate.lastError ? <p className="f-notice f-notice--danger" role="status">{certificate.lastError}</p> : null}
      {certificate.systemManaged ? <p className="f-field__hint">{t("gateway.certificates.acmeReadOnly")}</p> : null}

      <dl className="f-meta">
        <div><dt>{t("gateway.certificates.table.usage")}</dt><dd>{labels.certificateUsage(certificate.usage)}</dd></div>
        <div>
          <dt>{t("gateway.certificates.table.source")}</dt>
          <dd>{labels.certificateSource(certificate.source)}{certificate.systemManaged ? ` · ${t("gateway.certificates.systemManaged")}` : ""}</dd>
        </div>
        <div><dt>SNI</dt><dd>{certificateHosts(certificate.snis, certificate.acmeDomains)}</dd></div>
        <div><dt>{t("gateway.certificates.form.protocols")}</dt><dd className="mono">{certificate.sslProtocols.join(", ") || "—"}</dd></div>
        <div><dt>{t("gateway.certificates.table.notBefore")}</dt><dd>{formatDateTime(certificate.notBefore, lang)}</dd></div>
        <div><dt>{t("gateway.certificates.table.expires")}</dt><dd>{formatDateTime(certificate.expiresAt, lang)}</dd></div>
        <div>
          <dt>{t("gateway.certificates.form.clientCa")}</dt>
          <dd>{certificate.hasClientCa ? `${t("common.enabled")} · depth ${certificate.clientDepth}` : "—"}</dd>
        </div>
        <div><dt>{t("gateway.certificates.form.autoRenew")}</dt><dd>{certificate.autoRenew ? t("common.enabled") : t("common.disabled")}</dd></div>
        {certificate.source === "acme" ? (
          <>
            <div><dt>{t("gateway.certificates.form.domains")}</dt><dd>{certificate.acmeDomains.join(", ") || "—"}</dd></div>
            <div><dt>{t("gateway.certificates.form.issuer")}</dt><dd>{issuerName ?? certificate.acmeIssuerId?.slice(0, 8) ?? "—"}</dd></div>
          </>
        ) : null}
        <div><dt>{t("gateway.certificates.table.lastIssued")}</dt><dd>{formatDateTime(certificate.lastIssuedAt, lang)}</dd></div>
        {certificate.source === "acme" ? (
          <>
            <div>
              <dt>{t("gateway.certificates.renewalDue")}</dt>
              <dd>
                {formatDateTime(certificate.renewalDueAt, lang)}
                {certificate.renewalLeadDays !== null
                  ? ` · ${t("gateway.certificates.leadDays", { days: certificate.renewalLeadDays })}`
                  : ""}
              </dd>
            </div>
            <div><dt>{t("gateway.certificates.lastAttempt")}</dt><dd>{formatDateTime(certificate.lastAttemptAt, lang)}</dd></div>
            <div><dt>{t("gateway.certificates.renewalFailures")}</dt><dd>{certificate.renewalFailures}</dd></div>
            <div><dt>{t("gateway.certificates.issuanceStage")}</dt><dd>{stageKey ? t(stageKey) : "—"}</dd></div>
          </>
        ) : null}
      </dl>

      <WorkspaceSection title={t("gateway.certificates.materials")}>
        {certificate.materials.length === 0 ? <p>{t("gateway.certificates.materialsEmpty")}</p> : (
          <ul className="identity-list">
            {certificate.materials.map((material, index) => (
              <li key={`${material.keyFingerprint}-${index}`}>
                <span>{t("gateway.certificates.form.keyFingerprint")}</span>
                <b className="mono">{material.keyFingerprint || "—"}</b>
              </li>
            ))}
          </ul>
        )}
      </WorkspaceSection>
    </article>
  );
}
