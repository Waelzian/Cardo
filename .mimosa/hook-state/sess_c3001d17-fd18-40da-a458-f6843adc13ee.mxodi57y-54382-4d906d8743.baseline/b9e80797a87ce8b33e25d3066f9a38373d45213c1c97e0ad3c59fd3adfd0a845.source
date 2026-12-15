import { Plus } from "lucide-react";
import { errorMessage } from "@/panel/api";
import type { Certificate, CertificateSummary } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Pagination } from "@/shared/components/layout/Pagination";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { CertificateList } from "./CertificateList";
import { CertificateTabs, type CertificateTab } from "./CertificateTabs";

const PAGE_SIZE = 25;

type CertificatesListViewProps = {
  tab: CertificateTab;
  showIssuers: boolean;
  onTab: (tab: CertificateTab) => void;
  canWrite: boolean;
  summary: CertificateSummary | undefined;
  rows: Certificate[];
  total: number | undefined;
  loading: boolean;
  fetching: boolean;
  error: unknown;
  isError: boolean;
  search: string;
  source: string;
  status: string;
  page: number;
  onSearch: (value: string) => void;
  onSource: (value: string) => void;
  onStatus: (value: string) => void;
  onPage: (page: number) => void;
  onRefresh: () => void;
  onCreate: () => void;
  onSelect: (id: string) => void;
};

/** Certificate list workspace: heading, tabs, summary, filters and table. */
export function CertificatesListView({
  tab,
  showIssuers,
  onTab,
  canWrite,
  summary,
  rows,
  total,
  loading,
  fetching,
  error,
  isError,
  search,
  source,
  status,
  page,
  onSearch,
  onSource,
  onStatus,
  onPage,
  onRefresh,
  onCreate,
  onSelect,
}: CertificatesListViewProps) {
  const { t } = useI18n();
  const summaryItems = [
    { label: t("certificates.summary.total"), value: summary?.total ?? total ?? "—" },
    { label: t("certificates.summary.attention"), value: summary?.attention ?? "—" },
    { label: t("certificates.summary.bindings"), value: summary?.bindings ?? "—" },
    { label: t("certificates.summary.bindingFailed"), value: summary?.bindingFailed ?? "—" },
  ];
  const statusOptions = [
    ["attention", t("certificates.status.attention")],
    ["expiring", t("certificates.status.expiring")],
    ["expired", t("certificates.status.expired")],
    ["failed", t("certificates.status.failed")],
    ["issuing", t("certificates.status.issuing")],
  ] as const;

  return (
    <>
      <WorkspaceHeading
        title={t("certificates.title")}
        description={t("certificates.subtitle")}
        actions={canWrite && (
          <Button variant="primary" onClick={onCreate}>
            <Plus size={17} aria-hidden="true" />
            {t("certificates.new")}
          </Button>
        )}
      />

      <CertificateTabs tab={tab} showIssuers={showIssuers} onTab={onTab} />

      <Summary items={summaryItems} name="certificates" />

      <div className="workspace-toolbar">
        <Input
          placeholder={t("certificates.search")}
          value={search}
          onChange={(event) => onSearch(event.target.value)}
        />
        <Select value={source} onChange={(event) => onSource(event.target.value)}>
          <option value="all">{t("certificates.allSources")}</option>
          <option value="manual">{t("certificates.source.manual")}</option>
          <option value="acme">{t("certificates.source.acme")}</option>
        </Select>
        <Select value={status} onChange={(event) => onStatus(event.target.value)}>
          <option value="all">{t("certificates.allStatuses")}</option>
          {statusOptions.map(([value, label]) => (
            <option key={value} value={value}>{label}</option>
          ))}
        </Select>
        <Button size="small" variant="quiet" onClick={onRefresh} busy={fetching}>
          {t("certificates.refresh")}
        </Button>
      </div>

      {isError ? (
        <div className="f-load-error" role="alert">
          <h2>{t("certificates.loadError")}</h2>
          <p>{errorMessage(error)}</p>
          <Button size="small" onClick={onRefresh}>{t("common.retry")}</Button>
        </div>
      ) : loading ? (
        <TableSkeleton label={t("common.loading")} columns={6} rows={5} />
      ) : (
        <>
          <CertificateList rows={rows} onSelect={onSelect} />
          {total != null && total > PAGE_SIZE && (
            <div className="workspace-list-foot">
              <Pagination page={page} pageSize={PAGE_SIZE} total={total} onPage={onPage} />
            </div>
          )}
        </>
      )}
    </>
  );
}
