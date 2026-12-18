import type { AppDeploymentDetail } from "@/shared/api/types";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { useAppLabels } from "./appsFormat";
import "./AppStoreWorkspace.css";

export function DeploymentOperations({ detail, canApprove, canCancel, onApprove, onReject, onCancel }: {
  detail: AppDeploymentDetail;
  canApprove: boolean;
  canCancel: boolean;
  onApprove: (operationId: string) => void;
  onReject: (operationId: string) => void;
  onCancel: (operationId: string) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useAppLabels();

  if (detail.operations.length === 0) {
    return <EmptyState title={t("apps.deployments.detail.operations")} />;
  }

  return (
    <ol className="apps-operations">
      {detail.operations.map((operation) => (
        <li key={operation.id} className="apps-operation">
          <header>
            <div>
              <strong>{labels.operation(operation.action)}</strong>
              <StatusBadge tone={labels.statusTone(
                operation.status === "succeeded" ? "running" : operation.status === "rejected" ? "failed" : operation.status,
              )}>
                {labels.operationStatus(operation.status)}
              </StatusBadge>
            </div>
            <span className="mono">{formatDateTime(operation.createdAt, lang)}</span>
          </header>
          <dl className="apps-meta">
            <div><dt>{t("apps.deployments.detail.requestedBy")}</dt><dd>{operation.requestedByName ?? "—"}</dd></div>
            {operation.approvedByName && (
              <div><dt>{t("apps.deployments.detail.approvedBy")}</dt><dd>{operation.approvedByName}</dd></div>
            )}
            {operation.expiresAt && (
              <div><dt>{t("apps.deployments.detail.expires")}</dt><dd className="mono">{formatDateTime(operation.expiresAt, lang)}</dd></div>
            )}
            {operation.error && (
              <div><dt>{t("apps.deployments.detail.operationError")}</dt><dd>{operation.error}</dd></div>
            )}
          </dl>
          {operation.steps.length > 0 && (
            <details>
              <summary>{t("apps.deployments.detail.steps")} · {operation.steps.length}</summary>
              <ol className="apps-steps-list">
                {operation.steps.map((step) => (
                  <li key={step.sequence}>
                    <span className="mono">{String(step.sequence).padStart(2, "0")}</span>
                    <span>{step.phase}</span>
                    <span>{labels.stepStatus(step.status)}</span>
                    {step.message && <span className="f-field__hint">{step.message}</span>}
                  </li>
                ))}
              </ol>
            </details>
          )}
          {(operation.status === "pending_approval" || operation.status === "queued") && (
            <div className="f-workspace-actions">
              {canApprove && operation.status === "pending_approval" && (
                <button type="button" className="f-button f-button--quiet" onClick={() => onReject(operation.id)}>
                  {t("apps.operation.reject")}
                </button>
              )}
              {canCancel && (
                <button type="button" className="f-button f-button--quiet" onClick={() => onCancel(operation.id)}>
                  {t("apps.operation.cancel")}
                </button>
              )}
              {canApprove && operation.status === "pending_approval" && (
                <button type="button" className="f-button f-button--primary" onClick={() => onApprove(operation.id)}>
                  {t("apps.operation.approve")}
                </button>
              )}
            </div>
          )}
        </li>
      ))}
    </ol>
  );
}
