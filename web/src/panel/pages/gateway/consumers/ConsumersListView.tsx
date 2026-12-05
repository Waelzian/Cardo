import { Plus } from "lucide-react";
import type { GatewayConsumer, GatewayConsumerGroup } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Pagination } from "@/shared/components/layout/Pagination";
import { Button } from "@/shared/components/ui/Button";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ConsumerGroupsTable } from "./ConsumerGroupsTable";
import { ConsumersTable } from "./ConsumersTable";
import type { ConsumersTab } from "./useConsumersData";

export function ConsumersListView({
  canWrite,
  summary,
  tabs,
  tab,
  onTab,
  search,
  onSearch,
  total,
  consumers,
  groups,
  onNew,
  onOpenConsumer,
  onOpenGroup,
  page,
  onPage,
  pageSize,
}: {
  canWrite: boolean;
  summary: { label: string; value: number }[];
  tabs: { key: ConsumersTab; label: string; count: number }[];
  tab: ConsumersTab;
  onTab: (tab: ConsumersTab) => void;
  search: string;
  onSearch: (value: string) => void;
  total: number;
  consumers: GatewayConsumer[];
  groups: GatewayConsumerGroup[];
  onNew: () => void;
  onOpenConsumer: (id: string) => void;
  onOpenGroup: (id: string) => void;
  page: number;
  onPage: (page: number) => void;
  pageSize: number;
}) {
  const { t } = useI18n();

  return (
    <>
      <WorkspaceHeading
        title={t("gateway.consumers.title")}
        description={t("gateway.consumers.subtitle")}
        actions={canWrite && (
          <Button variant="primary" onClick={onNew}>
            <Plus size={17} aria-hidden="true" />
            {t(tab === "consumers" ? "gateway.consumers.new" : "gateway.consumers.newGroup")}
          </Button>
        )}
      />
      <dl className="f-summary">
        {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
      </dl>
      <FocusTabs items={tabs} value={tab} onChange={onTab} ariaLabel={t("gateway.consumers.title")} />
      <div className="workspace-toolbar">
        <Input type="search" value={search} placeholder={t("common.search")}
          aria-label={t("common.search")}
          onChange={(event) => onSearch(event.target.value)} />
        <span className="workspace-toolbar-count">
          {total} {t(tab === "consumers" ? "gateway.consumers.title" : "gateway.consumers.groups")}
        </span>
      </div>
      <section aria-label={t("gateway.consumers.title")}>
        {tab === "consumers" ? (
          <ConsumersTable rows={consumers} onSelect={onOpenConsumer} />
        ) : (
          <ConsumerGroupsTable rows={groups} onSelect={onOpenGroup} />
        )}
        {total > pageSize && (
          <div className="workspace-list-foot">
            <Pagination page={page} pageSize={pageSize} total={total} onPage={onPage} />
          </div>
        )}
      </section>
    </>
  );
}
