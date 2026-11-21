import { Download } from "lucide-react";
import type { Group, UserSummary } from "@/api/types";
import { Pagination } from "@/components/layout/Pagination";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { Tabs } from "@/components/layout/Tabs";
import { useI18n } from "@/i18n/I18nProvider";
import { UsersTable } from "./UsersTable";

export type StatusTab = "all" | "active" | "pending" | "disabled";

export type UserCounts = {
  all: number;
  active: number;
  pending: number;
  disabled: number;
};

export function UsersOverview({
  counts,
  status,
  onStatus,
}: {
  counts?: UserCounts;
  status: StatusTab;
  onStatus: (status: StatusTab) => void;
}) {
  const { t } = useI18n();

  return (
    <>
      <SummaryStrip
        items={[
          { label: t("users.summary.users"), value: counts?.all ?? "—" },
          { label: t("users.summary.active"), value: counts?.active ?? "—" },
          { label: t("users.summary.pending"), value: counts?.pending ?? "—" },
          { label: t("status.disabled"), value: counts?.disabled ?? "—" },
        ]}
      />

      <Tabs
        value={status}
        onChange={onStatus}
        ariaLabel={t("users.title")}
        items={[
          { key: "all", label: t("users.tabs.all"), count: counts?.all },
          { key: "active", label: t("status.active"), count: counts?.active },
          { key: "pending", label: t("status.pending"), count: counts?.pending },
          { key: "disabled", label: t("status.disabled"), count: counts?.disabled },
        ]}
      />
    </>
  );
}

export function UsersListCard({
  rows,
  total,
  page,
  pageSize,
  search,
  groupId,
  groups,
  selectedId,
  loading,
  onSearch,
  onGroup,
  onPage,
  onSelect,
}: {
  rows: UserSummary[];
  total: number;
  page: number;
  pageSize: number;
  search: string;
  groupId: string;
  groups: Group[];
  selectedId: string | null;
  loading: boolean;
  onSearch: (value: string) => void;
  onGroup: (value: string) => void;
  onPage: (page: number) => void;
  onSelect: (id: string) => void;
}) {
  const { t } = useI18n();

  return (
    <section className="list-card" aria-label={t("users.title")}>
      <div className="table-toolbar">
        <label className="field field-search">
          <span className="sr-only">{t("users.searchPlaceholder")}</span>
          <input
            id="page-search"
            type="search"
            value={search}
            onChange={(event) => onSearch(event.target.value)}
            placeholder={t("users.searchPlaceholder")}
          />
        </label>

        <label className="field">
          <span className="sr-only">{t("users.table.groups")}</span>
          <select value={groupId} onChange={(event) => onGroup(event.target.value)}>
            <option value="all">{t("users.groupAll")}</option>
            {groups.map((group) => (
              <option key={group.id} value={group.id}>
                {group.name}
              </option>
            ))}
          </select>
        </label>

        <span className="toolbar-count tnum">
          {total} {t("users.results")}
        </span>

        <button
          type="button"
          className="btn btn-ghost btn-small"
          onClick={() => exportCsv(rows)}
          disabled={rows.length === 0}
        >
          <Download size={13} strokeWidth={1.5} aria-hidden="true" />
          {t("common.download")}
        </button>
      </div>

      {loading && rows.length === 0 ? (
        <div className="loading-block">
          <span className="spinner" aria-hidden="true" />
          {t("common.loading")}
        </div>
      ) : (
        <UsersTable rows={rows} selectedId={selectedId} onSelect={onSelect} />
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

function exportCsv(rows: UserSummary[]) {
  const header = [
    "id",
    "userName",
    "displayName",
    "email",
    "status",
    "roles",
    "groups",
    "mfa",
    "lastLoginAt",
  ];
  const lines = rows.map((row) =>
    [
      row.id,
      row.userName,
      row.displayName,
      row.email ?? "",
      row.status,
      row.roles.map((role) => role.name).join(" "),
      row.groups.join(" "),
      row.hasTotp ? "totp" : row.passkeyCount > 0 ? "passkey" : "",
      row.lastLoginAt ?? "",
    ]
      .map((value) => `"${value.replaceAll('"', '""')}"`)
      .join(","),
  );

  const blob = new Blob([[header.join(","), ...lines].join("\n")], {
    type: "text/csv;charset=utf-8",
  });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = `cardo-users-${new Date().toISOString().slice(0, 10)}.csv`;
  link.click();
  URL.revokeObjectURL(url);
}
