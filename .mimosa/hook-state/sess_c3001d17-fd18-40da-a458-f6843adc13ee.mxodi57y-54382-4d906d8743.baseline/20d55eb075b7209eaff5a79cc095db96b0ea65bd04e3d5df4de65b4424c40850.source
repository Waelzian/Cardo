import { Plus } from "lucide-react";
import type { Group, UserSummary } from "@/shared/api/types";
import { Pagination } from "@/shared/components/layout/Pagination";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { FocusTabs, type FocusTabItem } from "@/shared/components/ui/FocusTabs";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { UsersTable } from "./UsersTable";
import { UsersToolbar } from "./UsersToolbar";

export type UserStatusTab = "all" | "active" | "pending" | "disabled";

export function UsersListView({
  tabs, status, onStatus, search, groupId, groups, total, onSearch, onGroup, onExport,
  rows, selectedId, onSelect, canWrite, onCreate, loading, error, onRetry, page, pageSize, onPage, fetching,
}: {
  tabs: readonly FocusTabItem<UserStatusTab>[];
  status: UserStatusTab;
  onStatus: (value: UserStatusTab) => void;
  search: string;
  groupId: string;
  groups: Group[];
  total: number;
  onSearch: (value: string) => void;
  onGroup: (value: string) => void;
  onExport: () => void;
  rows: UserSummary[];
  selectedId: string | null;
  onSelect: (id: string) => void;
  canWrite: boolean;
  onCreate: () => void;
  loading: boolean;
  error: boolean;
  onRetry: () => void;
  page: number;
  pageSize: number;
  onPage: (page: number) => void;
  fetching: boolean;
}) {
  const { t } = useI18n();

  return (
    <>
      <WorkspaceHeading
        title={t("users.title")}
        description={t("users.subtitle")}
        actions={canWrite && (
          <Button variant="primary" onClick={onCreate}>
            <Plus size={17} aria-hidden="true" />{t("users.invite")}
          </Button>
        )}
      />
      <FocusTabs items={tabs} value={status} onChange={onStatus} ariaLabel={t("users.title")} />
      <UsersToolbar
        search={search}
        groupId={groupId}
        groups={groups}
        total={total}
        onSearch={onSearch}
        onGroup={onGroup}
        onExport={onExport}
      />
      <section aria-label={t("users.title")} aria-busy={fetching}>
        <UsersTable
          rows={rows}
          selectedId={selectedId}
          onSelect={onSelect}
          onCreate={canWrite ? onCreate : undefined}
          loading={loading}
          error={error}
          onRetry={onRetry}
        />
        {total > pageSize && (
          <div className="workspace-list-foot">
            <Pagination page={page} pageSize={pageSize} total={total} onPage={onPage} />
          </div>
        )}
      </section>
    </>
  );
}
