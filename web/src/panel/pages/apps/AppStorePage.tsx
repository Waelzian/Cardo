import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { appsApi } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { Select } from "@/shared/components/ui/FormControls";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { AppStoreTable } from "./AppStoreTable";
import { PublishPackageDialog } from "./PublishPackageDialog";
import { ComposeImportDialog } from "./ComposeImportDialog";
import "../identity/shared/IdentityWorkspace.css";
import "./AppStoreWorkspace.css";

const PAGE_SIZE = 25;

export function AppStorePage() {
  const { t } = useI18n();
  const { user } = useSession();
  const navigate = useNavigate();
  const [search, setSearch] = useState("");
  const [system, setSystem] = useState("");
  const [page, setPage] = useState(1);
  const [publishOpen, setPublishOpen] = useState(false);
  const [composeOpen, setComposeOpen] = useState(false);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "apps.write");

  const summary = useQuery({
    queryKey: ["app-store-summary"],
    queryFn: () => appsApi.packages.summary(),
    staleTime: 30_000,
  });
  const list = useQuery({
    queryKey: ["app-packages", system, debounced, page],
    queryFn: () => appsApi.packages.list({
      system: system === "" ? undefined : system === "system",
      search: debounced || undefined,
      page,
      pageSize: PAGE_SIZE,
    }),
    staleTime: 15_000,
  });

  function refresh() {
    void summary.refetch();
    void list.refetch();
  }

  function changeFilter(setter: (value: string) => void, value: string) {
    setter(value);
    setPage(1);
  }

  return (
    <div className="workspace-page apps-workspace">
      <header className="f-workspace-heading">
        <div>
          <h1>{t("apps.title")}</h1>
          <p>{t("apps.subtitle")}</p>
        </div>
        {canWrite && (
          <div className="f-workspace-actions">
            <Button variant="quiet" onClick={() => setComposeOpen(true)}>
              {t("apps.importCompose")}
            </Button>
            <Button variant="primary" onClick={() => setPublishOpen(true)}>
              {t("apps.upload")}
            </Button>
          </div>
        )}
      </header>

      <dl className="f-summary" aria-label={t("apps.summary.total")}>
        <div>
          <dt>{t("apps.summary.total")}</dt>
          <dd>{summary.data?.total ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("apps.summary.system")}</dt>
          <dd>{summary.data?.system ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("apps.summary.deployments")}</dt>
          <dd>{summary.data?.deployments ?? "—"}</dd>
        </div>
      </dl>

      <div className="workspace-toolbar apps-toolbar">
        <input
          className="f-control"
          type="search"
          value={search}
          placeholder={t("apps.search")}
          aria-label={t("apps.search")}
          onChange={(event) => changeFilter(setSearch, event.target.value)}
        />
        <Select
          value={system}
          aria-label={t("apps.table.system")}
          onChange={(event) => changeFilter(setSystem, event.target.value)}
        >
          <option value="">{t("apps.filter.all")}</option>
          <option value="system">{t("apps.filter.system")}</option>
          <option value="regular">{t("apps.filter.regular")}</option>
        </Select>
        <span className="workspace-toolbar-count">
          {t("apps.summary.total")} · {list.data?.total ?? 0}
        </span>
      </div>

      {list.isLoading ? (
        <TableSkeleton rows={6} label={t("common.loading")} />
      ) : list.isError && !list.data ? (
        <div className="f-load-error" role="alert">
          <h2>{t("common.loadFailed")}</h2>
          <Button size="small" onClick={() => { void list.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : (
        <AppStoreTable
          rows={list.data?.items ?? []}
          onOpen={(id) => navigate(`/apps/packages/${id}`)}
        />
      )}

      {list.data && list.data.total > PAGE_SIZE && (
        <nav className="f-pagination" aria-label={t("apps.title")}>
          <Button
            variant="quiet"
            size="small"
            disabled={page <= 1}
            onClick={() => setPage((value) => Math.max(1, value - 1))}
          >
            ‹
          </Button>
          <span className="mono">
            {page} / {Math.max(1, Math.ceil(list.data.total / PAGE_SIZE))}
          </span>
          <Button
            variant="quiet"
            size="small"
            disabled={page >= Math.ceil(list.data.total / PAGE_SIZE)}
            onClick={() => setPage((value) => value + 1)}
          >
            ›
          </Button>
        </nav>
      )}

      {publishOpen && (
        <PublishPackageDialog onClose={() => setPublishOpen(false)} onSaved={refresh} />
      )}
      {composeOpen && (
        <ComposeImportDialog onClose={() => setComposeOpen(false)} onSaved={refresh} />
      )}
    </div>
  );
}
