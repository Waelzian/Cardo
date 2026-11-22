import type { GatewayConsumer } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";

export function ConsumersTable({
  rows,
  selectedId,
  onSelect,
}: {
  rows: GatewayConsumer[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const { t } = useI18n();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.consumers.empty")}</h2>
        <p>{t("gateway.consumers.emptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">username</th>
            <th scope="col">{t("common.displayName")}</th>
            <th scope="col">{t("gateway.consumers.group")}</th>
            <th scope="col">{t("gateway.consumers.credentials")}</th>
            <th scope="col">{t("gateway.consumers.bindings")}</th>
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
                    <b>{row.username}</b>
                    <span className="tnum">{row.id.slice(0, 8)}</span>
                  </div>
                </td>
                <td>{row.displayName}</td>
                <td>{row.consumerGroupName ?? "—"}</td>
                <td className="cell-num">{row.credentialCount}</td>
                <td className="cell-num">{row.bindingCount}</td>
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
