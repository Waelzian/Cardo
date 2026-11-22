import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { applicationsApi, clustersApi, errorMessage, routesApi } from "@/api";
import type { GatewayRoute } from "@/api/types";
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
import { RouteFormDialog } from "./RouteFormDialog";
import { RouteLeaf } from "./RouteLeaf";
import { RoutesTable } from "./RoutesTable";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
const PAGE_SIZE = 25;
export function RoutesPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [search, setSearch] = useState("");
  const [applicationId, setApplicationId] = useState("all");
  const [kind, setKind] = useState("all");
  const [page, setPage] = useState(1);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [form, setForm] = useState<{ route: GatewayRoute | null } | null>(null);
  const [confirm, setConfirm] = useState<GatewayRoute | null>(null);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");

  const applications = useQuery({
    queryKey: ["gateway-applications", "options", scope.depId],
    queryFn: () => applicationsApi.list(scope.depId!, { pageSize: 100 }),
    enabled: Boolean(scope.depId),
    staleTime: 30_000,
  });
  const clusters = useQuery({
    queryKey: ["gateway-clusters", "options", scope.depId],
    queryFn: () => clustersApi.list(scope.depId!, { pageSize: 100 }),
    enabled: Boolean(scope.depId),
    staleTime: 30_000,
  });

  const list = useQuery({
    queryKey: ["gateway-routes", scope.depId, applicationId, kind, debounced, page],
    queryFn: () =>
      routesApi.list(scope.depId!, {
        applicationId: applicationId === "all" ? undefined : applicationId,
        kind: kind === "all" ? undefined : kind,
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
  }, [scope.depId, applicationId, kind]);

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
    queryKey: ["gateway-route", selectedId],
    queryFn: () => routesApi.get(selectedId!),
    enabled: Boolean(selectedId),
  });

  const remove = useMutation({
    mutationFn: (id: string) => routesApi.remove(id),
    onSuccess: () => {
      notify("success", t("gateway.routes.deleted"));
      setConfirm(null);
      queryClient.invalidateQueries({ queryKey: ["gateway-routes"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const bearer = rows.filter((row) => row.protection === "bearer").length;
  const apiKey = rows.filter((row) => row.protection === "api_key").length;
  const stream = rows.filter((row) => row.kind === "stream").length;
  const canCreate = Boolean(scope.depId && applications.data?.items.length && clusters.data?.items.length);

  return (
    <div className="page">
      <PageHeader
        title={t("gateway.routes.title")}
        subtitle={t("gateway.routes.subtitle")}
        actions={
          canWrite && canCreate ? (
            <button type="button" className="btn btn-primary" onClick={() => setForm({ route: null })}>
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t("gateway.routes.new")}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("gateway.routes.title"), value: list.data?.total ?? "—" },
          { label: t("gateway.routes.form.bearer"), value: bearer },
          { label: t("gateway.routes.form.apiKey"), value: apiKey },
          { label: t("gateway.routes.kind.stream"), value: stream },
        ]}
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("gateway.routes.title")}>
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

                <label className="field">
                  <span className="sr-only">{t("gateway.routes.form.application")}</span>
                  <select
                    value={applicationId}
                    onChange={(event) => setApplicationId(event.target.value)}
                  >
                    <option value="all">{t("common.all")}</option>
                    {(applications.data?.items ?? []).map((application) => (
                      <option key={application.id} value={application.id}>
                        {application.name}
                      </option>
                    ))}
                  </select>
                </label>

                <label className="field">
                  <span className="sr-only">{t("gateway.routes.form.kind")}</span>
                  <select value={kind} onChange={(event) => setKind(event.target.value)}>
                    <option value="all">{t("common.all")}</option>
                    <option value="http">{t("gateway.routes.kind.http")}</option>
                    <option value="stream">{t("gateway.routes.kind.stream")}</option>
                  </select>
                </label>

                <span className="toolbar-count tnum">
                  {list.data?.total ?? 0} {t("gateway.routes.title")}
                </span>
              </div>

              {list.isLoading && rows.length === 0 ? (
                <div className="loading-block">
                  <span className="spinner" aria-hidden="true" />
                  {t("common.loading")}
                </div>
              ) : (
                <RoutesTable rows={rows} selectedId={selectedId} onSelect={setSelectedId} />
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
          <RouteLeaf
            key={detail.data.id}
            route={detail.data}
            canWrite={canWrite}
            onEdit={() => setForm({ route: detail.data })}
            onDelete={() => setConfirm(detail.data)}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{canCreate ? t("gateway.routes.empty") : t("gateway.routes.noApplication")}</h2>
            <p>{t("gateway.routes.emptyHint")}</p>
          </aside>
        )}
      </div>

      {form && scope.depId ? (
        <RouteFormDialog
          deploymentId={scope.depId}
          route={form.route}
          applications={applications.data?.items ?? []}
          clusters={clusters.data?.items ?? []}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            setSelectedId(saved.id);
            queryClient.invalidateQueries({ queryKey: ["gateway-routes"] });
            queryClient.invalidateQueries({ queryKey: ["gateway-route", saved.id] });
            queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
            queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
            queryClient.invalidateQueries({ queryKey: ["gateway-consumers"] });
            queryClient.invalidateQueries({ queryKey: ["gateway-consumer-groups"] });
          }}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={t("common.delete")}
          message={t("gateway.routes.deleteConfirm")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirm.id)}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </div>
  );
}
