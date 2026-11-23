import type { GatewayRoute } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function RoutesTable({
  rows,
  selectedId,
  onSelect,
}: {
  rows: GatewayRoute[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const { t } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.routes.empty")}</h2>
        <p>{t("gateway.routes.emptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("gateway.routes.table.name")}</th>
            <th scope="col">{t("gateway.routes.table.kind")}</th>
            <th scope="col">{t("gateway.routes.table.application")}</th>
            <th scope="col">{t("gateway.routes.table.matching")}</th>
            <th scope="col">{t("gateway.routes.table.protection")}</th>
            <th scope="col">{t("gateway.routes.table.upstream")}</th>
            <th scope="col">{t("gateway.routes.table.status")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const selected = row.id === selectedId;
            const matching =
              row.kind === "stream"
                ? `:${row.serverPort ?? "—"}${row.sni ? ` · ${row.sni}` : ""}${row.snis.length ? ` · ${row.snis.length} sni` : ""}`
                : row.paths.map((path) => path.value).join(", ") || "—";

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
                    <span className="tnum">{row.id.slice(0, 8)}</span>
                  </div>
                </td>
                <td>
                  <span className="tag">{labels.routeKind(row.kind)}</span>
                </td>
                <td>{row.applicationName}</td>
                <td className="tnum">{matching}</td>
                <td>
                  <span className="tag">{labels.protection(row.protection)}</span>
                  {row.consumerBinding ? (
                    <span className="muted">
                      {" "}
                      ·{" "}
                      {row.consumerBinding.consumerGroupName
                        ?? row.consumerBinding.consumerNames.join(", ")}
                    </span>
                  ) : null}
                </td>
                <td>{row.upstreamClusterName}</td>
                <td>
                  <StatusMark status={row.enabled ? "active" : "disabled"} />
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
