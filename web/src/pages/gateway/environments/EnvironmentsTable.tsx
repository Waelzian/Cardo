import type { GatewayEnvironment } from "@/api/types";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

export function EnvironmentsTable({
  rows,
  selectedId,
  onSelect,
}: {
  rows: GatewayEnvironment[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.environments.empty")}</h2>
        <p>{t("gateway.environments.emptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("gateway.environments.table.name")}</th>
            <th scope="col">{t("gateway.environments.description")}</th>
            <th scope="col">{t("gateway.environments.table.deployments")}</th>
            <th scope="col">{t("gateway.environments.table.updated")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const selected = row.id === selectedId;

            return (
              <tr
                key={row.id}
                className={`is-clickable${selected ? " is-selected" : ""}`}
                onClick={() => onSelect(row.id)}
                aria-selected={selected}
              >
                <td className="cell-strong">{row.name}</td>
                <td>{row.description ?? <span className="muted">—</span>}</td>
                <td className="cell-num">{row.deploymentCount}</td>
                <td className="cell-num">{formatDateTime(row.updatedAt, lang)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
