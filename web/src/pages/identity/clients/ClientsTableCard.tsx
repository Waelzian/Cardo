import type { ClientSummary, OidcClientType } from "@/api/types";
import { Pagination } from "@/components/layout/Pagination";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

export function ClientsTableCard({
  rows,
  total,
  page,
  pageSize,
  search,
  type,
  enabled,
  selectedId,
  onSearch,
  onType,
  onEnabled,
  onPage,
  onSelect,
}: {
  rows: ClientSummary[];
  total: number;
  page: number;
  pageSize: number;
  search: string;
  type: string;
  enabled: string;
  selectedId: string | null;
  onSearch: (value: string) => void;
  onType: (value: string) => void;
  onEnabled: (value: string) => void;
  onPage: (page: number) => void;
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();

  return (
    <section className="list-card" aria-label={t("clients.title")}>
      <div className="table-toolbar">
        <label className="field field-search">
          <span className="sr-only">{t("clients.searchPlaceholder")}</span>
          <input
            id="page-search"
            type="search"
            value={search}
            onChange={(event) => onSearch(event.target.value)}
            placeholder={t("clients.searchPlaceholder")}
          />
        </label>

        <label className="field">
          <span className="sr-only">{t("clients.type")}</span>
          <select value={type} onChange={(event) => onType(event.target.value)}>
            <option value="all">{t("clients.typeAll")}</option>
            {(["web", "spa", "native", "device", "service"] as OidcClientType[]).map((value) => (
              <option key={value} value={value}>
                {value}
              </option>
            ))}
          </select>
        </label>

        <label className="field">
          <span className="sr-only">{t("common.status")}</span>
          <select value={enabled} onChange={(event) => onEnabled(event.target.value)}>
            <option value="all">{t("clients.enabledAll")}</option>
            <option value="true">{t("common.enabled")}</option>
            <option value="false">{t("common.disabled")}</option>
          </select>
        </label>

        <span className="toolbar-count tnum">
          {total} {t("common.rows")}
        </span>
      </div>

      {rows.length === 0 ? (
        <div className="table-empty">
          <h2>{t("clients.empty")}</h2>
        </div>
      ) : (
        <div className="table-scroll">
          <table className="data-table">
            <thead>
              <tr>
                <th>{t("clients.clientId")}</th>
                <th>{t("common.name")}</th>
                <th>{t("clients.type")}</th>
                <th>{t("common.status")}</th>
                <th>{t("clients.consentMode")}</th>
                <th>{t("common.updated")}</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((client) => (
                <tr
                  key={client.id}
                  className={`is-clickable${client.id === selectedId ? " is-selected" : ""}`}
                  onClick={() => onSelect(client.id)}
                >
                  <td className="mono cell-strong">{client.clientId}</td>
                  <td>{client.displayName}</td>
                  <td className="cell-num">{client.type}</td>
                  <td>
                    <span className={`status status--${client.enabled ? "active" : "disabled"}`}>
                      <i aria-hidden="true" />
                      {client.enabled ? t("common.enabled") : t("common.disabled")}
                    </span>
                  </td>
                  <td className="cell-num">
                    {client.consentMode === "preauthorized"
                      ? t("clients.consentPreauthorized")
                      : t("clients.consentUser")}
                  </td>
                  <td className="cell-num">{formatDateTime(client.updatedAt, lang)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <footer className="list-foot">
        <span className="tnum">
          {t("common.total")} {total}
        </span>
        <Pagination page={page} pageSize={pageSize} total={total} onPage={onPage} />
      </footer>
    </section>
  );
}
