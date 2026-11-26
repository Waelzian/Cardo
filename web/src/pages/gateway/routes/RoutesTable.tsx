import type { GatewayRoute } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function RoutesTable({
  rows,
  selectedId,
  onSelect,
  onCreate,
}: {
  rows: GatewayRoute[];
  selectedId: string | null;
  onSelect: (id: string) => void;
  onCreate?: () => void;
}) {
  const { t } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.routes.empty")}</h2>
        <p>{t("gateway.routes.emptyHint")}</p>
        {onCreate ? (
          <button type="button" className="btn btn-primary btn-small" onClick={onCreate}>
            {t("gateway.routes.emptyCreate")}
          </button>
        ) : null}
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table route-table">
        <thead>
          <tr>
            <th scope="col">{t("gateway.routes.table.name")}</th>
            <th scope="col">{t("gateway.routes.table.matching")}</th>
            <th scope="col">{t("gateway.routes.table.protection")}</th>
            <th scope="col">{t("gateway.routes.table.upstream")}</th>
            <th scope="col">{t("gateway.routes.table.status")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const selected = row.id === selectedId;
            const methods = row.methods.length > 0 ? ` · ${row.methods.join("/")}` : "";
            const matching =
              row.kind === "stream"
                ? `:${row.serverPort ?? "—"}${row.sni ? ` · ${row.sni}` : ""}${row.snis.length ? ` · ${t("gateway.routes.sniCount", { count: row.snis.length })}` : ""}`
                : `${row.paths.map((path) => path.value).join(", ") || "—"}${methods}`;

            return (
              <tr
                key={row.id}
                className={`is-clickable${selected ? " is-selected" : ""}`}
                onClick={() => onSelect(row.id)}
                onKeyDown={(event) => {
                  if (event.key === "Enter" || event.key === " ") {
                    event.preventDefault();
                    onSelect(row.id);
                  }
                }}
                tabIndex={0}
                aria-selected={selected}
              >
                <td>
                  <div className="cell-primary">
                    <b>{row.name}</b>
                    <span className="cell-subline">
                      <span>{row.applicationName}</span>
                      <span className="tag">{labels.routeKind(row.kind)}</span>
                    </span>
                  </div>
                </td>
                <td className="tnum" data-label={t("gateway.routes.table.matching")} title={matching}>
                  {matching}
                </td>
                <td data-label={t("gateway.routes.table.protection")}>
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
                <td className="cell-truncate" data-label={t("gateway.routes.table.upstream")} title={row.upstreamClusterName}>
                  {row.upstreamClusterName}
                </td>
                <td data-label={t("gateway.routes.table.status")}>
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
