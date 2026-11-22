import type { DeploymentSummary } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function DeploymentsTable({
  rows,
  selectedId,
  onSelect,
}: {
  rows: DeploymentSummary[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.environments.deploymentEmpty")}</h2>
        <p>{t("gateway.noDeploymentHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("gateway.environments.table.name")}</th>
            <th scope="col">{t("gateway.environments.table.health")}</th>
            <th scope="col">{t("gateway.environments.table.adminUrl")}</th>
            <th scope="col">{t("gateway.environments.table.apps")}</th>
            <th scope="col">{t("gateway.environments.table.routes")}</th>
            <th scope="col">{t("gateway.environments.table.clusters")}</th>
            <th scope="col">{t("gateway.environments.table.updated")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const selected = row.id === selectedId;
            const health = labels.health(row.lastHealthStatus);

            return (
              <tr
                key={row.id}
                className={`is-clickable${selected ? " is-selected" : ""}`}
                onClick={() => onSelect(row.id)}
                aria-selected={selected}
              >
                <td>
                  <div className="cell-primary">
                    <b>{row.name}</b>
                    <span className="tnum">
                      {row.apisixVersion ? `APISIX ${row.apisixVersion}` : "—"}
                    </span>
                  </div>
                </td>
                <td>
                  <StatusMark status={health.status} label={health.label} />
                </td>
                <td className="tnum">{row.adminUrl}</td>
                <td className="cell-num">{row.applicationCount}</td>
                <td className="cell-num">{row.routeCount}</td>
                <td className="cell-num">{row.clusterCount}</td>
                <td className="cell-num">{formatDateTime(row.updatedAt, lang)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
