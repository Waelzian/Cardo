import { Plus, RefreshCw } from "lucide-react";
import { Link } from "react-router-dom";
import type { GatewayCertificate } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Pagination } from "@/shared/components/layout/Pagination";
import { Button } from "@/shared/components/ui/Button";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { CertificatesTable } from "./CertificatesTable";

export function CertificatesListView({
  canWrite,
  canReadIssuers,
  summary,
  search,
  usage,
  status,
  statusOptions,
  onSearch,
  onUsage,
  onStatus,
  refreshing,
  onRefresh,
  total,
  rows,
  error,
  loading,
  onRetry,
  onSelect,
  onNew,
  page,
  onPage,
  pageSize,
  notice,
}: {
  canWrite: boolean;
  canReadIssuers: boolean;
  summary: { label: string; value: number | string }[];
  search: string;
  usage: string;
  status: string;
  statusOptions: [string, string][];
  onSearch: (value: string) => void;
  onUsage: (value: string) => void;
  onStatus: (value: string) => void;
  refreshing: boolean;
  onRefresh: () => void;
  total: number;
  rows: GatewayCertificate[];
  error: boolean;
  loading: boolean;
  onRetry: () => void;
  onSelect: (id: string) => void;
  onNew: () => void;
  page: number;
  onPage: (page: number) => void;
  pageSize: number;
  notice: string | null;
}) {
  const { t } = useI18n();

  return (
    <>
      <WorkspaceHeading
        title={t("gateway.certificates.title")}
        description={t("gateway.certificates.subtitle")}
        actions={
          <>
            {canReadIssuers ? (
              <Link className="f-button f-button--quiet f-button--small" to="/identity/certificate-issuers">
                {t("settings.certificateIssuers.title")}
              </Link>
            ) : null}
            {canWrite ? (
              <Button variant="primary" onClick={onNew}>
                <Plus size={17} aria-hidden="true" />{t("gateway.certificates.new")}
              </Button>
            ) : null}
          </>
        }
      />
      {notice ? <p className="f-notice" role="note">{notice}</p> : null}
      <dl className="f-summary">
        {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
      </dl>

      <div className="identity-toolbar">
        <Input type="search" value={search} placeholder={t("common.search")}
          aria-label={t("common.search")}
          onChange={(event) => onSearch(event.target.value)} />
        <Select value={usage} aria-label={t("gateway.certificates.form.usage")}
          onChange={(event) => onUsage(event.target.value)}>
          <option value="all">{t("common.all")}</option>
          <option value="server">{t("gateway.certificates.usage.server")}</option>
          <option value="client">{t("gateway.certificates.usage.client")}</option>
        </Select>
        <Select value={status} aria-label={t("common.status")}
          onChange={(event) => onStatus(event.target.value)}>
          <option value="all">{t("common.all")}</option>
          {statusOptions.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
        </Select>
        <Button size="small" variant="quiet" busy={refreshing} onClick={onRefresh}>
          <RefreshCw size={16} aria-hidden="true" />{t("common.refresh")}
        </Button>
        <span className="identity-toolbar-count">{total} {t("gateway.certificates.title")}</span>
      </div>

      <section aria-label={t("gateway.certificates.title")} aria-busy={refreshing}>
        {error && rows.length === 0 ? (
          <div className="f-load-error" role="alert">
            <h2>{t("gateway.certificates.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
          </div>
        ) : loading && rows.length === 0 ? (
          <TableSkeleton label={t("common.loading")} columns={6} rows={5} />
        ) : (
          <CertificatesTable rows={rows} onSelect={onSelect} />
        )}
        {total > pageSize && (
          <div className="identity-list-foot">
            <Pagination page={page} pageSize={pageSize} total={total} onPage={onPage} />
          </div>
        )}
      </section>
    </>
  );
}
