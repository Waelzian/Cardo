import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { applicationsApi, errorMessage } from "@/api";
import type { GatewayApplication } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { Pagination } from "@/components/layout/Pagination";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { ApplicationFormDialog } from "./ApplicationFormDialog";
import { ApplicationLeaf } from "./ApplicationLeaf";
import { ApplicationsTable } from "./ApplicationsTable";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";

const PAGE_SIZE = 25;

export function ApplicationsPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [form, setForm] = useState<{ application: GatewayApplication | null } | null>(null);
  const [confirm, setConfirm] = useState<GatewayApplication | null>(null);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");

  const list = useQuery({
    queryKey: ["gateway-applications", scope.depId, debounced, page],
    queryFn: () =>
      applicationsApi.list(scope.depId!, {
        search: debounced || undefined,
        page,
        pageSize: PAGE_SIZE,
      }),
    enabled: Boolean(scope.depId),
    placeholderData: keepPreviousData,
  });

  useEffect(() => {
    setPage(1);
    setSelectedId(null);
  }, [scope.depId]);

  const rows = list.data?.items ?? [];

  useEffect(() => {
    if (rows.length === 0) {
      setSelectedId(null);
      return;
    }

    if (!selectedId || !rows.some((row) => row.id === selectedId)) {
      setSelectedId(rows[0].id);
    }
  }, [rows, selectedId]);

  const detail = useQuery({
    queryKey: ["gateway-application", selectedId],
    queryFn: () => applicationsApi.get(selectedId!),
    enabled: Boolean(selectedId),
  });

  const remove = useMutation({
    mutationFn: (id: string) => applicationsApi.remove(id),
    onSuccess: () => {
      notify("success", t("gateway.applications.deleted"));
      setConfirm(null);
      queryClient.invalidateQueries({ queryKey: ["gateway-applications"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
      queryClient.invalidateQueries({ queryKey: ["overview"] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const bound = rows.filter((row) => row.resourceIdentifier).length;
  const disabled = rows.filter((row) => !row.enabled).length;
  const routes = rows.reduce((sum, row) => sum + row.routeCount, 0);

  return (
    <div className="page">
      <PageHeader
        title={t("gateway.applications.title")}
        subtitle={t("gateway.applications.subtitle")}
        actions={
          canWrite && scope.depId ? (
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => setForm({ application: null })}
            >
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t("gateway.applications.new")}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("gateway.applications.title"), value: list.data?.total ?? "—" },
          { label: t("gateway.applications.table.resource"), value: bound },
          { label: t("gateway.applications.table.routes"), value: routes },
          { label: t("status.disabled"), value: disabled },
        ]}
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("gateway.applications.title")}>
          {!scope.depId ? (
            <GatewayScopeEmpty />
          ) : (
            <>
              <div className="table-toolbar">
                <label className="field field-search">
                  <span className="sr-only">{t("common.search")}</span>
                  <input
                    type="search"
                    value={search}
                    onChange={(event) => {
                      setSearch(event.target.value);
                      setPage(1);
                    }}
                    placeholder={t("common.search")}
                  />
                </label>
                <span className="toolbar-count tnum">
                  {list.data?.total ?? 0} {t("gateway.applications.title")}
                </span>
              </div>

              {list.isLoading && rows.length === 0 ? (
                <div className="loading-block">
                  <span className="spinner" aria-hidden="true" />
                  {t("common.loading")}
                </div>
              ) : (
                <ApplicationsTable rows={rows} selectedId={selectedId} onSelect={setSelectedId} />
              )}

              <footer className="list-foot">
                <span className="tnum">
                  {t("common.total")} {list.data?.total ?? 0}
                </span>
                <Pagination
                  page={page}
                  pageSize={PAGE_SIZE}
                  total={list.data?.total ?? 0}
                  onPage={setPage}
                />
              </footer>
            </>
          )}
        </section>

        {detail.data ? (
          <ApplicationLeaf
            key={detail.data.id}
            application={detail.data}
            canWrite={canWrite}
            onEdit={() => setForm({ application: detail.data })}
            onDelete={() => setConfirm(detail.data)}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{t("gateway.applications.empty")}</h2>
            <p>{t("gateway.applications.emptyHint")}</p>
          </aside>
        )}
      </div>

      {form && scope.depId ? (
        <ApplicationFormDialog
          deploymentId={scope.depId}
          application={form.application}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            setSelectedId(saved.id);
            queryClient.invalidateQueries({ queryKey: ["gateway-applications"] });
            queryClient.invalidateQueries({ queryKey: ["gateway-application", saved.id] });
            queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
          }}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={t("common.delete")}
          message={t("gateway.applications.deleteConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirm.id)}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </div>
  );
}
