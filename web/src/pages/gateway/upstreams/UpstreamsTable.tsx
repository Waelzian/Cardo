import type { UpstreamCluster } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function UpstreamsTable({
  rows,
  selectedId,
  onSelect,
}: {
  rows: UpstreamCluster[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const { t } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.upstreams.empty")}</h2>
        <p>{t("gateway.upstreams.emptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("gateway.upstreams.table.name")}</th>
            <th scope="col">{t("gateway.upstreams.table.scheme")}</th>
            <th scope="col">{t("gateway.upstreams.table.lb")}</th>
            <th scope="col">{t("gateway.upstreams.table.passHost")}</th>
            <th scope="col">{t("gateway.upstreams.table.destinations")}</th>
            <th scope="col">{t("gateway.upstreams.table.routes")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const selected = row.id === selectedId;
            const active = row.destinations.filter((item) => item.enabled).length;

            return (
              <tr
                key={row.id}
                className={`is-clickable${selected ? " is-selected" : ""}`}
                onClick={() => onSelect(row.id)}
                aria-selected={selected}
              >
                <td className="cell-strong">{row.name}</td>
                <td className="tnum">{row.scheme}</td>
                <td>{labels.lbType(row.lbType)}</td>
                <td>{labels.passHost(row.passHost)}</td>
                <td>
                  {active === 0 ? (
                    <StatusMark status="disabled" label={`0 / ${row.destinations.length}`} />
                  ) : (
                    <span className="tnum">
                      {active} / {row.destinations.length}
                    </span>
                  )}
                </td>
                <td className="cell-num">{row.routeCount}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
