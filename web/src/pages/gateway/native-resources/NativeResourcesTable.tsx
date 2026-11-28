import type { NativeResource } from "@/api/types";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

export const nativeKey = (resource: NativeResource) => `${resource.kind}:${resource.resourceId}`;

export function NativeResourcesTable({
  rows,
  selectedKey,
  onSelect,
}: {
  rows: NativeResource[];
  selectedKey: string | null;
  onSelect: (resource: NativeResource) => void;
}) {
  const { t, lang } = useI18n();

  if (rows.length === 0) {
    return (
      <div className="table-empty">
        <h2>{t("gateway.nativeResources.empty")}</h2>
        <p>{t("gateway.nativeResources.emptyHint")}</p>
      </div>
    );
  }

  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            <th scope="col">{t("gateway.nativeResources.table.resource")}</th>
            <th scope="col">{t("gateway.nativeResources.table.kind")}</th>
            <th scope="col">{t("gateway.nativeResources.table.source")}</th>
            <th scope="col">{t("gateway.nativeResources.table.dependencies")}</th>
            <th scope="col">{t("gateway.nativeResources.table.status")}</th>
            <th scope="col">{t("gateway.nativeResources.table.updated")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => {
            const key = nativeKey(row);
            const selected = key === selectedKey;

            return (
              <tr
                key={key}
                className={`is-clickable${selected ? " is-selected" : ""}`}
                onClick={() => onSelect(row)}
                aria-selected={selected}
              >
                <td>
                  <div className="cell-primary">
                    <b>{row.resourceId}</b>
                    <span>{row.secretFields.length > 0
                      ? `${row.secretFields.length} ${t("gateway.nativeResources.leaf.secretFields")}`
                      : "—"}</span>
                  </div>
                </td>
                <td>
                  <span className="tag tag--dim">{row.kind}</span>
                </td>
                <td>{t(`gateway.nativeResources.source.${row.source}`)}</td>
                <td className="tnum">{row.dependencies.length}</td>
                <td>
                  <StatusMark
                    status={row.enabled ? "active" : "disabled"}
                    label={t(`gateway.nativeResources.status.${row.enabled ? "enabled" : "disabled"}`)}
                  />
                </td>
                <td className="tnum">{formatDateTime(row.updatedAt, lang)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
