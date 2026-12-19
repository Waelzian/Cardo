import { ArrowLeft, Link2, RefreshCw, Trash2 } from "lucide-react";
import { useState } from "react";
import type { Certificate, CertificateBindingSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { CertificateDetailMeta } from "./CertificateDetailMeta";
import {
  bindingBadgeStatus,
  bindingStatusLabel,
} from "./certificateFormat";

export function CertificateDetail({
  certificate,
  issuerName,
  canWrite,
  canManageBindings,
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
  canManageBindings: boolean;
  renewing: boolean;
  detachingId: string | null;
  onBack: () => void;
  onEdit: () => void;
  onRenew: () => void;
  onDelete: () => void;
  onAttach: () => void;
  onDetach: (bindingId: string) => void;
}) {
  const { t } = useI18n();
  const [detach, setDetach] = useState<CertificateBindingSummary | null>(null);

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
    ...(canManageBindings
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
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />
        {t("common.back")}
      </Button>
      <WorkspaceHeading
        title={certificate.name}
        description={`${certificate.source} · v${certificate.materialVersion}`}
        actions={canWrite ? (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            {certificate.source === "acme" && (
              <Button variant="secondary" onClick={onRenew} disabled={renewing}>
                <RefreshCw size={16} aria-hidden="true" />
                {t("gateway.certificates.renew")}
              </Button>
            )}
            {canManageBindings ? (
              <Button variant="secondary" onClick={onAttach}>
                <Link2 size={16} aria-hidden="true" />
                {t("certificates.attach")}
              </Button>
            ) : null}
            <Button variant="danger" onClick={onDelete}>
              <Trash2 size={16} aria-hidden="true" />
              {t("common.delete")}
            </Button>
          </>
        ) : null}
      />

      <WorkspaceSection title={t("certificates.detail.issuance")}>
        <CertificateDetailMeta certificate={certificate} issuerName={issuerName} />
      </WorkspaceSection>

      <WorkspaceSection title={t("certificates.detail.materials")}>
        {certificate.materials.length === 0 ? (
          <p className="f-muted">{t("certificates.detail.noMaterial")}</p>
        ) : (
          <ul className="workspace-list">
            {certificate.materials.map((material, index) => {
              const certBlocks = (material.cert.match(/-----BEGIN CERTIFICATE-----/g) ?? []).length;
              const sizeBytes = new TextEncoder().encode(material.cert).length;
              return (
                <li key={`${material.keyFingerprint}-${index}`}>
                  <span className="mono">{material.keyFingerprint}</span>
                  <small className="f-muted">
                    {t("certificates.detail.pemSummary", { count: certBlocks || 1, bytes: sizeBytes })}
                  </small>
                </li>
              );
            })}
          </ul>
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("certificates.detail.bindings")}>
        {certificate.bindings.length === 0 ? (
          <EmptyState
            title={t("certificates.detail.noBindings")}
            action={canManageBindings ? (
              <Button size="small" variant="secondary" onClick={onAttach}>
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
