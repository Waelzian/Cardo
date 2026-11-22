import type { GatewayCertificate } from "@/api/types";
import { Pagination } from "@/components/layout/Pagination";
import { useI18n } from "@/i18n/I18nProvider";
import { CertificatesTable } from "./CertificatesTable";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";

export const CERTIFICATE_PAGE_SIZE = 25;

export function CertificatesListCard({
  deploymentId,
  rows,
  total,
  loading,
  selectedId,
  onSelect,
  search,
  onSearch,
  usage,
  onUsage,
  page,
  onPage,
}: {
  deploymentId: string | null;
  rows: GatewayCertificate[];
  total: number;
  loading: boolean;
  selectedId: string | null;
  onSelect: (id: string) => void;
  search: string;
  onSearch: (value: string) => void;
  usage: string;
  onUsage: (value: string) => void;
  page: number;
  onPage: (page: number) => void;
}) {
  const { t } = useI18n();

  return (
    <section className="list-card" aria-label={t("gateway.certificates.title")}>
      {!deploymentId ? (
        <GatewayScopeEmpty />
      ) : (
        <>
          <div className="table-toolbar">
            <label className="field field-search">
              <span className="sr-only">{t("common.search")}</span>
              <input
                type="search"
                value={search}
                onChange={(event) => onSearch(event.target.value)}
                placeholder={t("common.search")}
              />
            </label>

            <label className="field">
              <span className="sr-only">{t("gateway.certificates.form.usage")}</span>
              <select value={usage} onChange={(event) => onUsage(event.target.value)}>
                <option value="all">{t("common.all")}</option>
                <option value="server">server</option>
                <option value="client">client</option>
              </select>
            </label>

            <span className="toolbar-count tnum">
              {total} {t("gateway.certificates.title")}
            </span>
          </div>

          {loading && rows.length === 0 ? (
            <div className="loading-block">
              <span className="spinner" aria-hidden="true" />
              {t("common.loading")}
            </div>
          ) : (
            <CertificatesTable rows={rows} selectedId={selectedId} onSelect={onSelect} />
          )}

          <footer className="list-foot">
            <span className="tnum">
              {t("common.total")} {total}
            </span>
            <Pagination
              page={page}
              pageSize={CERTIFICATE_PAGE_SIZE}
              total={total}
              onPage={onPage}
            />
          </footer>
        </>
      )}
    </section>
  );
}
