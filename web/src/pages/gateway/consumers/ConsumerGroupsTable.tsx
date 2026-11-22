import type { GatewayConsumerGroup } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";

export function ConsumerGroupsTable({
  rows,
  selectedId,
  onSelect,
}: {
  rows: GatewayConsumerGroup[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const { t } = useI18n();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.consumers.groupsEmpty")}</h2>
        <p>{t("gateway.consumers.groupsEmptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("common.name")}</th>
            <th scope="col">{t("common.description")}</th>
            <th scope="col">{t("gateway.consumers.title")}</th>
            <th scope="col">{t("gateway.consumers.bindings")}</th>
            <th scope="col">{t("gateway.routes.pluginsTitle")}</th>
            <th scope="col">{t("common.status")}</th>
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
                    <span className="tnum">{row.id.slice(0, 8)}</span>
                  </div>
                </td>
                <td>{row.description ?? "—"}</td>
                <td className="cell-num">{row.consumerCount}</td>
                <td className="cell-num">{row.bindingCount}</td>
                <td className="tnum">{Object.keys(row.plugins).length}</td>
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
