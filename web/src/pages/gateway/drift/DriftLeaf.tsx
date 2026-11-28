import type { DriftReport } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { useGatewayLabels, shortHash } from "../shared/gatewayFormat";

export function DriftLeaf({
  report,
  canPublish,
  reconciling,
  onReconcile,
  onFix,
  onAccept,
  onIgnore,
  onDeleteOrphan,
}: {
  report: DriftReport;
  canPublish: boolean;
  reconciling: boolean;
  onReconcile: () => void;
  onFix: (item: DriftReport["items"][number]) => void;
  onAccept: (item: DriftReport["items"][number]) => void;
  onIgnore: (item: DriftReport["items"][number]) => void;
  onDeleteOrphan: (item: DriftReport["items"][number]) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();
  const status = labels.drift(report.status);

  return (
    <DetailLeaf
      recordLabel={`${t("gateway.drift.leafRecord")} · ${report.id.slice(0, 8)}`}
      title={report.summary ?? report.id.slice(0, 8)}
      subtitle={
        report.convergenceState === "converged"
          ? t("gateway.releases.status.converged")
          : t("gateway.drift.convergence.pending")
      }
      status={{ status: status.status, label: status.label }}
      footerLeft="gateway.drift_reports"
      footerRight={formatDateTime(report.resolvedAt ?? report.detectedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.drift.table.items")}</dt>
          <dd className="tnum">{report.items.length}</dd>
        </div>
        <div>
          <dt>{t("gateway.drift.release")}</dt>
          <dd className="tnum">{report.releaseId?.slice(0, 8) ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.drift.table.detected")}</dt>
          <dd className="tnum">{formatDateTime(report.detectedAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("gateway.drift.status.resolved")}</dt>
          <dd className="tnum">{formatDateTime(report.resolvedAt, lang)}</dd>
        </div>
      </dl>

      {canPublish && report.status === "open" ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onReconcile} disabled={reconciling}>
            {reconciling ? t("gateway.drift.reconciling") : t("gateway.drift.reconcile")}
          </button>
        </div>
      ) : null}

      <h3>{t("gateway.drift.table.items")}</h3>
      <div className="drift-items">
        {report.items.length === 0 ? (
          <p className="hint">{t("gateway.drift.noDriftHint")}</p>
        ) : (
          report.items.map((item) => (
            <div className="drift-row" key={`${item.kind}-${item.resourceId}-${item.type}`}>
              <span className={`tag drift-tag drift-tag--${item.type}`}>
                {labels.itemType(item.type)}
              </span>
              <span className="tnum">
                {item.kind} · {item.resourceId.slice(0, 12)}
              </span>
              <span className="tnum muted">
                {shortHash(item.expectedHash)} → {shortHash(item.observedHash)}
              </span>
              {canPublish && report.status === "open" ? (
                <span className="drift-actions">
                  {item.type === "orphan" ? (
                    <button type="button" className="btn btn-small" onClick={() => onDeleteOrphan(item)}>
                      {t("gateway.drift.action.deleteOrphan")}
                    </button>
                  ) : (
                    <button type="button" className="btn btn-small" onClick={() => onFix(item)}>
                      {t("gateway.drift.action.fix")}
                    </button>
                  )}
                  <button type="button" className="btn btn-small" onClick={() => onAccept(item)}>
                    {t("gateway.drift.action.accept")}
                  </button>
                  <button type="button" className="btn btn-small" onClick={() => onIgnore(item)}>
                    {t("gateway.drift.action.ignore")}
                  </button>
                </span>
              ) : null}
            </div>
          ))
        )}
      </div>
    </DetailLeaf>
  );
}
