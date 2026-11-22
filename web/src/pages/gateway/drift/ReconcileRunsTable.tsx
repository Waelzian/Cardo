import type { ReconcileRun } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function ReconcileRunsTable({ rows }: { rows: ReconcileRun[] }) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.drift.runs.empty")}</h2>
        <p>{t("gateway.drift.reconcileConfirm")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("gateway.drift.table.status")}</th>
            <th scope="col">{t("gateway.drift.runs.steps")}</th>
            <th scope="col">{t("gateway.drift.runs.started")}</th>
            <th scope="col">{t("gateway.releases.detail.completed")}</th>
            <th scope="col">{t("gateway.drift.runs.error")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const status = labels.run(row.status);

            return (
              <tr key={row.id}>
                <td>
                  <StatusMark status={status.status} label={status.label} />
                </td>
                <td className="cell-num">{row.steps.length}</td>
                <td className="cell-num">{formatDateTime(row.startedAt, lang)}</td>
                <td className="cell-num">{formatDateTime(row.completedAt, lang)}</td>
                <td>{row.errorSummary ?? <span className="muted">—</span>}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
