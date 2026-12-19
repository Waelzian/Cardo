import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { appsApi } from "@/panel/api";
import { Pagination } from "@/shared/components/layout/Pagination";
import { Summary } from "@/shared/components/layout/Summary";
import { ActionMenu } from "@/shared/components/ui/ActionMenu";
import { Button } from "@/shared/components/ui/Button";
import { FreeformDeployDialog } from "./freeform/FreeformDeployDialog";
import { Select } from "@/shared/components/ui/FormControls";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { AppStoreGrid } from "./AppStoreGrid";
import { PublishPackageDialog } from "./PublishPackageDialog";
import { ComposeImportDialog } from "./ComposeImportDialog";
import { QuickCreateAppDialog } from "./QuickCreateAppDialog";
import "../identity/shared/IdentityWorkspace.css";
import "./AppStoreWorkspace.css";

const PAGE_SIZE = 25;

export function AppStorePage() {
  const { t } = useI18n();
  const { user } = useSession();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const nodeId = searchParams.get("nodeId");
  const [search, setSearch] = useState("");
  const [system, setSystem] = useState("");
  const [page, setPage] = useState(1);
  const [publishOpen, setPublishOpen] = useState(false);
  const [composeOpen, setComposeOpen] = useState(false);
  const [quickOpen, setQuickOpen] = useState(false);
  const [freeformOpen, setFreeformOpen] = useState(false);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "apps.write");
  const canDeploy = hasPermission(user, "apps.deploy");
  const deployQuery = nodeId ? `?nodeId=${encodeURIComponent(nodeId)}` : "";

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
    placeholderData: keepPreviousData,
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
        {(canDeploy || canWrite) && (
          <div className="f-workspace-actions">
            {canDeploy && (
              <Button variant="secondary" onClick={() => setFreeformOpen(true)}>
                {t("freeform.entry")}
              </Button>
            )}
            {canWrite && (
              <>
                <ActionMenu
                  label={t("common.actions")}
                  ariaLabel={t("common.actions")}
                  items={[
                    { key: "compose", label: t("apps.importCompose"), onSelect: () => setComposeOpen(true) },
                    { key: "upload", label: t("apps.upload"), onSelect: () => setPublishOpen(true) },
                  ]}
                />
                <Button variant="primary" onClick={() => setQuickOpen(true)}>
                  {t("apps.newApp")}
                </Button>
              </>
            )}
          </div>
        )}
      </header>

      <Summary
        name="apps"
        aria-label={t("apps.summary.total")}
        items={[
          { label: t("apps.summary.total"), value: summary.data?.total ?? "—" },
          { label: t("apps.summary.system"), value: summary.data?.system ?? "—" },
          { label: t("apps.summary.deployments"), value: summary.data?.deployments ?? "—" },
        ]}
      />

      {nodeId ? <p className="apps-node-context" role="status">{t("apps.nodeContext")}</p> : null}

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

      {!list.data && list.isLoading ? (
        <TableSkeleton rows={6} label={t("common.loading")} columns={4} />
      ) : list.isError && !list.data ? (
        <div className="f-load-error" role="alert">
          <h2>{t("common.loadFailed")}</h2>
          <Button size="small" onClick={() => { void list.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : (
        <AppStoreGrid
          rows={list.data?.items ?? []}
          canDeploy={canDeploy}
          onOpen={(id) => navigate(`/apps/packages/${id}${deployQuery}`)}
          onDeploy={(id) => navigate(`/apps/packages/${id}/deploy${deployQuery}`)}
        />
      )}

      {list.data && list.data.total > PAGE_SIZE && (
        <div className="workspace-list-foot">
          <Pagination page={page} pageSize={PAGE_SIZE} total={list.data.total} onPage={setPage} />
        </div>
      )}

      {quickOpen && (
        <QuickCreateAppDialog
          nodeId={nodeId}
          onClose={() => setQuickOpen(false)}
          onSaved={refresh}
        />
      )}
      {publishOpen && (
        <PublishPackageDialog onClose={() => setPublishOpen(false)} onSaved={refresh} />
      )}
      {freeformOpen ? (
        <FreeformDeployDialog defaultNodeId={nodeId ?? undefined} onClose={() => setFreeformOpen(false)} />
      ) : null}

      {composeOpen && (
        <ComposeImportDialog onClose={() => setComposeOpen(false)} onSaved={refresh} />
      )}
    </div>
  );
}
