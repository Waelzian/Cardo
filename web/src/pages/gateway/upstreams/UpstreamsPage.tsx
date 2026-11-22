import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { clustersApi, errorMessage } from "@/api";
import type { Destination, UpstreamCluster } from "@/api/types";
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
import { DestinationDialog } from "./DestinationDialog";
import { UpstreamFormDialog } from "./UpstreamFormDialog";
import { UpstreamLeaf } from "./UpstreamLeaf";
import { UpstreamsTable } from "./UpstreamsTable";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";

const PAGE_SIZE = 25;

export function UpstreamsPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [form, setForm] = useState<{ cluster: UpstreamCluster | null } | null>(null);
  const [destinationForm, setDestinationForm] = useState<{ destination: Destination | null } | null>(
    null,
  );
  const [confirm, setConfirm] = useState<
    { kind: "cluster"; cluster: UpstreamCluster } | { kind: "destination"; destination: Destination } | null
  >(null);
  const debounced = useDebouncedValue(search.trim(), 250);
  const canWrite = hasPermission(user, "gateway.write");

  const list = useQuery({
    queryKey: ["gateway-clusters", scope.depId, debounced, page],
    queryFn: () =>
      clustersApi.list(scope.depId!, { search: debounced || undefined, page, pageSize: PAGE_SIZE }),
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
    queryKey: ["gateway-cluster", selectedId],
    queryFn: () => clustersApi.get(selectedId!),
    enabled: Boolean(selectedId),
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-clusters"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-cluster"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
  };

  const remove = useMutation({
    mutationFn: () =>
      confirm?.kind === "cluster"
        ? clustersApi.remove(confirm.cluster.id)
        : clustersApi.removeDestination((confirm as { destination: Destination }).destination.id),
    onSuccess: () => {
      notify(
        "success",
        t(
          confirm?.kind === "cluster"
            ? "gateway.upstreams.deleted"
            : "gateway.upstreams.destinationDeleted",
        ),
      );
      setConfirm(null);
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const totalDestinations = rows.reduce((sum, row) => sum + row.destinations.length, 0);
  const activeDestinations = rows.reduce(
    (sum, row) => sum + row.destinations.filter((item) => item.enabled).length,
    0,
  );

  return (
    <div className="page">
      <PageHeader
        title={t("gateway.upstreams.title")}
        subtitle={t("gateway.upstreams.subtitle")}
        actions={
          canWrite && scope.depId ? (
            <button type="button" className="btn btn-primary" onClick={() => setForm({ cluster: null })}>
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t("gateway.upstreams.new")}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("gateway.upstreams.title"), value: list.data?.total ?? "—" },
          { label: t("gateway.upstreams.destinations.title"), value: totalDestinations },
          { label: t("status.active"), value: activeDestinations },
          { label: t("status.disabled"), value: totalDestinations - activeDestinations },
        ]}
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("gateway.upstreams.title")}>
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
                  {list.data?.total ?? 0} {t("gateway.upstreams.title")}
                </span>
              </div>

              {list.isLoading && rows.length === 0 ? (
                <div className="loading-block">
                  <span className="spinner" aria-hidden="true" />
                  {t("common.loading")}
                </div>
              ) : (
                <UpstreamsTable rows={rows} selectedId={selectedId} onSelect={setSelectedId} />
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
          <UpstreamLeaf
            key={detail.data.id}
            cluster={detail.data}
            canWrite={canWrite}
            onEdit={() => setForm({ cluster: detail.data })}
            onDelete={() => setConfirm({ kind: "cluster", cluster: detail.data })}
            onAddDestination={() => setDestinationForm({ destination: null })}
            onEditDestination={(destination) => setDestinationForm({ destination })}
            onDeleteDestination={(destination) => setConfirm({ kind: "destination", destination })}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{t("gateway.upstreams.empty")}</h2>
            <p>{t("gateway.upstreams.emptyHint")}</p>
          </aside>
        )}
      </div>

      {form && scope.depId ? (
        <UpstreamFormDialog
          deploymentId={scope.depId}
          cluster={form.cluster}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            setSelectedId(saved.id);
            invalidate();
          }}
        />
      ) : null}

      {destinationForm && detail.data ? (
        <DestinationDialog
          clusterId={detail.data.id}
          destination={destinationForm.destination}
          onClose={() => setDestinationForm(null)}
          onSaved={() => {
            setDestinationForm(null);
            invalidate();
          }}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={t("common.delete")}
          message={t(
            confirm.kind === "cluster"
              ? "gateway.upstreams.deleteConfirm"
              : "gateway.upstreams.destinations.deleteConfirm",
          )}
          busy={remove.isPending}
          onConfirm={() => remove.mutate()}
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </div>
  );
}
