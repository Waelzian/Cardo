import { ArrowLeft, Link2, RefreshCw, Trash2 } from "lucide-react";
import { useState } from "react";
import type { Certificate, CertificateBindingSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  bindingBadgeStatus,
  bindingStatusLabel,
  certificateBadgeStatus,
  certificateSourceLabel,
  certificateStatusLabel,
  daysUntil,
  formatDate,
} from "./certificateFormat";

export function CertificateDetail({
  certificate,
  issuerName,
  canWrite,
  renewing,
  detachingId,
  onBack,
  onEdit,
  onRenew,
  onDelete,
  onAttach,
  onDetach,
}: {
  certificate: Certificate;
  issuerName?: string;
  canWrite: boolean;
  renewing: boolean;
  detachingId: string | null;
  onBack: () => void;
  onEdit: () => void;
  onRenew: () => void;
  onDelete: () => void;
  onAttach: () => void;
  onDetach: (bindingId: string) => void;
}) {
  const { t, lang } = useI18n();
  const [detach, setDetach] = useState<CertificateBindingSummary | null>(null);
  const days = daysUntil(certificate.expiresAt);

  const columns: ResourceColumn<CertificateBindingSummary>[] = [
    {
      key: "target",
      label: t("certificates.binding.target"),
      rowHeader: true,
      cell: (binding) => (
        <span>
          {binding.targetName}
          <small className="f-muted mono"> · {binding.bindingId.slice(0, 8)}</small>
        </span>
      ),
    },
    {
      key: "usage",
      label: t("certificates.binding.usage"),
      cell: (binding) => <StatusBadge>{binding.usage}</StatusBadge>,
    },
    {
      key: "status",
      label: t("certificates.binding.status"),
      cell: (binding) => (
        <StatusBadge tone={bindingBadgeStatus(binding.status)}>
          {bindingStatusLabel(binding.status, t)}
        </StatusBadge>
      ),
    },
    {
      key: "version",
      label: t("certificates.binding.appliedVersion"),
      cell: (binding) => (
        <span className="mono">
          {binding.appliedMaterialVersion} / {binding.materialVersion}
        </span>
      ),
    },
    {
      key: "error",
      label: t("certificates.binding.lastError"),
      cell: (binding) => binding.lastError ?? "—",
    },
    ...(canWrite
      ? [{
          key: "actions",
          label: "",
          cell: (binding: CertificateBindingSummary) => (
            <Button
              size="small"
              variant="quiet"
              disabled={detachingId === binding.bindingId}
              onClick={() => setDetach(binding)}
            >
              {t("certificates.detach")}
            </Button>
          ),
        } as ResourceColumn<CertificateBindingSummary>]
      : []),
  ];

  return (
    <>
      <WorkspaceHeading
        title={certificate.name}
        description={`${certificateSourceLabel(certificate.source, t)} · v${certificate.materialVersion}`}
        actions={
          <div className="f-inline-actions">
            <Button size="small" variant="quiet" onClick={onBack}>
              <ArrowLeft size={16} aria-hidden="true" />
              {t("common.back")}
            </Button>
            {canWrite ? (
              <>
                <Button size="small" variant="secondary" onClick={onEdit}>
                  {t("common.edit")}
                </Button>
                {certificate.source === "acme" && (
                  <Button size="small" variant="secondary" onClick={onRenew} disabled={renewing}>
                    <RefreshCw size={16} aria-hidden="true" />
                    {t("gateway.certificates.renew")}
                  </Button>
                )}
                <Button size="small" variant="secondary" onClick={onAttach}>
                  <Link2 size={16} aria-hidden="true" />
                  {t("certificates.attach")}
                </Button>
                <Button size="small" variant="danger" onClick={onDelete}>
                  <Trash2 size={16} aria-hidden="true" />
                  {t("common.delete")}
                </Button>
              </>
            ) : null}
          </div>
        }
      />

      <WorkspaceSection title={t("certificates.detail.issuance")}>
        <dl className="f-detail-grid">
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
            <dd className="mono">{certificate.acmeDomains.join(", ") || "—"}</dd>
          </div>
          <div>
            <dt>{t("certificates.detail.autoRenew")}</dt>
            <dd>{certificate.autoRenew ? t("common.enabled") : t("common.disabled")}</dd>
          </div>
          {certificate.lastError ? (
            <div>
              <dt>{t("certificates.detail.lastError")}</dt>
              <dd>{certificate.lastError}</dd>
            </div>
          ) : null}
        </dl>
      </WorkspaceSection>

      <WorkspaceSection title={t("certificates.detail.materials")}>
        {certificate.materials.length === 0 ? (
          <p className="f-muted">{t("certificates.detail.noMaterial")}</p>
        ) : (
          <ul className="f-detail-list">
            {certificate.materials.map((material, index) => (
              <li key={`${material.keyFingerprint}-${index}`}>
                <span className="mono">{material.keyFingerprint}</span>
                <small className="f-muted"> · {material.cert.split("\n")[0]}</small>
              </li>
            ))}
          </ul>
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("certificates.detail.bindings")}>
        {certificate.bindings.length === 0 ? (
          <EmptyState
            title={t("certificates.detail.noBindings")}
            action={canWrite ? (
              <Button size="small" variant="primary" onClick={onAttach}>
                {t("certificates.attach")}
              </Button>
            ) : undefined}
          />
        ) : (
          <ResourceTable
            caption={t("certificates.detail.bindings")}
            rows={certificate.bindings}
            columns={columns}
            rowKey={(binding) => binding.bindingId}
          />
        )}
      </WorkspaceSection>

      {detach ? (
        <ConfirmDialog
          title={t("certificates.detach")}
          message={t("certificates.detachConfirm")}
          busy={detachingId === detach.bindingId}
          onConfirm={() => {
            onDetach(detach.bindingId);
            setDetach(null);
          }}
          onClose={() => setDetach(null)}
        />
      ) : null}
    </>
  );
}
