import type { GatewayApplication } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

export function ApplicationsTable({
  rows,
  selectedId,
  onSelect,
}: {
  rows: GatewayApplication[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.applications.empty")}</h2>
        <p>{t("gateway.applications.emptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("gateway.applications.table.name")}</th>
            <th scope="col">{t("gateway.applications.table.resource")}</th>
            <th scope="col">{t("gateway.applications.table.routes")}</th>
            <th scope="col">{t("gateway.applications.table.status")}</th>
            <th scope="col">{t("gateway.applications.table.updated")}</th>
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
                <td>
                  <div className="cell-primary">
                    <b>{row.name}</b>
                    <span>{row.description ?? row.id.slice(0, 8)}</span>
                  </div>
                </td>
                <td>{row.resourceDisplayName ?? row.resourceIdentifier ?? <span className="muted">—</span>}</td>
                <td className="cell-num">{row.routeCount}</td>
                <td>
                  <StatusMark status={row.enabled ? "active" : "disabled"} />
                </td>
                <td className="cell-num">{formatDateTime(row.updatedAt, lang)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
