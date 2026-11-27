import { RefreshCw } from "lucide-react";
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
  status,
  onStatus,
  onRefresh,
  refreshing,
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
  status: string;
  onStatus: (value: string) => void;
  onRefresh: () => void;
  refreshing: boolean;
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
                <option value="server">{t("gateway.certificates.usage.server")}</option>
                <option value="client">{t("gateway.certificates.usage.client")}</option>
              </select>
            </label>

            <label className="field">
              <span className="sr-only">{t("common.status")}</span>
              <select value={status} onChange={(event) => onStatus(event.target.value)}>
                <option value="all">{t("common.all")}</option>
                <option value="attention">{t("gateway.certificates.attention")}</option>
                <option value="expiring">{t("gateway.certificates.status.expiring")}</option>
                <option value="expired">{t("gateway.certificates.status.expired")}</option>
                <option value="failed">{t("gateway.certificates.status.failed")}</option>
                <option value="sync_pending">{t("gateway.certificates.status.syncPending")}</option>
                <option value="sync_failed">{t("gateway.certificates.status.syncFailed")}</option>
                <option value="issuing">{t("gateway.certificates.status.issuing")}</option>
              </select>
            </label>

            <button
              type="button"
              className="btn btn-small btn-quiet"
              onClick={onRefresh}
              disabled={refreshing}
            >
              <RefreshCw size={13} strokeWidth={1.5} aria-hidden="true" />
              {t("common.refresh")}
            </button>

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
