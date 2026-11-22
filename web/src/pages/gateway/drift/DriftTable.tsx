import type { DriftReport } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function DriftTable({
  rows,
  selectedId,
  onSelect,
}: {
  rows: DriftReport[];
  selectedId: string | null;
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.drift.empty")}</h2>
        <p>{t("gateway.drift.emptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("gateway.drift.table.summary")}</th>
            <th scope="col">{t("gateway.drift.table.status")}</th>
            <th scope="col">{t("gateway.drift.table.items")}</th>
            <th scope="col">{t("gateway.drift.table.detected")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const selected = row.id === selectedId;
            const status = labels.drift(row.status);

            return (
              <tr
                key={row.id}
                className={`is-clickable${selected ? " is-selected" : ""}`}
                onClick={() => onSelect(row.id)}
                aria-selected={selected}
              >
                <td>
                  <div className="cell-primary">
                    <b>{row.summary ?? row.id.slice(0, 8)}</b>
                    <span className="tnum">{row.releaseId?.slice(0, 8) ?? "—"}</span>
                  </div>
                </td>
                <td>
                  <StatusMark status={status.status} label={status.label} />
                </td>
                <td className="cell-num">{row.items.length}</td>
                <td className="cell-num">{formatDateTime(row.detectedAt, lang)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
